using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Vector = Avalonia.Vector;
using Ciallo.UserData;

namespace Ciallo.Widget;

// Rendering, keyboard and pointer input all use the same mapping from the unit plane.
internal sealed partial class PickerSurface : Control
{
    internal PickerEditSession Model { get; set; } = null!;
    public bool IsStrip { get; set; }
    static PickerSurface() => AffectsMeasure<PickerSurface>(TextElement.FontSizeProperty);

    protected override Size MeasureOverride(Size availableSize)
    {
        var em = TextElement.GetFontSize(this);
        if (IsStrip) return new Size(em, 0);
        // A drawing surface has no text to measure. Prefer a hand-sized plane; shrink with its column.
        var width = Math.Min(availableSize.Width, 19 * em);
        return new Size(width, width * 0.625);
    }
    internal PickerShape Shape { get; set; }
    private Vector3 _displayedCoordinates;
    internal void Synchronize(PickerShape shape)
    {
        var coordinates = shape >= PickerShape.OkhslCircle ? Model.Hsl : Model.Hsv;
        if (Shape == shape && coordinates == _displayedCoordinates) return;
        Shape = shape;
        _displayedCoordinates = coordinates;
        InvalidateVisual();
    }

    internal event Action<bool>? Edited;
    internal event Action? Started,
        Canceled;
    private Key? _held;
    private float _repeat = 1;
    private bool _reverseRingEcho;
    private bool _down,
        _ring,
        _editing;
    private static readonly ImmutablePen CursorDark = new(Brushes.Black, 3), CursorLight = new(Brushes.White);
    internal const double RingInner = .84;
    private bool Ok => Shape >= PickerShape.OkhslCircle;
    private bool Circle => Shape is PickerShape.OkhslCircle or PickerShape.VhsCircle;
    private Vector3 Coordinates => Ok ? Model.Hsl : Model.Hsv;

    private Vector3 At(double x, double y, bool ring)
    {
        float u = (float)Math.Clamp(x, 0, 1),
            v = 1 - (float)Math.Clamp(y, 0, 1);
        var c = Coordinates;
        if (IsStrip)
            return Shape switch
            {
                PickerShape.Rectangle => c with { X = (1 - v) * 360 },
                PickerShape.OkHlRectangle => c with { Y = v },
                _ => c with { Z = v },
            };
        x = 2 * x - 1;
        y = 2 * y - 1;
        if (Circle || ring)
        {
            c.X = (float)((Math.Atan2(y, x) * 180 / Math.PI + 360) % 360);
            if (Circle)
                c.Y = (float)Math.Min(1, Math.Sqrt(x * x + y * y));
            return c;
        }
        if (Shape == PickerShape.Wheel)
        {
            u = (float)Math.Clamp(.5 + x / (RingInner * Math.Sqrt(2)), 0, 1);
            v = (float)Math.Clamp(.5 - y / (RingInner * Math.Sqrt(2)), 0, 1);
        }
        return Shape switch
        {
            PickerShape.OkHsRectangle => new(u * 360, v, c.Z),
            PickerShape.OkHlRectangle => new(u * 360, c.Y, v),
            _ => new(c.X, u, v),
        };
    }

    private Rect Area
    {
        get
        {
            var r = new Rect(Bounds.Size);
            if (IsStrip || !(Circle || Shape == PickerShape.Wheel))
                return r;
            var size = Math.Min(r.Width, r.Height);
            return new(r.Center.X - size / 2, r.Center.Y - size / 2, size, size);
        }
    }

    private Point CursorPosition(bool ring)
    {
        var c = Coordinates;
        if (IsStrip)
            return new(
                .5,
                Shape switch
                {
                    PickerShape.Rectangle => c.X / 360,
                    PickerShape.OkHlRectangle => 1 - c.Y,
                    _ => 1 - c.Z,
                }
            );
        if (ring || Circle)
        {
            var a = c.X * Math.PI / 180;
            var r = ring ? (1 + RingInner) / 4 : c.Y / 2;
            return new(.5 + r * Math.Cos(a), .5 + r * Math.Sin(a));
        }
        return Shape switch
        {
            PickerShape.Wheel => new(
                .5 + (c.Y - .5) * RingInner / Math.Sqrt(2),
                .5 - (c.Z - .5) * RingInner / Math.Sqrt(2)
            ),
            PickerShape.OkHsRectangle => new(c.X / 360, 1 - c.Y),
            PickerShape.OkHlRectangle => new(c.X / 360, 1 - c.Z),
            _ => new(c.Y, 1 - c.Z),
        };
    }

    private bool Hit(double x, double y, out bool ring)
    {
        ring = false;
        if (IsStrip || !(Circle || Shape == PickerShape.Wheel))
            return x >= 0 && x <= 1 && y >= 0 && y <= 1;
        x = 2 * x - 1;
        y = 2 * y - 1;
        double rr = x * x + y * y;
        if (rr > 1)
            return false;
        if (Circle)
            return true;
        ring = rr >= RingInner * RingInner;
        return ring || Math.Max(Math.Abs(x), Math.Abs(y)) <= RingInner / Math.Sqrt(2);
    }

