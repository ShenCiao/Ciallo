using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml;
using Ciallo.Tool;

namespace Ciallo.GuiControl;

internal static partial class ToolPropertyTemplates
{
    internal static void Register(DataTemplates templates)
    {
        foreach (var path in Sources)
            templates.Add((IDataTemplate)AvaloniaXamlLoader.Load(new Uri(path)));
    }

}

// One slot per presentation site. The wrapper owns visibility so the AXAML root can still bind its own IsVisible.
internal class ToolPropertyPages : Grid
{
    private readonly Dictionary<InteractionState, Border> _pages = [];
    private Border? _visible;

    internal void Show(InteractionState? state)
    {
        Border? next = null;
        if (state != null && !_pages.TryGetValue(state, out next) && this.FindDataTemplate(state) is { } template)
        {
            next = new Border { DataContext = state, IsVisible = false, Child = template.Build(state) };
            _pages.Add(state, next);
            Children.Add(next);
        }
        if (_visible != next)
        {
            if (_visible != null) _visible.IsVisible = false;
            _visible = next;
            if (next != null) next.IsVisible = true;
        }
        IsVisible = next != null;
    }

    internal void ClearPages()
    {
        Show(null);
        Children.Clear();
        _pages.Clear();
    }
}

// Put this at the desired layout position in a parent's template. Inline child templates win over standalone ones.
internal sealed class ActiveSubstatePresenter : ToolPropertyPages
{
    protected override void OnAttachedToLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        base.OnAttachedToLogicalTree(e);
        DataContextChanged += ContextChanged;
        InteractionManager.StateChanged += Refresh;
        Refresh();
    }
    protected override void OnDetachedFromLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        DataContextChanged -= ContextChanged;
        InteractionManager.StateChanged -= Refresh;
        base.OnDetachedFromLogicalTree(e);
    }
    private void ContextChanged(object? sender, EventArgs e) => Refresh();
    private void Refresh()
    {
        if (ToolRouting.IsPlayingOrScrubbing) return;
        var child = DataContext is InteractionState parent ? InteractionManager.ActiveChildOf(parent) : null;
        Show(child);
    }
}
