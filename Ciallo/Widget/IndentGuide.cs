using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Ciallo.Widget;

/// <summary>Indentation columns with dashed vertical guide bars.</summary>
public class IndentGuide : Control
{
    public static readonly StyledProperty<int> CountProperty =
        AvaloniaProperty.Register<IndentGuide, int>(nameof(Count), validate: value => value >= 0);
    public static readonly StyledProperty<double> IndentWidthProperty =
        AvaloniaProperty.Register<IndentGuide, double>(nameof(IndentWidth), 12,
            validate: value => double.IsFinite(value) && value >= 0);
    public static readonly StyledProperty<double> BarWidthProperty =
        AvaloniaProperty.Register<IndentGuide, double>(nameof(BarWidth), 2,
            validate: value => double.IsFinite(value) && value >= 0);
    public static readonly StyledProperty<IBrush?> BarBrushProperty =
        AvaloniaProperty.Register<IndentGuide, IBrush?>(nameof(BarBrush), Brushes.Gray);

    static IndentGuide()
    {
        AffectsMeasure<IndentGuide>(CountProperty, IndentWidthProperty);
        AffectsRender<IndentGuide>(CountProperty, IndentWidthProperty, BarWidthProperty, BarBrushProperty);
    }

    public IndentGuide() => IsHitTestVisible = false;
    public int Count { get => GetValue(CountProperty); set => SetValue(CountProperty, value); }
    // Width remains Avalonia's total control width; IndentWidth is the width of one column.
    public double IndentWidth { get => GetValue(IndentWidthProperty); set => SetValue(IndentWidthProperty, value); }
    public double BarWidth { get => GetValue(BarWidthProperty); set => SetValue(BarWidthProperty, value); }
    public IBrush? BarBrush { get => GetValue(BarBrushProperty); set => SetValue(BarBrushProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => new(Count * IndentWidth, 0);

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (BarWidth == 0) return;
        var pen = new Pen(BarBrush, BarWidth, new DashStyle(new[] { 4 / BarWidth, 4 / BarWidth }, 0));
        for (var i = 0; i < Count; i++)
        {
            var x = (i + .5) * IndentWidth;
            context.DrawLine(pen, new Point(x, 0), new Point(x, Bounds.Height));
        }
    }
}
