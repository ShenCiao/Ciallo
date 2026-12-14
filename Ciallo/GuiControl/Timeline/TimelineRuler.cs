using Ciallo.Input;
using Ciallo.Localization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Widget;

namespace Ciallo.GuiControl;

public sealed class TimelineRuler : Control
{
    public static readonly StyledProperty<IBrush> TickBrushProperty =
        AvaloniaProperty.Register<TimelineRuler, IBrush>(nameof(TickBrush), Brushes.Gray);
    public IBrush TickBrush { get => GetValue(TickBrushProperty); set => SetValue(TickBrushProperty, value); }

    public static readonly StyledProperty<IBrush> OutsideBrushProperty =
        AvaloniaProperty.Register<TimelineRuler, IBrush>(nameof(OutsideBrush), Brushes.Gray);
    public IBrush OutsideBrush { get => GetValue(OutsideBrushProperty); set => SetValue(OutsideBrushProperty, value); }

    public static readonly StyledProperty<IBrush> RangeBrushProperty =
        AvaloniaProperty.Register<TimelineRuler, IBrush>(nameof(RangeBrush), Brushes.Transparent);
    public IBrush RangeBrush { get => GetValue(RangeBrushProperty); set => SetValue(RangeBrushProperty, value); }

    public static readonly StyledProperty<IBrush> StartBrushProperty =
        AvaloniaProperty.Register<TimelineRuler, IBrush>(nameof(StartBrush), Brushes.MediumSeaGreen);
    public IBrush StartBrush { get => GetValue(StartBrushProperty); set => SetValue(StartBrushProperty, value); }

    public static readonly StyledProperty<IBrush> EndBrushProperty =
        AvaloniaProperty.Register<TimelineRuler, IBrush>(nameof(EndBrush), Brushes.IndianRed);
    public IBrush EndBrush { get => GetValue(EndBrushProperty); set => SetValue(EndBrushProperty, value); }

    public static readonly StyledProperty<IBrush> HoverBrushProperty =
        AvaloniaProperty.Register<TimelineRuler, IBrush>(nameof(HoverBrush), Brushes.SkyBlue);
    public IBrush HoverBrush { get => GetValue(HoverBrushProperty); set => SetValue(HoverBrushProperty, value); }

    public static readonly StyledProperty<IBrush> MenuBrushProperty =
        AvaloniaProperty.Register<TimelineRuler, IBrush>(nameof(MenuBrush), Brushes.Transparent);
    public IBrush MenuBrush { get => GetValue(MenuBrushProperty); set => SetValue(MenuBrushProperty, value); }

    public static readonly StyledProperty<double> MajorTickLengthProperty =
        AvaloniaProperty.Register<TimelineRuler, double>(nameof(MajorTickLength), 19);
    public double MajorTickLength { get => GetValue(MajorTickLengthProperty); set => SetValue(MajorTickLengthProperty, value); }

    public static readonly StyledProperty<double> MinorTickLengthProperty =
        AvaloniaProperty.Register<TimelineRuler, double>(nameof(MinorTickLength), 12);
    public double MinorTickLength { get => GetValue(MinorTickLengthProperty); set => SetValue(MinorTickLengthProperty, value); }

    public static readonly StyledProperty<double> FontSizeProperty =
        Avalonia.Controls.Documents.TextElement.FontSizeProperty.AddOwner<TimelineRuler>();
    public double FontSize { get => GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }

    static TimelineRuler()
    {
        AffectsMeasure<TimelineRuler>(FontSizeProperty, MajorTickLengthProperty);
        AffectsRender<TimelineRuler>(TickBrushProperty, OutsideBrushProperty, RangeBrushProperty,
            StartBrushProperty, EndBrushProperty, HoverBrushProperty, MenuBrushProperty, MajorTickLengthProperty,
            MinorTickLengthProperty, FontSizeProperty, TextElement.ForegroundProperty, TextElement.FontFamilyProperty,
            TextElement.FontWeightProperty, TextElement.FontStyleProperty, TextElement.FontStretchProperty);
    }

    protected override Size MeasureOverride(Size availableSize) => new(0, MajorTickLength + FontSize * 1.5);

    private readonly TimelinePanel _panel;

    private enum Gesture
    {
        None,
        Click,
        Scrub,
        Start,
        End,
    }

