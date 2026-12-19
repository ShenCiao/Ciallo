using Ciallo.Input;
using Ciallo.Localization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Ciallo.Data;
using Ciallo.Widget;
using Frent;
using ObservableCollections;

namespace Ciallo.GuiControl;

public sealed class TimelineLane : Decorator
{
    private readonly DocumentPanels _panels;
    private readonly Entity _track;
    private TimelinePanel Timeline => _panels.Timeline;
    private ObservableSortedList<int, Entity> Map => _track.Get<FolderLayerSetting>().Exposures!;
    private double ButtonWidthFor(double rowHeight) => Math.Min(Timeline.Scale / 2, rowHeight);
    private double ButtonWidth => ButtonWidthFor(Bounds.Height);
    private int? _key,
        _context,
        _destination,
        _editing;
    private Span? _span;
    private double _press;
    private IPointer? _pointer;
    private TextBox? _editor;
    private readonly TimelineCursor? _cursor;
    private readonly Dictionary<int, Button> _buttons = new();
    private readonly ExposureControls? _controls;

    private readonly record struct Span(int Key, int Tip, int? Next, double Left);

    internal TimelineLane(DocumentPanels panels, Entity track)
    {
        _panels = panels;
        _track = track;
        ClipToBounds = true;
        Focusable = true;
        if (!track.IsNull)
        {
            Child = _controls = new(this);
            _cursor = new(this, point => CursorAt(point.X));
            // A real Button handles these events to update its Fluent face. The lane owns the
            // timeline operation: a release is either navigation or a completed drag, never both.
            AddHandler(PointerPressedEvent, Press, RoutingStrategies.Bubble, handledEventsToo: true);
            AddHandler(PointerReleasedEvent, Release, RoutingStrategies.Bubble, handledEventsToo: true);
            SizeChanged += (_, _) => SyncButtons();
        }
    }

    private Span? SpanAt(int i)
    {
        int key = Map.GetKeyAtIndex(i);
        var p = Timeline;
        if (Map.GetValueAtIndex(i) == _track || key >= p.End)
            return null;
        int? next = i + 1 < Map.Count ? Map.GetKeyAtIndex(i + 1) : null;
        if (key < p.Start && (next == null || next < p.Start || next >= p.End))
            return null;
        int tip = Math.Min(next ?? p.End, p.End);
        double left = key < p.Start ? p.X(p.Start) : p.X(key) + ButtonWidth;
        return p.X(tip) - left > 6 ? new(key, tip, next, left) : null;
    }

    public static readonly StyledProperty<IBrush> KeyBrushProperty =
        AvaloniaProperty.Register<TimelineLane, IBrush>(nameof(KeyBrush), Brushes.Transparent);
    public IBrush KeyBrush { get => GetValue(KeyBrushProperty); set => SetValue(KeyBrushProperty, value); }

    public static readonly StyledProperty<IPen> GridPenProperty =
        AvaloniaProperty.Register<TimelineLane, IPen>(nameof(GridPen), new Avalonia.Media.Immutable.ImmutablePen(Brushes.Gray));
    public IPen GridPen { get => GetValue(GridPenProperty); set => SetValue(GridPenProperty, value); }

    public static readonly StyledProperty<IBrush> ExposureBrushProperty =
        AvaloniaProperty.Register<TimelineLane, IBrush>(nameof(ExposureBrush), Brushes.SlateGray);
    public IBrush ExposureBrush { get => GetValue(ExposureBrushProperty); set => SetValue(ExposureBrushProperty, value); }

    public static readonly StyledProperty<IBrush> TickBrushProperty = TimelineRuler.TickBrushProperty.AddOwner<TimelineLane>();
    public IBrush TickBrush { get => GetValue(TickBrushProperty); set => SetValue(TickBrushProperty, value); }
    public static readonly StyledProperty<IBrush> OutsideBrushProperty = TimelineRuler.OutsideBrushProperty.AddOwner<TimelineLane>();
    public IBrush OutsideBrush { get => GetValue(OutsideBrushProperty); set => SetValue(OutsideBrushProperty, value); }

    public static readonly StyledProperty<IBrush> StartBrushProperty = TimelineRuler.StartBrushProperty.AddOwner<TimelineLane>();
    public IBrush StartBrush { get => GetValue(StartBrushProperty); set => SetValue(StartBrushProperty, value); }
    public static readonly StyledProperty<IBrush> EndBrushProperty = TimelineRuler.EndBrushProperty.AddOwner<TimelineLane>();
    public IBrush EndBrush { get => GetValue(EndBrushProperty); set => SetValue(EndBrushProperty, value); }

