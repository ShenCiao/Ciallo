using System.Diagnostics;
using Avalonia.Controls.Documents;
using Ciallo.Localization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ciallo.Data;
using Ciallo.GuiBinding;
using Ciallo.Widget;
using R3;

namespace Ciallo.GuiControl;

internal readonly record struct TimelineDisplay(int Start, int End, int Frame, double? PlayheadCenter = null);

public sealed partial class TimelinePanel : UserControl
{
    internal DocumentPanels Panels { get; private set; } = null!;
    internal LayerActions A => Panels.Actions;
    internal double Scale = 32,
        OffsetFrame = -5;
    internal double HeaderWidth => RulerHost.Bounds.X;

    internal double X(int key) => (key - OffsetFrame) * Scale;

    internal int Floor(double x) => (int)Math.Floor(x / Scale + OffsetFrame);

    internal int Round(double x) =>
        (int)Math.Round(x / Scale + OffsetFrame, MidpointRounding.AwayFromZero);

    private TimelineDisplay? _rulerPreview;
    internal int Start => _rulerPreview?.Start ?? A.Timeline.PlaybackStart.Value;
    internal int End => _rulerPreview?.End ?? A.Timeline.PlaybackEnd.Value;
    internal TimelineDisplay Display => _rulerPreview ?? new(Start, End, A.Frame);

    internal bool IsPlayable(int frame) => frame >= Start && frame < End;

    // The ruler and the track grid share the same frame boundaries at every zoom level.
    internal void DrawFrameTicks(DrawingContext dc, double width, double height, double majorHeight,
        double minorHeight, IPen normal, IPen outside, Action<int, double>? label = null)
    {
        int step = 1;
        while (step * Scale < 6) step *= 5;
        int first = Floor(0), last = Floor(width);
        first -= first % step;
        for (long key = first; key <= last; key += step)
        {
            int frame = (int)key;
            double x = X(frame);
            bool major = frame % (5 * step) == 0, playable = IsPlayable(frame);
            double opacity = playable ? (major ? 1 : .5) : (major ? .4 : .2);
            using (dc.PushOpacity(opacity))
                dc.DrawLine(playable ? normal : outside, new(x, height - (major ? majorHeight : minorHeight)), new(x, height));
            if (major && frame != 0) label?.Invoke(frame, x);
        }
    }

    internal int Clamp(int frame) => Math.Clamp(frame, Start, End - 1);

