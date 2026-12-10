using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Platform;

namespace Ciallo.GuiControl;

public class EditorDialog : Window
{
    static EditorDialog() => WindowStartupLocationProperty.OverrideDefaultValue<EditorDialog>(WindowStartupLocation.CenterOwner);

    internal Task ShowFor(Window owner, DialogKind? kind = null) => ShowFor<object?>(owner, kind);

    internal async Task<T> ShowFor<T>(Window owner, DialogKind? kind = null)
    {
        var app = App.Running;
        var saved = kind is { } key ? app.DialogPlacements.Recall(key, owner.Screens.All) : default;
        var screen = saved.Origin?.Screen
            ?? (WindowStartupLocation == WindowStartupLocation.Manual ? Screens.ScreenFromPoint(Position) : null)
            ?? owner.Screens.ScreenFromWindow(owner)!;
        var transform = app.WindowContentTransform;
        FitContent(screen, transform, saved.Size);
        using var placement = kind is { } remember ? app.DialogPlacements.RestoreAndTrack(this, remember, saved.Origin, transform.ScaleX) : null;
        return await ShowDialog<T>(owner);
    }

    private void FitContent(Screen screen, ScaleTransform transform, Size? savedSize)
    {
        var content = (Control)Content!;
        Content = null;
        var chrome = (FrameSize ?? ClientSize) - ClientSize;
        var available = screen.WorkingArea.Size.ToSize(screen.Scaling) - chrome;
        var scale = transform.ScaleX;
        content.MinWidth = MinWidth;
        content.MinHeight = MinHeight;
        MinWidth = Math.Min(available.Width, MinWidth * scale);
        MinHeight = Math.Min(available.Height, MinHeight * scale);
        Width = Math.Clamp((savedSize?.Width ?? Width) * scale, MinWidth, available.Width);
        bool autoHeight = SizeToContent.HasFlag(SizeToContent.Height);
        if (autoHeight) MaxHeight = Math.Min(MaxHeight, available.Height);
        else Height = Math.Clamp((savedSize?.Height ?? Height) * scale, MinHeight, available.Height);

        var scaled = new LayoutTransformControl { LayoutTransform = transform, Child = content };
        bool scrollX = content.MinWidth * scale > available.Width;
        bool scrollY = autoHeight || content.MinHeight * scale > available.Height;
        Content = scrollX || scrollY ? new ScrollViewer { Content = scaled,
            HorizontalScrollBarVisibility = scrollX ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = scrollY ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled } : scaled;
    }
}
