using System.Text.Json;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Logging;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Diagnostics;
using Ciallo.Editor;
using Ciallo.Rendering;
using Ciallo.Tool;
using R3;

namespace Ciallo.Tests;

// The process-wide logger must not observe unrelated tests.
[CollectionDefinition(DisableParallelization = true)]
public sealed class LoggingCollection;

[Collection<LoggingCollection>]
public sealed class SessionLogTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("ciallo-log-");
    public SessionLogTests() => AppLog.Start(_dir.FullName, "Desktop", false, 0, false);
    public void Dispose() { AppLog.Stop(0); _dir.Delete(true); }

    private static JsonElement[] Read(string prefix = "ciallo") => Directory.GetFiles(AppLog.DirectoryPath, prefix + "-*.clef")
        .SelectMany(ReadFile).ToArray();
    private static IEnumerable<JsonElement> ReadFile(string path)
    {
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        while (reader.ReadLine() is { } line) yield return JsonElement.Parse(line);
    }
    private static bool Is(JsonElement row, string name) => row.GetProperty("@mt").GetString()!.StartsWith(name, StringComparison.Ordinal);

    [AvaloniaFact]
    public void EditsSurviveWithoutTracingAndAbortedStrokesAreDistinguishable()
    {
        var doc = AppDocumentManager.Create("private drawing");
        try
        {
            var history = doc.Get<CommandManager>();
            using (var view = new TestToolViewport(doc, ToolId.PaintStroke))
            {
                InteractionManager.States.PaintStrokeTool.Mode.Value = StrokeMode.Freehand;
                var a = new ToolCursor { Position = new(10, 10), Pixel = new(10, 10), Pressure = .7f, Timestamp = 1000, Device = PointerType.Pen };
                var b = a with { Position = new(40, 10), Pixel = new(40, 10), Timestamp = 1040 };
                InteractionManager.DispatchMouseButton(MouseButton.Left, true, a);
                InteractionManager.Cancel("WindowDeactivated");
                InteractionManager.DispatchMouseButton(MouseButton.Left, true, a);
                InteractionManager.DispatchMotion([b]);
                InteractionManager.DispatchMouseButton(MouseButton.Left, false, b);
                history.Undo();
                history.Redo();
            }
            using var field = new ReactiveProperty<int>(0);
            for (int i = 1; i <= 100; ++i)
                CommandBuffer.Begin(history, "Layer Opacity").Set(field, i).Commit(CommitPolicy.Coalesce(field));
            CommandBuffer.Begin(history, "Select Layer").Set(field, 101).Commit(CommitPolicy.Latest);
            var events = Read(); // No Stop(), report copy, crash, or trace was needed to write these.
            var edits = events.Where(e => Is(e, "HistoryChanged")).ToArray();
            Assert.Equal(["Commit", "Undo", "Redo"], edits.Where(e => e.GetProperty("Command").GetString() == "Paint stroke")
                .Select(e => e.GetProperty("Action").GetString()));
            var opacity = edits.Where(e => e.GetProperty("Command").GetString() == "Layer Opacity").ToArray();
            Assert.True(opacity.Length < 10);
            Assert.Equal(100, opacity.Sum(e => e.GetProperty("Updates").GetInt32()));
            Assert.Equal("Select Layer", edits[^1].GetProperty("Command").GetString());
            Assert.True(edits[^1].GetProperty("Merged").GetBoolean());
            Assert.Contains(events, e => Is(e, "GestureEnded") && e.GetProperty("Canceled").GetBoolean() && e.GetProperty("Reason").GetString() == "WindowDeactivated");
            Assert.Empty(Read("render"));
            Assert.Contains("Paint stroke", AppLog.Summary());
            CommandBuffer.Begin(history, "private drawing").Set(field, 102).Commit();
            Assert.DoesNotContain("private drawing", AppLog.Summary());
        }
        finally { AppDocumentManager.Close(); }
    }

    [AvaloniaFact]
    public void FileOperationsReportCompletionOrFailureWithoutExposingPathsInTheReport()
    {
        string path = Path.Combine(_dir.FullName, "private project.ciallo");
        try
        {
            AppDocumentManager.Create("private project");
            AppDocumentManager.SaveAs(path);
            AppDocumentManager.Reload();
            AppDocumentManager.Save();
            Assert.ThrowsAny<IOException>(() => AppDocumentManager.Open(path + ".missing"));
            var events = Read();
            var completed = events.Where(e => Is(e, "OperationCompleted")).Select(e => e.GetProperty("Operation").GetString());
            Assert.Equal(["Document.New", "Document.SaveAs", "Document.Reload", "Document.Save"], completed);
            var loaded = Assert.Single(events, e => Is(e, "ProjectLoaded"));
            Assert.True(loaded.GetProperty("Layers").GetInt32() > 0);
            var failure = Assert.Single(events, e => Is(e, "Failure"));
            Assert.Equal("Document.Open", failure.GetProperty("Stage").GetString());
            Assert.DoesNotContain("private project", AppLog.Summary());
        }
        finally { AppDocumentManager.Close(); }
    }

    [Fact]
    public void RepeatedRenderErrorsAreCountedWithoutSwallowingDifferentFailuresOrMixingInTrace()
    {
        var sink = AppLog.Framework;
        for (int i = 0; i < 10000; ++i)
            sink.Log(LogEventLevel.Error, "Visual", null, "Exception in render loop: {Error}", "first failure");
        sink.Log(LogEventLevel.Error, "Visual", null, "Exception in render loop: {Error}", "different failure");
        AppLog.TraceForOneMinute(3);
        using var scene = new CanvasScene();
        var frames = new CanvasFrames(scene.Read().ContentFrame, null, 1);
        new RenderOrigin(1, 3, "Canvas").Trace("Submitted", frames, 1, 1);
        var events = Read();
        Assert.Equal(2, events.Count(e => Is(e, "Exception in render loop")));
        Assert.Equal(9999, events.Where(e => Is(e, "AvaloniaRepeated")).Sum(e => e.GetProperty("RepeatCount").GetInt32()));
        Assert.DoesNotContain(events, e => Is(e, "RenderStage"));
        Assert.Contains(Read("render"), e => Is(e, "RenderStage") && e.GetProperty("Session").GetString() == AppLog.Session);
        Assert.DoesNotContain("first failure", AppLog.Summary());
    }
}