    public override void Render(DrawingContext dc)
    {
        var r = Area;
        if (r.Width <= 0 || r.Height <= 0)
            return;
        if (!IsStrip && (Circle || Shape == PickerShape.Wheel))
            dc.Custom(new PickerDiskDraw(r, Shape, Shape == PickerShape.Wheel ? Coordinates.X / 360 : Coordinates.Z));
        else
        {
            UpdateRaster(r);
            dc.DrawImage(_image!, r);
        }
        CursorAt(false);
        if (Shape == PickerShape.Wheel)
            CursorAt(true);
        void CursorAt(bool ring)
        {
            var uv = CursorPosition(ring);
            var pt = new Point(r.X + uv.X * r.Width, r.Y + uv.Y * r.Height);
            if (IsStrip)
            {
                dc.DrawLine(CursorDark, new(r.X, pt.Y), new(r.Right, pt.Y));
                dc.DrawLine(CursorLight, new(r.X, pt.Y), new(r.Right, pt.Y));
            }
            else
            {
                dc.DrawEllipse(null, CursorDark, pt, 5, 5);
                dc.DrawEllipse(null, CursorLight, pt, 5, 5);
            }
        }
    }

    private Point UnitPoint(Point p) =>
        new((p.X - Area.X) / Area.Width, (p.Y - Area.Y) / Area.Height);

    private void Apply(Point uv)
    {
        Model.SetCylinder(Ok, At(uv.X, uv.Y, _ring));
        Edited?.Invoke(false);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var p = UnitPoint(e.GetPosition(this));
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || !Hit(p.X, p.Y, out _ring))
            return;
        Focus();
        Started?.Invoke();
        _down = true;
        e.Pointer.Capture(this);
        Apply(p);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_down)
        {
            Apply(UnitPoint(e.GetPosition(this)));
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (!_down || e.InitialPressMouseButton != MouseButton.Left)
            return;
        _down = false;
        e.Pointer.Capture(null);
        Edited?.Invoke(true);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        if (_down)
        {
            _down = false;
            Canceled?.Invoke();
        }
        base.OnPointerCaptureLost(e);
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        _editing = e.NavigationMethod != NavigationMethod.Directional;
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        _held = null;
        _editing = false;
        base.OnLostFocus(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Enter || (_editing && e.Key == Key.Escape))
        {
            _editing = !_editing;
            e.Handled = true;
        }
        else if (
            !_editing
            && Shape == PickerShape.Wheel
            && ((_ring && e.Key == Key.Up) || (!_ring && e.Key == Key.Down))
        )
        {
            _ring = !_ring;
            e.Handled = true;
        }
        else if (_editing && e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            bool echo = _held == e.Key;
            _held = e.Key;
            _repeat = echo ? Math.Min(25, _repeat * 1.1f) : 1;
            float dx =
                (
                    e.Key == Key.Left ? -1
                    : e.Key == Key.Right ? 1
                    : 0
                ) * _repeat;
            float dy =
                (
                    e.Key == Key.Up ? -1
                    : e.Key == Key.Down ? 1
                    : 0
                ) * _repeat;
            var c = Coordinates;
            if (IsStrip)
            {
                if (Shape == PickerShape.Rectangle)
                    c.X += dy * _repeat;
                else if (Shape == PickerShape.OkHlRectangle)
                    c.Y += dy * _repeat / 360;
                else
                    c.Z += dy * _repeat * (Shape == PickerShape.OkHsRectangle ? 1f / 360 : -.01f);
            }
            else if (_ring && Shape == PickerShape.Wheel)
            {
                if (!echo)
                    _reverseRingEcho = false;
                c.X = MoveAroundEdge(c.X, dx, dy, true);
            }
            else if (Circle)
            {
                var uv = CursorPosition(false);
                var next = new Point(uv.X + dx / Area.Width, uv.Y + dy / Area.Height);
                double x = (next.X - .5) * 2,
                    y = (next.Y - .5) * 2;
                if (c.Y < 1 || x * x + y * y < 1)
                    c = At(next.X, next.Y, false);
                else
                    c.X = MoveAroundEdge(c.X, dx, dy, false);
            }
            else if (Ok)
            {
                c.X += dx * 3.6f;
                if (Shape == PickerShape.OkHsRectangle)
                    c.Y -= dy / 100;
                else
                    c.Z -= dy / 100;
            }
            else
            {
                c.Y += dx / 100;
                c.Z -= dy / 100;
            }
            Model.SetCylinder(Ok, c);
            Edited?.Invoke(false);
            e.Handled = true;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (_held == e.Key)
            _held = null;
        base.OnKeyUp(e);
    }

    private float MoveAroundEdge(float h, float dx, float dy, bool wheel)
    {
        if (wheel && _reverseRingEcho)
        {
            dx = -dx;
            dy = -dy;
        }
        var change =
            (
                h is > 0 and < 180 ? -dx
                : h is > 180 and < 360 ? dx
                : 0
            )
            + (
                h is > 90 and < 270 ? -dy
                : h < 90 || h > 270 ? dy
                : 0
            );
        var next = (h + (int)change + 360) % 360;
        int from = (int)(h / 90) % 4,
            to = (int)(next / 90);
        if (from == to)
            return next;
        var edge = (Math.Min(from, to), Math.Max(from, to)) switch
        {
            (0, 1) when dy > 0 => 90,
            (1, 2) when dx < 0 => 180,
            (2, 3) when dy < 0 => 270,
            (0, 3) when dx > 0 => 0,
            _ => -1,
        };
        if (edge < 0)
            return next;
        if (!wheel)
            return edge;
        _reverseRingEcho = !_reverseRingEcho;
        return next;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _image?.Dispose();
        _image = null;
        _hlRamps = null;
        base.OnDetachedFromVisualTree(e);
    }
}