    static TimelineLane() => AffectsRender<TimelineLane>(KeyBrushProperty, GridPenProperty, ExposureBrushProperty, TickBrushProperty, OutsideBrushProperty,
        StartBrushProperty, EndBrushProperty, TextElement.FontSizeProperty, TextElement.FontFamilyProperty,
        TextElement.FontStyleProperty, TextElement.FontWeightProperty, TextElement.FontStretchProperty, TextElement.ForegroundProperty);

    public override void Render(DrawingContext dc)
    {
        base.Render(dc);
        dc.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        var p = Timeline;
        double h = Bounds.Height,
            w = Bounds.Width;
        using var clip = dc.PushClip(new Rect(0, 0, w, h));
        if (_track.IsNull)
        {
            p.DrawFrameTicks(dc, w, h, h, h, new Pen(TickBrush), new Pen(OutsideBrush));
            void Boundary(int frame, IBrush brush) => dc.DrawLine(new Pen(brush), new(p.X(frame), 0), new(p.X(frame), h));
            Boundary(p.Start, StartBrush);
            Boundary(p.End, EndBrush);
            return;
        }
        var map = Map;
        dc.DrawLine(GridPen, new(0, h - 1), new(w, h - 1));
        if (_context is { } menu)
            dc.FillRectangle(KeyBrush, new Rect(p.X(menu), 0, p.Scale, h));
        if (_destination is { } dest && (_span.HasValue || !map.ContainsKey(dest)))
            dc.FillRectangle(KeyBrush, new Rect(p.X(dest), 0, _key.HasValue ? ButtonWidth : p.Scale, h));
        int from = Math.Max(0, map.FloorIndex(p.Floor(0)));
        for (int i = from; i < map.Count; i++)
        {
            int key = map.GetKeyAtIndex(i);
            double x = p.X(key);
            if (x > w)
                break;
            var cel = map.GetValueAtIndex(i);
            bool blank = cel == _track;
            if (blank && x + ButtonWidth > 0)
            {
                var rect = new Rect(x + 1, 2, Math.Max(1, ButtonWidth - 2), Math.Max(1, h - 4));
                dc.DrawRectangle(null, new Pen(ExposureBrush), rect);
                dc.DrawLine(new Pen(ExposureBrush), rect.BottomLeft, rect.TopRight);
            }
            if (SpanAt(i) is { } span)
            {
                double tip = p.X(_span == span && _destination is { } end ? end : span.Tip);
                IBrush color = cel.Get<CommonLayerSetting>().MarkColor.Value is { } v
                    ? new SolidColorBrush(DocumentPanels.ColorOf(v))
                    : ExposureBrush;
                var pen = new Pen(color);
                double y = h * .65;
                dc.DrawLine(pen, new(span.Left, y), new(tip - 2, y));
                dc.DrawLine(pen, new(tip - 7, y - 3), new(tip - 2, y));
                dc.DrawLine(pen, new(tip - 7, y + 3), new(tip - 2, y));
            }
            if (!blank && key != _editing)
            {
                var slot = NameSlot(key, i, Bounds.Size);
                if (slot.Width > 0 && slot.Right > 0)
                {
                    using var clipName = dc.PushClip(slot);
                    dc.DrawText(NameLabel(cel), slot.Position);
                }
            }
        }
    }

    private Rect NameSlot(int key, int index, Size size)
    {
        double left = Timeline.X(key) + ButtonWidthFor(size.Height) + 2;
        double right = index + 1 < Map.Count ? Math.Min(size.Width, Timeline.X(Map.GetKeyAtIndex(index + 1)) - 6) : size.Width;
        return new Rect(left, 1, Math.Max(0, right - left), Math.Max(0, size.Height - 1));
    }

    private FormattedText NameLabel(Entity cel) => TimelinePanel.Label(this, cel.LayerName(), TextElement.GetForeground(this) ?? Brushes.Gray);

    internal void Refresh()
    {
        SyncButtons();
        _cursor!.Refresh();
        InvalidateVisual();
    }

