using Avalonia;
using Avalonia.Controls.Primitives;
using Dock.Avalonia.Controls;
using Dock.Controls.ProportionalStackPanel;
using Dock.Model.Avalonia;
using Dock.Model.Avalonia.Core;
using Dock.Model.Controls;
using Dock.Model.Core;

namespace Ciallo.GuiControl;

public sealed class ScaledDockFactory : Factory, IDockWindowClosePolicy
{
    internal MainWindow Editor { private get; set; } = null!;

    internal Action? LayoutChanged { get; set; }

    static ScaledDockFactory()
    {
        // Layout also writes proportions while measuring (including at startup). Date the user's
        // resize gesture, not a later measure pass which could supersede another editor's edit.
        foreach (var gesture in new[] { Thumb.DragDeltaEvent, Thumb.DragCompletedEvent })
        {
            gesture.AddClassHandler<ProportionalStackPanelSplitter>((splitter, _) =>
            {
                if (splitter.DataContext is IDockable { Factory: ScaledDockFactory f }) f.LayoutChanged?.Invoke();
            }, handledEventsToo: true);
            gesture.AddClassHandler<PinnedDockControl>((control, e) =>
            {
                if (e.Source is Thumb { Name: "PART_PinnedDockSplitter" } && control.DataContext is IRootDock { Factory: ScaledDockFactory f })
                    f.LayoutChanged?.Invoke();
            }, handledEventsToo: true);
        }
        DockBase.ActiveDockableProperty.Changed.AddClassHandler<DockBase>((dock, _) =>
        {
            if (dock.Factory is ScaledDockFactory f) f.LayoutChanged?.Invoke();
        });
        foreach (var property in new AvaloniaProperty[] { DockWindow.XProperty, DockWindow.YProperty,
                     DockWindow.WidthProperty, DockWindow.HeightProperty, DockWindow.WindowStateProperty })
            property.Changed.AddClassHandler<DockWindow>((w, _) =>
            {
                if (w.Factory is ScaledDockFactory f) f.LayoutChanged?.Invoke();
            });
    }

    public ScaledDockFactory()
    {
        DockableAdded += (_, _) => LayoutChanged?.Invoke();
        DockableRemoved += (_, _) => LayoutChanged?.Invoke();
        DockableMoved += (_, _) => LayoutChanged?.Invoke();
        DockableSwapped += (_, _) => LayoutChanged?.Invoke();
        DockablePinned += (_, _) => LayoutChanged?.Invoke();
        DockableUnpinned += (_, _) => LayoutChanged?.Invoke();
        WindowAdded += (_, _) => LayoutChanged?.Invoke();
        WindowRemoved += (_, _) => LayoutChanged?.Invoke();
    }

    public override IHostWindow GetHostWindow(string id)
    {
        var window = new ScaledHostWindow();
        EditorShortcuts.Attach(window, Editor);
        return window;
    }

    // DockWindow owns the placement and layout. Closing its native host need not destroy either.
    bool IDockWindowClosePolicy.PreserveLayoutOnHostClose(IDockWindow window) => true;

    public override void HideDockable(IDockable dockable)
    {
        base.HideDockable(dockable);
        if (dockable.Owner is IRootDock { IsEmpty: true, Window: { } window })
            window.Exit();
    }

    public override void RestoreDockable(IDockable dockable)
    {
        base.RestoreDockable(dockable);
        SetActiveDockable(dockable);
        if (FindRoot(dockable)?.Window is { Host: null } window)
            window.Present(false);
    }

    internal void HideWindowContents(IDockWindow window)
    {
        foreach (var tool in Find(window.Layout!, item => item is ITool).ToArray())
            base.HideDockable(tool);
    }

    public override void CollapseDock(IDock dock)
    {
        // A tab which was hidden before its last visible sibling moved still needs this pane.
        if (FindRoot(dock) is { HiddenDockables: { } hidden } root &&
            hidden.Any(tool => tool.OriginalOwner == dock))
        {
            if (root.IsEmpty) root.Window?.Exit();
            return;
        }
        base.CollapseDock(dock);
    }
}
