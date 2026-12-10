using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.VisualTree;
using Dock.Controls.ProportionalStackPanel;
using Avalonia.Headless.XUnit;
using Avalonia.Headless;
using Dock.Controls.DeferredContentControl;
using Avalonia.Threading;
using Ciallo.GuiControl;
using Dock.Model.Controls;
using Dock.Model.Core;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class WorkspaceLayoutTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("Ciallo-layout-").FullName;
    private string Path => System.IO.Path.Combine(_dir, "WorkspaceLayout.json");
    private readonly TimeSpan _delay = DeferredContentPresentationSettings.FollowUpDelay;
    public WorkspaceLayoutTests() => DeferredContentPresentationSettings.FollowUpDelay = TimeSpan.Zero;
    public void Dispose()
    {
        DeferredContentPresentationSettings.FollowUpDelay = _delay;
        Directory.Delete(_dir, true);
    }
    private MainWindow Open()
    {
        var main = new MainWindow(null, false, Path);
        main.Show(); Dispatcher.UIThread.RunJobs();
        return main;
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void SplitFloatingWindowSurvivesRestart(bool closeFloat)
    {
        var first = Open();
        var workspace = first.DockHost;
        var factory = workspace.DockFactory;
        var layers = workspace.Tool("Layers"); var nav = workspace.Tool("Navigator");
        factory.FloatDockable(layers);
        var pane = (IDock)layers.Owner!;
        var navPane = (IDock)nav.Owner!;
        factory.RemoveDockable(navPane, true);
        factory.SplitToDock(pane, navPane, DockOperation.Right);
        Dispatcher.UIThread.RunJobs();
        var host = (ScaledHostWindow)workspace.Root.Windows!.Single().Host!;
        host.Position = new PixelPoint(90, 120);
        host.Width = 370; host.Height = 320;
        if (closeFloat) host.Close();
        first.Close(); Dispatcher.UIThread.RunJobs();
        var savedAt = File.GetLastWriteTimeUtc(Path);
        var second = Open();
        try
        {
            workspace = second.DockHost;
            var w = Assert.Single(workspace.Root.Windows!);
            Assert.Equal(!closeFloat, w.Host != null);
            layers = workspace.Tool("Layers"); nav = workspace.Tool("Navigator");
            Assert.Equal(!closeFloat, layers.IsOpen);
            layers.IsOpen = true; nav.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs();
            Assert.NotSame(layers.Owner, nav.Owner);
            Assert.Same(layers.Owner!.Owner, nav.Owner!.Owner);
            var reopened = Assert.IsType<ScaledHostWindow>(w.Host);
            Assert.Same(reopened, TopLevel.GetTopLevel(workspace.Panels.Layers));
            Assert.Same(reopened, TopLevel.GetTopLevel(workspace.Panels.Navigator));
            Assert.Equal(new PixelPoint(90, 120), reopened.Position);
            Assert.Equal(370, reopened.Width); Assert.Equal(320, reopened.Height);
            Assert.Same(second, TopLevel.GetTopLevel(workspace.Panels.Page));
        }
        finally { second.Close(); }
        if (!closeFloat) Assert.Equal(savedAt, File.GetLastWriteTimeUtc(Path));
    }

    [AvaloniaFact]
    public void EdgeToolUnpinsToItsOwnGroup()
    {
        var first = Open();
        var layout = first.DockHost; var color = layout.Tool("Color");
        layout.Factory!.PinDockable(color);
        first.Close(); Dispatcher.UIThread.RunJobs();
        var second = Open();
        try
        {
            layout = second.DockHost; color = layout.Tool("Color");
            Assert.Contains(color, layout.Root.LeftPinnedDockables!);
            layout.Factory!.PinDockable(color);
            Assert.Equal("ColorPane", color.Owner!.Id);
        }
        finally { second.Close(); }
    }

    [AvaloniaFact]
    public void OlderPendingEditAndIdleExitCannotOverwriteNewerEdit()
    {
        var old = Open(); var idle = Open(); var recent = Open();
        old.DockHost.Tool("Timeline").IsOpen = false;
        recent.DockHost.Tool("Color").IsOpen = false;
        recent.Close(); Dispatcher.UIThread.RunJobs();
        var bytes = File.ReadAllBytes(Path);
        var edit = File.GetLastWriteTimeUtc(Path);
        old.Close(); idle.Close(); Dispatcher.UIThread.RunJobs();
        Assert.Equal(bytes, File.ReadAllBytes(Path));
        Assert.Equal(edit, File.GetLastWriteTimeUtc(Path));
        var restored = Open();
        try
        {
            Assert.False(restored.DockHost.Tool("Color").IsOpen);
            Assert.True(restored.DockHost.Tool("Timeline").IsOpen);
            restored.ResetLayout();
            var next = Open();
            try { Assert.True(next.DockHost.Tool("Color").IsOpen); }
            finally { next.Close(); }
        }
        finally { restored.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnusableLayoutOpensWithWorkingDefaultPanels(bool obsoletePanel)
    {
        if (obsoletePanel)
        {
            var first = Open(); first.DockHost.Tool("Layers").IsOpen = false; first.Close();
            File.WriteAllText(Path, File.ReadAllText(Path).Replace("Layers", "Unavailable panel"));
        }
        else File.WriteAllText(Path, "{");
        var restored = Open();
        try
        {
            Assert.True(restored.DockHost.Tool("Layers").IsOpen);
            Assert.Same(restored, TopLevel.GetTopLevel(restored.DockHost.Panels.Page));
        }
        finally { restored.Close(); }
    }

    [AvaloniaFact]
    public async Task SplitterDragAloneAutosavesTheResizedPane()
    {
        var first = Open();
        double proportion;
        try
        {
            var center = (IDock)first.DockHost.Factory!.FindDockable(first.DockHost.Root, d => d.Id == "CenterPane")!;
            var before = center.Proportion;
            var splitter = first.GetVisualDescendants().OfType<ProportionalStackPanelSplitter>()
                .First(s => s.DataContext is IDockable { Owner.Id: "MainLayout" });
            var point = splitter.TranslatePoint(new Point(splitter.Bounds.Width / 2, splitter.Bounds.Height / 2), first)!.Value;
            first.MouseDown(point, MouseButton.Left);
            first.MouseMove(point + new Vector(75, 0), RawInputModifiers.LeftMouseButton);
            first.MouseUp(point + new Vector(75, 0), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            proportion = center.Proportion;
            Assert.NotEqual(before, proportion);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (!File.Exists(Path)) await Task.Delay(25, timeout.Token);
        }
        finally { first.Close(); }
        var restored = Open();
        try
        {
            var center = restored.DockHost.Factory!.FindDockable(restored.DockHost.Root, d => d.Id == "CenterPane")!;
            Assert.Equal(proportion, center.Proportion, 5);
        }
        finally { restored.Close(); }
    }

}