    private void SyncButtons()
    {
        int first = Timeline.Floor(0), last = Timeline.Floor(Bounds.Width);
        var map = Map;
        foreach (var (frame, button) in _buttons)
        {
            if (((frame >= first && frame <= last) || frame == _key) &&
                map.TryGetValue(frame, out var cel) && cel != _track)
            {
                LayerMark.Apply(button, cel.Get<CommonLayerSetting>().MarkColor.Value);
                continue;
            }
            _controls!.Children.Remove(button);
            _buttons.Remove(frame);
        }
        for (int i = Math.Max(0, map.FloorIndex(first)); i < map.Count; i++)
        {
            int frame = map.GetKeyAtIndex(i);
            if (frame > last) break;
            var cel = map.GetValueAtIndex(i);
            if (frame < first || cel == _track || _buttons.ContainsKey(frame)) continue;
            var button = new Button { Classes = { "cel" }, Focusable = false };
            button.PointerCaptureLost += (_, e) =>
            {
                if (e.Pointer == _pointer) Reset(releaseCapture: false);
            };
            LayerMark.Apply(button, cel.Get<CommonLayerSetting>().MarkColor.Value);
            _buttons.Add(frame, button);
            _controls!.Children.Add(button);
        }
        _controls!.InvalidateArrange();
    }

    private sealed class ExposureControls(TimelineLane lane) : Panel
    {
        protected override Size MeasureOverride(Size availableSize)
        {
            foreach (var child in Children) child.Measure(availableSize);
            // The track header determines row height, even while renaming a cel.
            return default;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            foreach (var (frame, button) in lane._buttons)
                button.Arrange(new Rect(lane.Timeline.X(frame), 0, lane.ButtonWidthFor(finalSize.Height), finalSize.Height));
            if (lane._editing is { } key && lane._editor is { } editor)
            {
                var slot = lane.NameSlot(key, lane.Map.FloorIndex(key), finalSize);
                // At tight zoom the display label may be fully clipped. Menu rename still needs room to type.
                double left = Math.Clamp(slot.X, 0, finalSize.Width);
                double width = Math.Min(finalSize.Width - left, Math.Max(slot.Width, editor.DesiredSize.Width));
                editor.Arrange(new Rect(left, slot.Y, width, Math.Min(slot.Height, editor.DesiredSize.Height)));
            }
            return finalSize;
        }
    }

    private (int? Key, Span? Arrow) Hit(double x)
    {
        int frame = Timeline.Floor(x);
        int i = Map.FloorIndex(frame);
        if (i < 0)
            return default;
        if (SpanAt(i) is { } span)
        {
            double tip = Timeline.X(span.Tip);
            if (tip <= Bounds.Width && x >= tip - ButtonWidth && x < tip)
                return (null, span);
        }
        return Map.GetKeyAtIndex(i) == frame && x < Timeline.X(frame) + ButtonWidth
            ? (frame, null) : default;
    }

    private Cursor CursorAt(double x)
    {
        if (_span.HasValue)
            return TimelineCursor.Resize;
        var hit = Hit(x);
        if (hit.Arrow.HasValue)
            return TimelineCursor.Resize;
        return hit.Key.HasValue ? TimelineCursor.Hand : Cursor.Default;
    }