    private readonly TimelineCursor _cursor;
    private Gesture _gesture;
    internal bool HasActiveGesture => _gesture != Gesture.None;
    private IPointer? _pointer;
    private Point _origin;
    private int _originalFrame;
    private ValuePreview<int>? _framePreview;
    private int? _menuFrame,
        _hoverFrame;

    internal TimelineRuler(TimelinePanel panel)
    {
        _panel = panel;
        ClipToBounds = true;
        Focusable = true;
        _cursor = new(this, CursorAt);
    }

    internal void RefreshCursor() => _cursor.Refresh();

    private Gesture GestureAt(Point point)
    {
        if (point.Y >= 0 && point.Y <= Bounds.Height)
        {
            double start = _panel.X(_panel.Start), end = _panel.X(_panel.End);
            if (point.X >= start - Bounds.Height - 2 && point.X <= start + 2)
                return Gesture.Start;
            if (point.X >= end - 2 && point.X <= end + Bounds.Height + 2)
                return Gesture.End;
        }
        return Gesture.Click;
    }

    private Cursor CursorAt(Point point)
    {
        if (GestureAt(point) is Gesture.Start or Gesture.End)
            return TimelineCursor.Resize;
        int frame = _panel.Floor(point.X);
        return _panel.IsPlayable(frame) ? TimelineCursor.Hand : Cursor.Default;
    }

    public override void Render(DrawingContext dc)
    {
        var p = _panel;
        dc.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        IBrush LabelBrush(int frame) => p.IsPlayable(frame) ? ForegroundBrush() : OutsideBrush;
        var activeLeft = Math.Clamp(p.X(p.Start), 0, Bounds.Width);
        var activeRight = Math.Clamp(p.X(p.End), activeLeft, Bounds.Width);
        dc.FillRectangle(
            RangeBrush,
            new Rect(activeLeft, 0, activeRight - activeLeft, Bounds.Height)
        );
        double fps = p.A.Timeline.FrameRate.Value;
        double pixelsPerSecond = fps * p.Scale;
        int secondsStep = Math.Max(1, (int)Math.Ceiling(42 / pixelsPerSecond));
        for (
            int s = (int)Math.Floor(p.OffsetFrame / fps);
            s <= p.Floor(Bounds.Width) / fps + 1;
            s++
        )
            if (s % secondsStep == 0)
            {
                int frame = (int)(s * fps);
                dc.DrawText(TimelinePanel.Label(this, $"{s}s", LabelBrush(frame)), new(p.X(frame) + 2, 0));
            }
        p.DrawFrameTicks(dc, Bounds.Width, Bounds.Height, MajorTickLength, MinorTickLength, new Pen(TickBrush),
            new Pen(OutsideBrush), (frame, x) => dc.DrawText(TimelinePanel.Label(this, frame.ToString(), LabelBrush(frame)),
                new(x + 2, Bounds.Height - MajorTickLength - 1)));
        if (_hoverFrame is { } hover)
        {
            double center = p.X(hover) + p.Scale / 2;
            dc.DrawEllipse(HoverBrush, null, new(center, Bounds.Height - 3), 3, 3);
            var frameNumber = hover < 0 ? hover : (long)hover + 1;
            var label = TimelinePanel.Label(this, frameNumber.ToString(Localizer.Current.Culture), LabelBrush(hover));
            dc.DrawText(label, new(center - label.Width / 2, 0));
        }
        if (_menuFrame is { } f)
            dc.FillRectangle(
                MenuBrush,
                new Rect(p.X(f), 0, p.Scale, Bounds.Height)
            );
        dc.FillRectangle(StartBrush, new Rect(p.X(p.Start) - 9, 0, 9, 9));
        dc.FillRectangle(EndBrush, new Rect(p.X(p.End), 0, 9, 9));
    }

