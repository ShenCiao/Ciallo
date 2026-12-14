using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Core;
using Dock.Model.Controls;
using Dock.Controls.DeferredContentControl;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Editor;
using Ciallo.GuiControl;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class EditorMenuTests : IDisposable
{
    private readonly TimeSpan _followUp = DeferredContentPresentationSettings.FollowUpDelay;
    public EditorMenuTests() => DeferredContentPresentationSettings.FollowUpDelay = TimeSpan.Zero;
    public void Dispose() => DeferredContentPresentationSettings.FollowUpDelay = _followUp;

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void LastFloatingPanelReopensAtTheSamePlacement(bool closeWindow)
    {
        var main = new MainWindow();
        try
        {
            main.Show(); Dispatcher.UIThread.RunJobs();
            var layout = main.DockHost;
            var tool = layout.Tool("Layers");
            layout.Factory!.FloatDockable(tool);
            Dispatcher.UIThread.RunJobs();
            var model = Assert.Single(((IRootDock)layout.Layout!).Windows!);
            var before = Assert.IsType<ScaledHostWindow>(model.Host);
            before.Position = new(90, 120); before.Width = 314; before.Height = 237;
            Dispatcher.UIThread.RunJobs();
            if (closeWindow) before.Close(); else tool.IsOpen = false;
            Dispatcher.UIThread.RunJobs();
            Assert.False(tool.IsOpen);
            Assert.False(before.IsVisible);
            Assert.Null(model.Host);
            tool.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
            var after = Assert.IsType<ScaledHostWindow>(model.Host);
            Assert.True(after.IsVisible);
            Assert.Same(after, TopLevel.GetTopLevel((Control)tool.Content!));
            Assert.Equal(new PixelPoint(90, 120), after.Position);
            Assert.Equal(new Size(314, 237), after.ClientSize);
        }
        finally { main.Close(); }
    }

    [AvaloniaFact]
    public void FloatingTabOffersDockTargetsAndDropsThePanelBackIntoTheWorkspace()
    {
        var main = new MainWindow();
        try
        {
            main.Show(); Dispatcher.UIThread.RunJobs();
            var layout = main.DockHost;
            var tool = layout.Tool("Layers");
            layout.Factory!.FloatDockable(tool);
            Dispatcher.UIThread.RunJobs();
            var floating = Assert.IsType<ScaledHostWindow>(TopLevel.GetTopLevel((Control)tool.Content!));
            floating.Position = new(1500, 100);
            var tab = floating.GetVisualDescendants().OfType<ToolTabStripItem>().Single();
            var start = tab.TranslatePoint(new(tab.Bounds.Width / 2, tab.Bounds.Height / 2), floating)!.Value;
            var target = (Control)layout.Tool("Color").Content!;
            var point = floating.PointToClient(target.PointToScreen(new(target.Bounds.Width / 2, target.Bounds.Height / 2)));
            floating.MouseDown(start, MouseButton.Left);
            floating.MouseMove(start + new Vector(0, 45), RawInputModifiers.LeftMouseButton);
            floating.MouseMove(point, RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            var hints = Assert.Single(main.GetVisualDescendants().OfType<DockTarget>());
            var center = hints.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "PART_CenterSelector");
            var adorned = Avalonia.Controls.Primitives.AdornerLayer.GetAdornedElement(hints)!;
            point = floating.PointToClient(adorned.PointToScreen(center.TranslatePoint(new(center.Bounds.Width / 2, center.Bounds.Height / 2), hints)!.Value));
            floating.MouseMove(point, RawInputModifiers.LeftMouseButton);
            floating.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Same(layout.Tool("Color").Owner, tool.Owner);
            Assert.Same(main, TopLevel.GetTopLevel((Control)tool.Content!));
            Assert.False(floating.IsVisible);
        }
        finally { main.Close(); }
    }

    [AvaloniaFact]
    public void MovingTheLastVisibleTabDoesNotOrphanItsHiddenSibling()
    {
        var main = new MainWindow();
        try
        {
            main.Show(); Dispatcher.UIThread.RunJobs();
            var layout = main.DockHost;
            var factory = layout.Factory!;
            var layers = layout.Tool("Layers"); var nav = layout.Tool("Navigator");
            factory.FloatDockable(layers);
            var model = Assert.Single(((IRootDock)layout.Layout!).Windows!);
            var pane = (IDock)layers.Owner!;
            factory.MoveDockable((IDock)nav.Owner!, pane, nav, layers);
            layers.IsOpen = false;
            Assert.True(((Window)model.Host!).IsVisible);
            factory.MoveDockable(pane, (IDock)layout.Tool("Color").Owner!, nav, layout.Tool("Color"));
            Assert.Null(model.Host);
            layers.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
            Assert.Same(Assert.IsType<ScaledHostWindow>(model.Host), TopLevel.GetTopLevel((Control)layers.Content!));
            Assert.Same(layout.Tool("Color").Owner, nav.Owner);
        }
        finally { main.Close(); }
    }

    [AvaloniaFact]
    public void SplitFloatingWindowReopensItsPanelsInTheOriginalSplit()
    {
        var main = new MainWindow();
        try
        {
            main.Show(); Dispatcher.UIThread.RunJobs();
            var layout = main.DockHost;
            var factory = layout.Factory!;
            var layers = layout.Tool("Layers"); var nav = layout.Tool("Navigator");
            factory.FloatDockable(layers);
            var pane = (IDock)layers.Owner!;
            var model = Assert.Single(((IRootDock)layout.Layout!).Windows!);
            var navPane = (IDock)nav.Owner!;
            factory.RemoveDockable(navPane, true);
            factory.SplitToDock(pane, navPane, DockOperation.Right);
            Dispatcher.UIThread.RunJobs();
            var window = (ScaledHostWindow)model.Host!;
            Assert.Equal(WindowDecorations.Full, window.WindowDecorations);
            window.Close();
            Assert.False(layers.IsOpen);
            Assert.False(nav.IsOpen);
            layers.IsOpen = true;
            var host = Assert.IsType<ScaledHostWindow>(model.Host);
            nav.IsOpen = true;
            Dispatcher.UIThread.RunJobs();
            Assert.Same(host, TopLevel.GetTopLevel((Control)layers.Content!));
            Assert.Same(host, TopLevel.GetTopLevel((Control)nav.Content!));
            Assert.Same(pane, layers.Owner);
            Assert.Same(navPane, nav.Owner);
        }
        finally { main.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClickingToolTabsSwitchesVisibleContent(bool floating)
    {
        var window = new MainWindow();
        try
        {
            window.Show();
            var host = window.DockHost;
            var factory = host.Factory!;
            var layers = host.Tool("Layers");
            var nav = host.Tool("Navigator");
            if (floating) factory.FloatDockable(nav);
            factory.MoveDockable((IDock)layers.Owner!, (IDock)nav.Owner!, layers, nav);
            Dispatcher.UIThread.RunJobs();
            var surface = floating ? (Window)((IRootDock)host.Layout!).Windows!.Single().Host! : window;
            var tabs = surface.GetVisualDescendants().OfType<ToolTabStrip>().Single(t => t.Items.Contains(nav));
            foreach (var tool in new[] { nav, layers, nav })
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Dispatcher.UIThread.RunJobs();
                var tab = (ToolTabStripItem)tabs.ContainerFromItem(tool)!;
                var label = tab.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == tool.Title);
                var point = label.TranslatePoint(new(label.Bounds.Width / 2, label.Bounds.Height / 2), surface)!.Value;
                surface.MouseDown(point, MouseButton.Left);
                surface.MouseUp(point, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
                var content = (Control)tool.Content!;
                Assert.Same(tool, ((IDock)tool.Owner!).ActiveDockable);
                Assert.Same(surface, TopLevel.GetTopLevel(content));
                Assert.Null(TopLevel.GetTopLevel((Control)(tool == layers ? nav : layers).Content!));
                Assert.True(content.IsEffectivelyVisible && content.Bounds.Height > 0);
                Assert.True(tabs.TranslatePoint(new(0, tabs.Bounds.Height), surface)!.Value.Y
                    <= content.TranslatePoint(default, surface)!.Value.Y);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ResettingTheLayoutRestoresPanelsWithoutLosingEditsOrUndo()
    {
        var doc = AppDocumentManager.Create("Layout");
        var main = new MainWindow();
        try
        {
            main.Show(); Dispatcher.UIThread.RunJobs();
            var name = doc.Get<DocumentSetting>().Name;
            CommandBuffer.Begin(doc, "Rename").Set(name, "Keep this").Commit();
            var host = main.DockHost;
            host.Factory!.FloatDockable(host.Tool("Layers"));
            Dispatcher.UIThread.RunJobs();
            var floating = Assert.IsAssignableFrom<Window>(TopLevel.GetTopLevel((Control)host.Tool("Layers").Content!));
            host.Factory.HideDockable(host.Tool("Timeline"));
            main.ResetLayout();
            Dispatcher.UIThread.RunJobs();
            Assert.False(floating.IsVisible);
            Assert.True(main.DockHost.Tool("Timeline").IsOpen);
            Assert.Same(main, TopLevel.GetTopLevel((Control)main.DockHost.Tool("Layers").Content!));
            Assert.Equal("Keep this", name.Value);
            doc.Get<CommandManager>().Undo();
            Assert.Equal("Layout", name.Value);
        }
        finally { AppDocumentManager.Close(); main.Close(); }
    }
}
