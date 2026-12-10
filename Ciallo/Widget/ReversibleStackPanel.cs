using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Ciallo.Widget;

/// <summary>A box panel whose visual order can be reversed without reordering its children.</summary>
public class ReversibleStackPanel : Panel
{
    public static readonly StyledProperty<bool> ReverseOrderProperty =
        AvaloniaProperty.Register<ReversibleStackPanel, bool>(nameof(ReverseOrder), true);
    public static readonly StyledProperty<Orientation> OrientationProperty =
        AvaloniaProperty.Register<ReversibleStackPanel, Orientation>(nameof(Orientation), Orientation.Horizontal);
    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<ReversibleStackPanel, double>(nameof(Spacing),
            validate: value => double.IsFinite(value) && value >= 0);
    /// <summary>Positive values distribute spare space along the box axis proportionally.</summary>
    public static readonly AttachedProperty<double> StretchWeightProperty =
        AvaloniaProperty.RegisterAttached<ReversibleStackPanel, Control, double>("StretchWeight",
            validate: value => double.IsFinite(value) && value >= 0);

    static ReversibleStackPanel()
    {
        AffectsMeasure<ReversibleStackPanel>(OrientationProperty, SpacingProperty);
        AffectsArrange<ReversibleStackPanel>(ReverseOrderProperty);
        StretchWeightProperty.Changed.AddClassHandler<Control>((control, _) =>
        {
            if (control.Parent is ReversibleStackPanel panel) panel.InvalidateArrange();
        });
    }

    public bool ReverseOrder { get => GetValue(ReverseOrderProperty); set => SetValue(ReverseOrderProperty, value); }
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }
    public static double GetStretchWeight(Control control) => control.GetValue(StretchWeightProperty);
    public static void SetStretchWeight(Control control, double value) => control.SetValue(StretchWeightProperty, value);

    protected virtual IEnumerable<Control> LayoutChildren => Children.Where(child => child.IsVisible);

    protected override Size MeasureOverride(Size availableSize)
    {
        var vertical = Orientation == Orientation.Vertical;
        var childConstraint = vertical ? new Size(availableSize.Width, double.PositiveInfinity)
            : new Size(double.PositiveInfinity, availableSize.Height);
        double length = 0, cross = 0;
        var count = 0;
        foreach (var child in LayoutChildren)
        {
            child.Measure(childConstraint);
            length += vertical ? child.DesiredSize.Height : child.DesiredSize.Width;
            cross = Math.Max(cross, vertical ? child.DesiredSize.Width : child.DesiredSize.Height);
            count++;
        }
        length += Math.Max(0, count - 1) * Spacing;
        return vertical ? new Size(cross, length) : new Size(length, cross);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        ArrangeBox(LayoutChildren.ToArray(), new Rect(finalSize));
        return finalSize;
    }

    protected void ArrangeBox(Control[] children, Rect rect)
    {
        var vertical = Orientation == Orientation.Vertical;
        var total = children.Sum(child => vertical ? child.DesiredSize.Height : child.DesiredSize.Width)
            + Math.Max(0, children.Length - 1) * Spacing;
        var weight = children.Sum(GetStretchWeight);
        var extra = Math.Max(0, (vertical ? rect.Height : rect.Width) - total);
        double offset = 0;
        foreach (var child in ReverseOrder ? children.Reverse() : children)
        {
            var length = (vertical ? child.DesiredSize.Height : child.DesiredSize.Width)
                + (weight > 0 ? extra * GetStretchWeight(child) / weight : 0);
            child.Arrange(vertical
                ? new Rect(rect.X, rect.Y + offset, rect.Width, length)
                : new Rect(rect.X + offset, rect.Y, length, rect.Height));
            offset += length + Spacing;
        }
    }
}