    private void Press(object? sender, PointerPressedEventArgs e)
    {
        if (_editor != null || _pointer != null)
            return;
        var point = e.GetPosition(this);
        var x = point.X;
        var key = Timeline.Floor(x);
        var buttons = e.GetCurrentPoint(this).Properties;
        if (buttons.IsRightButtonPressed)
        {
            Menu(key);
            e.Handled = true;
            return;
        }
        if (!buttons.IsLeftButtonPressed)
            return;
        int i = Map.FloorIndex(key);
        if (i < 0)
            return;
        int source = Map.GetKeyAtIndex(i);
        if (e.ClickCount == 2 && Map[source] != _track)
        {
            var slot = NameSlot(source, i, Bounds.Size);
            var text = NameLabel(Map[source]);
            if (slot.Contains(point) && point.X < slot.X + text.Width && point.Y < slot.Y + text.Height)
            {
                Rename(source);
                e.Handled = true;
                return;
            }
        }
        (_key, _span) = Hit(x);
        if (_key == null && _span == null)
            return;
        _press = x;
        Focus();
        // Keep the pressed button as the capture owner so its native press/hover feedback
        // survives dragging. Blank exposures and duration handles are drawn by the lane.
        e.Pointer.Capture(_key is { } frame && _buttons.TryGetValue(frame, out var button) ? button : this);
        _pointer = e.Pointer;
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_pointer == null)
            return;
        double x = e.GetPosition(this).X;
        if (!_destination.HasValue && Math.Abs(x - _press) <= 3)
            return;
        int dest = Timeline.Round(x);
        if (_span is { } span)
        {
            dest = Math.Max(span.Key + 1, dest);
            if (span.Next is { } next && next != span.Tip)
                dest = Math.Min(dest, next);
        }
        _destination = dest;
        InvalidateVisual();
        e.Handled = true;
    }

    private void Release(object? sender, PointerReleasedEventArgs e)
    {
        if (e.Pointer != _pointer || e.InitialPressMouseButton != MouseButton.Left)
            return;
        var a = _panels.Actions;
        var target = _destination;
        var key = _key;
        var span = _span;
        Reset();
        if (key is { } k)
        {
            if (target is not { } frame)
                a.Navigate(k, _track);
            else if (!Map.ContainsKey(frame))
                a.Begin("Move Exposure").RemoveKey(Map, k).Put(Map, frame, Map[k]).Commit();
        }
        else if (span is { } s && target is { } tip && tip != s.Tip)
        {
            var cmd = a.Begin("Change Exposure Duration");
            if (s.Next == s.Tip)
                LayerActions.Shift(cmd, _track, Math.Min(tip, s.Tip), tip - s.Tip);
            else if (!Map.ContainsKey(tip))
                cmd.Put(Map, tip, _track);
            cmd.Commit();
        }
        e.Handled = true;
    }

    private void Reset(bool releaseCapture = true)
    {
        _key = null;
        _span = null;
        _destination = null;
        var pointer = _pointer;
        _pointer = null;
        if (releaseCapture) pointer!.Capture(null);
        _cursor!.Refresh();
        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        if (e.Pointer == _pointer) Reset(releaseCapture: false);
        base.OnPointerCaptureLost(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (AppHotkeys.Interaction.Cancel.IsPressedBy(e) && _pointer != null)
        {
            Reset();
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    private void Menu(int key)
    {
        var actions = new ExposureMenuActions(_panels.Actions, _track, key, Map, () => Rename(key));
        var menu = Timeline.CreateMenu("ExposureMenu", actions);
        foreach (var cel in _track.Node().Children)
        {
            var item = new MenuItem { Header = cel.LayerName() };
            item.Click += (_, _) => actions.Put(cel);
            menu.Items.Add(item);
        }
        _context = key;
        InvalidateVisual();
        menu.Closed += (_, _) =>
        {
            _context = null;
            InvalidateVisual();
        };
        menu.Open(this);
    }

    private void Rename(int key)
    {
        var cel = Map[key];
        var editor = _editor = new TextBox { Classes = { "inlineRename" } };
        var nameBinding = _panels.Actions.BindRename(editor, cel);
        _editing = key;
        editor.ZIndex = 1;
        _controls!.Children.Add(editor);
        InvalidateVisual();
        editor.Focus();
        editor.SelectAll();
        void Finish(bool commit)
        {
            if (_editor != editor)
                return;
            _editor = null;
            _editing = null;
            _controls!.Children.Remove(editor);
            InvalidateVisual();
            if (
                commit
                && cel.IsAlive
                && cel.Tagged<ToSerializeTag>()
                && Map.TryGetValue(key, out var value)
                && value == cel
            )
                nameBinding.UpdateSource();
            nameBinding.Dispose();
        }
        editor.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Finish(false);
                e.Handled = true;
            }
        };
        editor.LostFocus += (_, _) => Finish(true);
    }
}

internal sealed class ExposureMenuActions(LayerActions actions, Entity track, int key, ObservableSortedList<int, Entity> exposures, Action rename)
{
    private readonly Entity? _original = exposures.TryGetValue(key, out var cel) ? cel : null;
    public bool Exists => _original.HasValue;
    public bool HasCel => Exists && _original != track;
    public string DeleteLabel => Localizer.Current[HasCel ? "Delete Cel" : "Delete Blank"];
    public string InsertLabel => Localizer.Current[Exists ? "Replace Cel:" : "Insert Cel:"];
    public void DuplicateCel() => actions.DuplicateCel(track, key);
    public void NewCel() => actions.NewCel(track, key, true);
    public void Rename() => Dispatcher.UIThread.Post(rename);
    public void Remove() => actions.Begin("Remove Exposure").RemoveKey(exposures, key).Commit();
    public void InsertBlank() => Put(track);
    internal void Put(Entity cel) => actions.Begin(Exists ? "Replace Cel" : "Insert Cel").Put(exposures, key, cel).Commit();
}