    private IBrush ForegroundBrush() =>
        Avalonia.Controls.Documents.TextElement.GetForeground(this) ?? Brushes.Gray;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (HasActiveGesture || _panel.A.Selection.IsPlayingOrScrubbing.Value)
            return;
        var point = e.GetPosition(this);
        var p = _panel;
        var buttons = e.GetCurrentPoint(this).Properties;
        if (buttons.IsRightButtonPressed)
        {
            int frame = p.Floor(point.X);
            var menu = p.CreateMenu("FrameMenu", new FrameMenuActions(p, frame));
            _menuFrame = frame;
            InvalidateVisual();
            menu.Closed += (_, _) =>
            {
                _menuFrame = null;
                InvalidateVisual();
            };
            menu.Open(this);
            e.Handled = true;
            return;
        }
        if (!buttons.IsLeftButtonPressed)
            return;
        _pointer = e.Pointer;
        _origin = point;
        _originalFrame = p.A.Frame;
        _gesture = GestureAt(point);
        Focus();
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var p = _panel;
        var pos = e.GetPosition(this);
        int frame = p.Floor(pos.X);
        int? hover = new Rect(Bounds.Size).Contains(pos) ? frame : null;
        if (_hoverFrame != hover)
        {
            _hoverFrame = hover;
            InvalidateVisual();
        }
        if (e.Pointer != _pointer)
            return;
        if (_gesture == Gesture.Click && ((Vector)(pos - _origin)).Length >= 3)
        {
            _gesture = Gesture.Scrub;
            p.A.Selection.IsPlayingOrScrubbing.Value = true;
            _framePreview = p.A.History.Preview(p.A.Selection.CurrentFrame, "Timeline Interaction");
        }
        var display = p.Display;
        switch (_gesture)
        {
            case Gesture.Scrub:
                double center = Math.Clamp(pos.X, p.X(display.Start) + p.Scale / 2, p.X(display.End) - p.Scale / 2);
                int target = p.Clamp(frame);
                p.SetRulerPreview(display with { Frame = target, PlayheadCenter = center });
                _framePreview!.Update(target);
                break;
            case Gesture.Start:
                int start = Math.Min(frame, display.End - 1);
                p.SetRulerPreview(display with { Start = start, Frame = Math.Max(display.Frame, start) });
                break;
            case Gesture.End:
                int end = Math.Max(frame, display.Start + 1);
                p.SetRulerPreview(display with { End = end, Frame = Math.Min(display.Frame, end - 1) });
                break;
        }
        e.Handled = true;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        _hoverFrame = null;
        InvalidateVisual();
        base.OnPointerExited(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        var mode = _gesture;
        if (e.Pointer != _pointer || e.InitialPressMouseButton != MouseButton.Left)
            return;
        var p = _panel;
        var a = p.A;
        var display = p.Display;
        int frame = mode == Gesture.Click ? p.Clamp(p.Floor(e.GetPosition(this).X)) : display.Frame;
        _framePreview?.Commit();
        var cmd = a.Begin("Timeline Interaction");
        if (mode == Gesture.Start)
            cmd.Set(a.Timeline.PlaybackStart, display.Start);
        if (mode == Gesture.End)
            cmd.Set(a.Timeline.PlaybackEnd, display.End);
        if (frame != _originalFrame)
        {
            if (mode != Gesture.Scrub) cmd.Set(a.Selection.CurrentFrame, frame);
            if (!a.ActiveTrack.IsNull)
                cmd.SelectLayers(a.ActiveTrack.SelectionAt(frame));
        }
        cmd.Commit(
            mode is Gesture.Start or Gesture.End ? CommitPolicy.Group("Timeline") : CommitPolicy.Latest
        );
        EndGesture();
        e.Handled = true;
    }

    internal void EndGesture()
    {
        if (_gesture == Gesture.None)
            return;
        bool wasScrubbing = _gesture == Gesture.Scrub;
        _framePreview?.Dispose(); _framePreview = null;
        _gesture = Gesture.None;
        var pointer = _pointer!;
        _pointer = null;
        _panel.SetRulerPreview(null);
        if (pointer.Captured == this)
            pointer.Capture(null);
        if (wasScrubbing) _panel.A.Selection.IsPlayingOrScrubbing.Value = false;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_gesture != Gesture.None)
        {
            if (AppHotkeys.Interaction.Cancel.IsPressedBy(e))
                EndGesture();
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        if (e.Pointer == _pointer)
            EndGesture();
        base.OnPointerCaptureLost(e);
    }
}

internal sealed class FrameMenuActions(TimelinePanel panel, int frame)
{
    public bool CanDeleteFrame => LayerActions.Map(panel.End, frame, -1) > LayerActions.Map(panel.Start, frame, -1);
    public bool CanSetStart => frame < panel.End;
    public bool CanSetEnd => frame > panel.Start;
    public void Insert() => panel.A.Retime(frame, 1);
    public void Delete() => panel.A.Retime(frame, -1);
    public void SetStart() => panel.A.SetBoundary(true, frame);
    public void SetEnd() => panel.A.SetBoundary(false, frame);
}
