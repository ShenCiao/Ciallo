using Avalonia;
using Avalonia.Controls;

namespace Ciallo.Widget;

internal sealed class HexColorTextBox : TextBox
{
    private static readonly string Rgb = string.Join('\n', "0123456789abcdef".Select(c => new string(c, 6)));
    private double? _hexWidth;

    protected override Type StyleKeyOverride => typeof(TextBox);

    protected override Size MeasureOverride(Size availableSize)
    {
        var inset = Padding + BorderThickness;
        var width = (_hexWidth ??= MeasureHexWidth()) + inset.Left + inset.Right;
        var constraint = availableSize.WithWidth(Math.Min(width, availableSize.Width));
        return base.MeasureOverride(constraint).WithWidth(constraint.Width);
    }

    private double MeasureHexWidth()
    {
        return Math.Ceiling(FieldTextMetrics.Width(this, "#"))
            + Math.Ceiling(FieldTextMetrics.Width(this, Rgb));
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (FieldTextMetrics.IsFontProperty(change.Property))
        {
            _hexWidth = null;
            InvalidateMeasure();
        }
    }
}
