using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Ciallo.Widget;

internal sealed class ColorSample : Control
{
    private ISolidColorBrush? _brush = Brushes.White;

    static ColorSample() => AffectsMeasure<ColorSample>(TextElement.FontSizeProperty);

    protected override Size MeasureOverride(Size availableSize)
    {
        var em = TextElement.GetFontSize(this);
        return new Size(em, em);
    }

    public void Show(Vector4? color)
    {
        Color? display = color is { } value ? PickerColorMath.ToAvalonia(value) : null;
        if (_brush?.Color == display) return;
        _brush = display is { } c ? new ImmutableSolidColorBrush(c) : null;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var r = new Rect(Bounds.Size);
        if (_brush is null)
        {
            var outline = new Pen(TextElement.GetForeground(this), 1);
            var box = r.Deflate(.5);
            context.DrawRectangle(null, outline, box);
            context.DrawLine(outline, box.BottomLeft, box.TopRight);
            return;
        }
        if (_brush.Color.A < 255) TransparencyGrid.Fill(context, TransparencyGrid.Swatch, r);
        context.FillRectangle(_brush, r);
    }
}
