using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;

namespace Ciallo.Widget;

/// Two peer controls. Share one column boundary when inline; on a narrow host each gets a full row.
internal sealed class AdaptivePair : Grid
{
    public static readonly StyledProperty<double> MinimumColumnEmsProperty =
        AvaloniaProperty.Register<AdaptivePair, double>(nameof(MinimumColumnEms), 14);
    public double MinimumColumnEms { get => GetValue(MinimumColumnEmsProperty); set => SetValue(MinimumColumnEmsProperty, value); }

    // Compact fields need their content (including units and buttons) to fit. Wrapping labels
    // and flexible editors should not claim the width of their longest unwrapped text.
    public static readonly AttachedProperty<bool> UseDesiredWidthProperty =
        AvaloniaProperty.RegisterAttached<AdaptivePair, Control, bool>("UseDesiredWidth");
    public static bool GetUseDesiredWidth(Control control) => control.GetValue(UseDesiredWidthProperty);
    public static void SetUseDesiredWidth(Control control, bool value) => control.SetValue(UseDesiredWidthProperty, value);

    static AdaptivePair() => AffectsMeasure<AdaptivePair>(MinimumColumnEmsProperty, TextElement.FontSizeProperty);

    public AdaptivePair() => ColumnDefinitions = new("*,*");

    private static double Minimum(Control slot, Size availableSize)
    {
        var child = slot is ContentPresenter { Content: Control editor } ? editor : slot;
        if (!GetUseDesiredWidth(child)) return Math.Max(slot.MinWidth, child.MinWidth);
        slot.Measure(availableSize.WithWidth(double.PositiveInfinity));
        return slot.DesiredSize.Width;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var first = Children[0];
        var second = Children[1];
        var columns = ColumnDefinitions;
        var width = availableSize.Width - ColumnSpacing;
        var minimum = MinimumColumnEms * TextElement.GetFontSize(this);
        bool narrow = false;
        if (first.IsVisible)
        {
            var a = columns[0].Width;
            var b = columns[1].Width;
            if (a.IsAuto || b.IsAuto)
            {
                var tools = a.IsAuto ? first : second;
                tools.Measure(availableSize.WithWidth(double.PositiveInfinity));
                narrow = width - tools.DesiredSize.Width < Math.Max(minimum, Minimum(a.IsAuto ? second : first, availableSize));
            }
            else
            {
                var share = a.Value / (a.Value + b.Value);
                narrow = width * share < Math.Max(minimum, Minimum(first, availableSize))
                    || width * (1 - share) < Math.Max(minimum, Minimum(second, availableSize));
            }
        }
        // Hiding an optional editor must not move its checkbox away from the pointer.
        // Hiding the first pane (e.g. document brushes) gives the second the whole width.
        bool stacked = narrow && second.IsVisible;
        if (stacked != (RowDefinitions.Count == 2))
            RowDefinitions = stacked ? new("*,*") : new();
        int span = first.IsVisible && !narrow ? 1 : 2;
        SetColumnSpan(first, span);
        SetColumnSpan(second, span);
        SetColumn(second, span == 1 ? 1 : 0);
        SetRow(second, stacked ? 1 : 0);
        return base.MeasureOverride(availableSize);
    }
}
