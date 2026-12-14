using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Editor;
using Ciallo.GuiControl;
using Ciallo.Rendering;
using Ciallo.UserData;
using Ciallo.Widget;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class ExternalFileDropTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("ciallo-drop-");
    public void Dispose() => _dir.Delete(true);

    private async Task<DataTransfer> Payload(Window w, params string[] names)
    {
        var data = new DataTransfer();
        foreach (var name in names)
        {
            var path = Path.Combine(_dir.FullName, name);
            if (!File.Exists(path)) File.WriteAllBytes(path, new ImageTexture(3, 2, new byte[24]).EncodePng());
            var file = await w.StorageProvider.TryGetFileFromPathAsync(path);
            data.Add(DataTransferItem.CreateFile(file!));
        }
        return data;
    }

    private static DragDropEffects Drop(Window window, Visual target, DataTransfer payload, Point? local = null)
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs();
        var point = target.TranslatePoint(local ?? new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
        DragEventArgs? result = null;
        void Observe(object? sender, DragEventArgs e) => result = e;
        window.AddHandler(Avalonia.Input.DragDrop.DropEvent, Observe, RoutingStrategies.Bubble, handledEventsToo: true);
        try
        {
            window.DragDrop(point, RawDragEventType.DragEnter, payload, DragDropEffects.Copy, 0);
            window.DragDrop(point, RawDragEventType.DragOver, payload, DragDropEffects.Copy, 0);
            window.DragDrop(point, RawDragEventType.Drop, payload, DragDropEffects.Copy, 0);
            Dispatcher.UIThread.RunJobs();
            return result?.DragEffects ?? DragDropEffects.None;
        }
        finally { window.RemoveHandler(Avalonia.Input.DragDrop.DropEvent, Observe); }
    }

    private static async Task Until(Func<bool> completed)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!completed()) await Task.Delay(10, timeout.Token);
    }

    [AvaloniaFact]
    public async Task DropOutsideWelcomePanelThenOnTransformedCanvasCreatesEmbeddedLayersInOneUndo()
    {
        var w = new MainWindow();
        try
        {
            w.Show(); Dispatcher.UIThread.RunJobs();
            var outside = w.DockHost.Panels.Navigator;
            using var picture = await Payload(w, "paper.PNG");
            using var multiple = await Payload(w, "a.png", "b.png");
            // Dock defers panel content; route an actual drop only once its host is mounted.
            await Until(() => TopLevel.GetTopLevel(outside) == w);
            Assert.Equal(DragDropEffects.None, Drop(w, outside, multiple));
            Assert.Equal(DragDropEffects.Copy, Drop(w, outside, picture));
            await Until(() => !AppDocumentManager.WorkingDocument.CurrentValue.IsNull);
            var doc = AppDocumentManager.WorkingDocument.CurrentValue;
            var settings = doc.Get<DocumentSetting>();
            Assert.Equal(new Vector2(3, 2), settings.ArtboardBounds.Value.Size);
            Assert.Equal(Vector4.Zero, settings.BackgroundColor.Value);
            Assert.Empty(settings.FilePath);
            var original = Assert.Single(doc.Node().Children);
            Assert.Equal("paper", original.LayerName());
            var canvas = Assert.IsType<DocumentCanvas>(w.DockHost.Panels.Page.Content);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs();
            canvas.SetCamera(new CanvasCamera(new(30, 45), 2f, .6f, MirrorX: true));
            var pos = new Point(85, 60);
            var expected = canvas.Camera.ToDocument(new((float)(pos.X / canvas.Bounds.Width * canvas.ViewSize.X),
                (float)(pos.Y / canvas.Bounds.Height * canvas.ViewSize.Y)), canvas.ViewSize);
            using var batch = await Payload(w, "first.png", "second.png");
            Drop(w, canvas, batch, pos);
            await Until(() => doc.Node().Children.Count == 3);
            Assert.Equal(["paper", "first", "second"], doc.Node().Children.Select(e => e.LayerName()));
            var last = doc.Node().Children[2];
            Assert.InRange(Vector2.Distance(expected, last.Get<ImageLayerSetting>().ImageTransform.Value.Translation), 0, .01f);
            Assert.Equal(last, doc.Get<SelectionManager>().PrimaryLayer);
            var history = doc.Get<CommandManager>();
            history.Undo();
            Assert.Equal(original, Assert.Single(doc.Node().Children));
            Assert.Equal(original, doc.Get<SelectionManager>().PrimaryLayer);
            history.Redo(); Assert.Equal(last, doc.Node().Children[2]);
        }
        finally { AppDocumentManager.Close(); w.Close(); }
    }

    [AvaloniaFact]
    public async Task ProjectOverLayerPanelHonorsCancelAndDoesNotReloadAnOpenFile()
    {
        var path = Path.Combine(_dir.FullName, "saved.CIALLO");
        AppDocumentManager.Create("Saved"); AppDocumentManager.SaveAs(path);
        var draft = AppDocumentManager.Create("Unsaved");
        var w = new MainWindow();
        try
        {
            w.Show(); Dispatcher.UIThread.RunJobs();
            using var project = await Payload(w, "saved.CIALLO");
            var layers = w.DockHost.Panels.Layers;
            using var mixed = await Payload(w, "saved.CIALLO", "picture.png");
            Assert.Equal(DragDropEffects.None, Drop(w, layers, mixed));
            Assert.Empty(w.OwnedWindows);
            draft.Get<SelectionManager>().IsPlayingOrScrubbing.Value = true;
            Assert.Equal(DragDropEffects.None, Drop(w, layers, project));
            draft.Get<SelectionManager>().IsPlayingOrScrubbing.Value = false;
            Drop(w, layers, project);
            var prompt = Assert.Single(w.OwnedWindows);
            prompt.Close(ShortcutDialogs.CloseChoice.Cancel);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(draft, AppDocumentManager.WorkingDocument.CurrentValue);
            Drop(w, layers, project);
            Assert.Single(w.OwnedWindows).Close(ShortcutDialogs.CloseChoice.Discard);
            await Until(() => AppDocumentManager.WorkingDocument.CurrentValue != draft);
            var doc = AppDocumentManager.WorkingDocument.CurrentValue;
            Assert.Equal(path, doc.Get<DocumentSetting>().FilePath);
            CommandBuffer.Begin(doc, "Edit").Set(doc.Get<DocumentSetting>().Name, "Keep this").Commit();
            Drop(w, layers, project);
            Assert.Empty(w.OwnedWindows);
            Assert.Equal(doc, AppDocumentManager.WorkingDocument.CurrentValue);
            Assert.Equal("Keep this", doc.Get<DocumentSetting>().Name.Value);
        }
        finally { AppDocumentManager.Close(); w.Close(); Global.AppPreference.RecentFiles.Remove(path); }
    }

    [AvaloniaFact]
    public async Task TrackDropInFloatingLayerTreeImportsIntoTheExposedCelOrRejectsTheEntireBatch()
    {
        var doc = AppDocumentManager.Create("Animation");
        var track = Assert.Single(doc.Node().Children); var cel = track.Exposed(0);
        var w = new MainWindow();
        try
        {
            w.Show(); w.DockHost.Factory!.FloatDockable(w.DockHost.Tool("Layers")); Dispatcher.UIThread.RunJobs();
            var floating = (Window)TopLevel.GetTopLevel(w.DockHost.Panels.Layers)!;
            Assert.NotSame(w, floating);
            var row = floating.GetVisualDescendants().OfType<LayerRow>().Single(r => r.Layer == track);
            using var one = await Payload(w, "background.png");
            Drop(floating, row, one);
            await Until(() => cel.Node().Children.Count == 2);
            Assert.Equal("background", cel.Node().Children[0].LayerName());
            Assert.Equal(cel, Assert.Single(track.Node().Children)); Assert.Equal(cel, track.Exposed(0));
            var history = doc.Get<CommandManager>(); int count = history.Count;
            File.WriteAllText(Path.Combine(_dir.FullName, "bad.png"), "not an image");
            using var batch = await Payload(w, "first.png", "bad.png");
            Drop(floating, row, batch);
            await Until(() => floating.OwnedWindows.Count != 0);
            var message = Assert.Single(floating.OwnedWindows);
            Assert.Contains(message.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("bad.png") == true);
            message.Close(); Assert.Equal(count, history.Count);
            Assert.Equal(2, cel.Node().Children.Count);
            CommandBuffer.Begin(doc, "Blank").Put(track.Get<FolderLayerSetting>().Exposures!, 0, track).Commit();
            Assert.Equal(DragDropEffects.None, Drop(floating, row, one));
            Assert.Equal(cel, Assert.Single(track.Node().Children));
        }
        finally { AppDocumentManager.Close(); w.Close(); }
    }

    [AvaloniaFact]
    public async Task TextureDropOverAnEmptyChildUpdatesOnlyThatFieldUsingItsMaskDecoder()
    {
        var other = new ImageEditor(); var mask = new ImageEditor { LoadAsBrushMask = true };
        var w = new Window { Width = 320, Height = 240, Content = new StackPanel { Children = { other, mask } } };
        try
        {
            w.Show(); Dispatcher.UIThread.RunJobs();
            using var data = await Payload(w, "stamp.png");
            Drop(w, mask.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_Empty"), data);
            await Until(() => mask.Value != null);
            Assert.Null(other.Value);
            Assert.Equal((3, 3), (mask.Value!.Width, mask.Value.Height));
            Assert.Equal((byte)255, mask.Value.Pixels[3]);
        }
        finally { w.Close(); }
    }
}
