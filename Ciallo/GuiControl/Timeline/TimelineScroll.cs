using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;

namespace Ciallo.GuiControl;

[PseudoClasses(":overthumb", ":dragging")]
internal sealed class TimelineScroll : TemplatedControl
{
    public static readonly StyledProperty<IPen> GripPenProperty =
        AvaloniaProperty.Register<TimelineScroll, IPen>(nameof(GripPen), new Avalonia.Media.Immutable.ImmutablePen(Brushes.Transparent));
    public IPen GripPen { get => GetValue(GripPenProperty); set => SetValue(GripPenProperty, value); }

    static TimelineScroll() => AffectsRender<TimelineScroll>(ForegroundProperty, BackgroundProperty, CornerRadiusProperty, GripPenProperty);

    private enum Mode { None, Pan, Left, Right }
    private readonly TimelinePanel _panel;
    private readonly TimelineCursor _cursor;
    private Mode _mode;
    private double _origin, _offset, _visible, _framesPerDip;

    internal TimelineScroll(TimelinePanel panel)
    {
        _panel = panel;
        ClipToBounds = true;
        _cursor = new(this, point =>
        {
            var hit = Hit(point.X);
            PseudoClasses.Set(":overthumb", hit != Mode.None);
            return (_mode == Mode.None ? hit : _mode) is Mode.Left or Mode.Right ? TimelineCursor.Resize : Cursor.Default;
        });
        PointerExited += (_, _) => PseudoClasses.Set(":overthumb", false);
    }

    private double VisibleFrames => Bounds.Width / _panel.Scale;
    private double FirstFrame => Math.Min(_panel.Start, _panel.OffsetFrame);
    private double DisplayRange => Math.Max(_panel.End, _panel.OffsetFrame + VisibleFrames) - FirstFrame;
    private double ThumbTravel => Bounds.Width / 2;

    // The thumb describes the viewport within the middle half of the bar. It never limits the frame offset.
    internal Rect ThumbBounds
    {
        get
        {
            double width = Math.Min(ThumbTravel, Math.Max(24, ThumbTravel * VisibleFrames / DisplayRange));
            double left = Bounds.Width / 4 + Math.Clamp((_panel.OffsetFrame - FirstFrame) * ThumbTravel / DisplayRange, 0, ThumbTravel - width);
            return new(left, Bounds.Height * .25, width, Bounds.Height * .5);
        }
    }

    // Both separators and resize hit zones end at the same points; keep a pan target on short thumbs.
    private static double GripWidth(Rect thumb) => Math.Min(12, thumb.Width / 3);

    private Mode Hit(double x)
    {
        var thumb = ThumbBounds;
        if (x < thumb.X || x > thumb.Right) return Mode.None;
        double edge = GripWidth(thumb);
        return x < thumb.X + edge ? Mode.Left : x > thumb.Right - edge ? Mode.Right : Mode.Pan;
    }

    internal void Refresh()
    {
        InvalidateVisual();
        _cursor.Refresh();
    }

    public override void Render(DrawingContext dc)
    {
        dc.DrawRectangle(Background, null, new Rect(Bounds.Size));
        var thumb = ThumbBounds;
        dc.DrawRectangle(Foreground, null, new RoundedRect(thumb, CornerRadius));
        double grip = GripWidth(thumb);
        dc.DrawLine(GripPen, new(thumb.X + grip, thumb.Y), new(thumb.X + grip, thumb.Bottom));
        dc.DrawLine(GripPen, new(thumb.Right - grip, thumb.Y), new(thumb.Right - grip, thumb.Bottom));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _origin = e.GetPosition(this).X;
        _mode = Hit(_origin);
        if (_mode == Mode.None) return;
        _offset = _panel.OffsetFrame;
        _visible = VisibleFrames;
        _framesPerDip = DisplayRange / ThumbTravel;
        PseudoClasses.Set(":dragging", true);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_mode == Mode.None) return;
        double delta = (e.GetPosition(this).X - _origin) * _framesPerDip;
        if (_mode == Mode.Pan)
            _panel.OffsetFrame = _offset + delta;
        else
        {
            double span = Math.Clamp(_visible + (_mode == Mode.Left ? -delta : delta), Bounds.Width / 128, Bounds.Width / 4);
            _panel.Scale = Bounds.Width / span;
            _panel.OffsetFrame = _mode == Mode.Left ? _offset + _visible - span : _offset;
        }
        _panel.ViewChanged();
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_mode == Mode.None) return;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        _mode = Mode.None;
        PseudoClasses.Set(":dragging", false);
        _cursor.Refresh();
        base.OnPointerCaptureLost(e);
    }
}
