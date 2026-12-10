using Avalonia;
using Avalonia.Controls;

namespace Ciallo.Widget;

internal sealed class HexColorTextBox : TextBox
{
    public static readonly StyledProperty<bool> EditAlphaProperty =
        AvaloniaProperty.Register<HexColorTextBox, bool>(nameof(EditAlpha), true);
    public bool EditAlpha { get => GetValue(EditAlphaProperty); set => SetValue(EditAlphaProperty, value); }

    // The picker displays lowercase RGB or RGBA; uppercase pasted text remains valid input.
    private static string Samples(int digits) => string.Join('\n', "0123456789abcdef".Select(c => new string(c, digits)));
    private static readonly string Rgb = Samples(6), Rgba = Samples(8);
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
            + Math.Ceiling(FieldTextMetrics.Width(this, EditAlpha ? Rgba : Rgb));
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == EditAlphaProperty || FieldTextMetrics.IsFontProperty(change.Property))
        {
            _hexWidth = null;
            InvalidateMeasure();
        }
    }
}