    private TimelineRuler _ruler = null!;
    private TimelineScroll _scroll = null!;
    private TimelineLane _background = null!;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(8) };
    private TopLevel? _inputRoot;
    private long _tick;
    private double _fraction;
    private readonly TranslateTransform _headPosition;

    internal void PositionPlayhead()
    {
        var display = Display;
        _headPosition.X = display.PlayheadCenter is { } center ? center - Scale / 2 : X(display.Frame);
    }

    internal void SetRulerPreview(TimelineDisplay? preview)
    {
        var previous = Display;
        _rulerPreview = preview;
        var current = Display;
        if (current == previous)
            return;
        PositionPlayhead();
        if (current.Start != previous.Start || current.End != previous.End)
            Panels.Schedule();
        else if (current.Frame != previous.Frame)
            Panels.Schedule(frameOnly: true);
    }

    internal bool Playing => _timer.IsEnabled;

    public TimelinePanel()
    {
        InitializeComponent();
        double headerFraction = AppPreference.TimelineTrackHeaderFraction;
        Area.ColumnDefinitions[0].Width = new GridLength(headerFraction, GridUnitType.Star);
        Area.ColumnDefinitions[1].Width = new GridLength(1 - headerFraction, GridUnitType.Star);
        _headPosition = (TranslateTransform)Playhead.RenderTransform!;
        PreviewDocument.Attach(this, doc => new DocumentPanels(doc, timeline: this), () => Panels is null);
        NewTrack.Click += (_, _) => A.Add(A.Selection.PrimaryLayer, track: true, toolbar: true);
        Cel.Click += (_, _) => A.NewCel(A.ActiveTrack, A.Frame);
        First.Click += (_, _) => Go(Start);
        Previous.Click += (_, _) => Go(A.Frame - 1);
        Play.Click += (_, _) => TogglePlay();
        Next.Click += (_, _) => Go(A.Frame + 1);
        Last.Click += (_, _) => Go(End - 1);
        _timer.Tick += (_, _) => Advance();
    }

    private void RememberTrackSplit(object? sender, VectorEventArgs e)
    {
        // Persist the requested split, not the width imposed by a temporarily narrow dock.
        double header = Area.ColumnDefinitions[0].Width.Value;
        AppPreference.TimelineTrackHeaderFraction = header / (header + Area.ColumnDefinitions[1].Width.Value);
    }

    internal void Bind(DocumentPanels panels, CompositeDisposable bindings)
    {
        Panels = panels;
        EditScope.SetHistory(Toolbar, A.History);
        Toolbar.DataContext = A.Timeline;
        RulerHost.Child = _ruler = new(this);
        A.Timeline.FrameRate.Subscribe(_ => _ruler.InvalidateVisual()).AddTo(bindings);
        ScrollHost.Child = _scroll = new(this);
        BackgroundHost.Child = _background = new(panels, default);
        Tracks.Bind(panels);
        Playhead.Width = Scale;
    }

    private void Go(int frame)
    {
        int target = Clamp(frame);
        if (A.Frame != target)
            A.Navigate(target, group: true);
    }

    internal void Refresh()
    {
        Cel.IsVisible = !A.ActiveTrack.IsNull;
        _ruler.RefreshCursor();
        _scroll.Refresh();
        _ruler.InvalidateVisual();
        _background.InvalidateVisual();
    }

    internal void ViewChanged()
    {
        Playhead.Width = Scale;
        PositionPlayhead();
        Refresh();
        Tracks.UpdateRows();
    }

    private void TogglePlay()
    {
        if (Playing)
        {
            Stop();
            return;
        }
        if (_ruler.HasActiveGesture || A.Selection.IsPlayingOrScrubbing.Value)
            return;
        A.Selection.IsPlayingOrScrubbing.Value = true;
        int frame = Clamp(A.Frame);
        A.Selection.CurrentFrame.Value = frame >= End - 1 ? Start : frame;
        _fraction = 0;
        _tick = Stopwatch.GetTimestamp();
        Serilog.Log.Information("PlaybackStarted {Frame} {FirstFrame} {EndExclusive} {FrameRate} {Loop}",
            A.Frame, Start, End, A.Timeline.FrameRate.Value, A.Timeline.LoopPlaybackEnabled.Value);
        _timer.Start();
        ((AppIcon)Play.Content!).Glyph = "stop";
        DocumentPanels.DescribeButton(Play, "Stop playback");
        _inputRoot = TopLevel.GetTopLevel(this)!;
        _inputRoot.AddHandler(PointerPressedEvent, BlockPointer, RoutingStrategies.Tunnel);
        _inputRoot.AddHandler(KeyDownEvent, BlockKey, RoutingStrategies.Tunnel);
    }

    private void BlockPointer(object? sender, PointerPressedEventArgs e)
    {
        if (
            e.GetCurrentPoint(this).Properties.IsMiddleButtonPressed
            || e.Source is Visual v && (v == Play || Play.IsVisualAncestorOf(v))
        )
            return;
        e.Handled = true;
    }

    private void BlockKey(object? sender, KeyEventArgs e) => e.Handled = true;

    private void Advance()
    {
        long now = Stopwatch.GetTimestamp();
        _fraction +=
            (now - _tick) / (double)Stopwatch.Frequency * Math.Max(1, A.Timeline.FrameRate.Value);
        _tick = now;
        int steps = (int)_fraction;
        if (steps == 0)
            return;
        _fraction -= steps;
        long target = (long)A.Frame + steps;
        if (A.Timeline.LoopPlaybackEnabled.Value)
            A.Selection.CurrentFrame.Value = Start + (int)((target - Start) % (End - Start));
        else
        {
            A.Selection.CurrentFrame.Value = (int)Math.Min(target, End - 1);
            if (target >= End - 1)
                Stop();
        }
    }

    private void Stop(bool select = true)
    {
        if (!Playing)
            return;
        _timer.Stop();
        Serilog.Log.Information("PlaybackStopped {Frame}", A.Frame);
        _inputRoot!.RemoveHandler(PointerPressedEvent, BlockPointer);
        _inputRoot.RemoveHandler(KeyDownEvent, BlockKey);
        _inputRoot = null;
        ((AppIcon)Play.Content!).Glyph = "play";
        DocumentPanels.DescribeButton(Play, "Play");
        if (select && !A.ActiveTrack.IsNull)
            A.Selection.SelectedLayers.Value = A.ActiveTrack.SelectionAt(A.Frame);
        A.Selection.IsPlayingOrScrubbing.Value = false;
    }

    internal void Unbind()
    {
        Stop(false);
        _ruler.EndGesture();
        Toolbar.DataContext = null;
        EditScope.SetHistory(Toolbar, null);
        Tracks.Unbind();
        RulerHost.Child = ScrollHost.Child = BackgroundHost.Child = null;
        Panels = null!;
    }

    internal static FormattedText Label(Control owner, string text, IBrush brush) => new(
        text, Localizer.Current.Culture, FlowDirection.LeftToRight,
        new Typeface(TextElement.GetFontFamily(owner), TextElement.GetFontStyle(owner),
            TextElement.GetFontWeight(owner), TextElement.GetFontStretch(owner)),
        TextElement.GetFontSize(owner), brush);
}
