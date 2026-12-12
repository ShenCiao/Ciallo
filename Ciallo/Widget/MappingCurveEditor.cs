using System.Collections.Immutable;
using System.ComponentModel;
using System.Numerics;
using Avalonia;
using Avalonia.Data;
using Avalonia.Input;
using Ciallo.Geometry;
using Ciallo.Localization;
using ScottPlot;
using ScottPlot.Plottables;
using AvCursor = Avalonia.Input.Cursor;

namespace Ciallo.Widget;

public enum CurveKind { Pressure, Radial, GlobalPressure }

public sealed class MappingCurveEditor : ChartControl
{
    public const int MaximumNodes = 12;
    private const float NodeSpacing = 0.001f;
    private const double HitRadius = 10;
    private const double DeleteRim = 24;
    private static readonly AvCursor AddCursor = new(StandardCursorType.Cross);
    private static readonly AvCursor MoveCursor = new(StandardCursorType.SizeAll);
    private static readonly AvCursor DeleteCursor = new(StandardCursorType.No);

    public static readonly StyledProperty<ImmutableArray<Vector2>> CurveProperty =
        AvaloniaProperty.Register<MappingCurveEditor, ImmutableArray<Vector2>>(nameof(Curve),
            MappingCurveFactory.Linear(), defaultBindingMode: BindingMode.TwoWay, validate: NaturalCubicSpline.IsValidMapping);
    public static readonly StyledProperty<float> MinimumValueProperty =
        AvaloniaProperty.Register<MappingCurveEditor, float>(nameof(MinimumValue));
    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<MappingCurveEditor, bool>(nameof(IsReadOnly));

    public static readonly StyledProperty<CurveKind> KindProperty =
        AvaloniaProperty.Register<MappingCurveEditor, CurveKind>(nameof(Kind));
    public static readonly StyledProperty<Avalonia.Media.Color> DeleteColorProperty =
        AvaloniaProperty.Register<MappingCurveEditor, Avalonia.Media.Color>(nameof(DeleteColor));
    public static readonly DirectProperty<MappingCurveEditor, string> ReadoutProperty =
        AvaloniaProperty.RegisterDirect<MappingCurveEditor, string>(nameof(Readout), editor => editor.Readout);

    public CurveKind Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public Avalonia.Media.Color DeleteColor { get => GetValue(DeleteColorProperty); set => SetValue(DeleteColorProperty, value); }
    private string _readout = "";
    public string Readout { get => _readout; private set => SetAndRaise(ReadoutProperty, ref _readout, value); }
    protected override bool Square => Kind == CurveKind.GlobalPressure;
    protected override bool ShowScale => Square;
    protected override AxisLimits DataLimits => new(0, 1, 0, 1);

    private readonly Scatter _identity, _line, _nodes, _nodeCenters, _guide;
    private readonly Coordinates[] _guidePoints = new Coordinates[3];
    private readonly List<Coordinates> _samples = new(272);
    private readonly List<Coordinates> _nodePoints = new(12);
    private readonly Coordinates[] _selectedPoint = new Coordinates[1];
    private readonly Scatter _selection;
    private double[] _sampleXs = new double[257 + MaximumNodes];
    private volatile PlotCoordinates? _coordinates;
    private sealed record PlotCoordinates(ScottPlot.PixelRect Rect, AxisLimits Limits)
    {
        public Vector2 FromPixel(Point p) => new(
            (float)(Limits.Left + (p.X - Rect.Left) / Rect.Width * Limits.HorizontalSpan),
            (float)(Limits.Top - (p.Y - Rect.Top) / Rect.Height * Limits.VerticalSpan));

        public Point ToPixel(Vector2 p) => new(
            Rect.Left + (p.X - Limits.Left) / Limits.HorizontalSpan * Rect.Width,
            Rect.Top + (Limits.Top - p.Y) / Limits.VerticalSpan * Rect.Height);
    }
    private int _selected = -1;
    private IPointer? _dragPointer;
    private Vector2 _dragOffset;
    private ImmutableArray<Vector2> _beforeDrag;
    private bool _editing;
    private bool _deletePending;
    private Point? _pointerPosition;

    public ImmutableArray<Vector2> Curve { get => GetValue(CurveProperty); set => SetValue(CurveProperty, value); }
    public float MinimumValue { get => GetValue(MinimumValueProperty); set => SetValue(MinimumValueProperty, value); }
    public bool IsReadOnly { get => GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }

    public MappingCurveEditor()
    {
        Cursor = AvCursor.Default;
        Plot.Axes.Bottom.TickGenerator = PercentTicks();
        _identity = Plot.Add.Scatter(new double[] { 0, 1 }, new double[] { 0, 1 });
        _identity.LinePattern = LinePattern.Dashed;
        _identity.MarkerSize = 0;
        _guide = Plot.Add.Scatter(_guidePoints);
        _guide.LinePattern = LinePattern.Dotted;
        _guide.MarkerSize = 0;
        _line = Plot.Add.Scatter(_samples);
        _line.MarkerSize = 0;
        _nodes = Plot.Add.Scatter(_nodePoints);
        _nodes.LineWidth = 0;
        _nodes.MarkerSize = 10;
        _nodeCenters = Plot.Add.Scatter(_nodePoints);
        _nodeCenters.LineWidth = 0;
        _nodeCenters.MarkerSize = 6;
        _selection = Plot.Add.Scatter(_selectedPoint);
        _selection.MarkerSize = 14;
        _selection.MarkerLineWidth = 2;
        // Publish an immutable viewport after rendering. Pointer input must not wait for Plot.Sync.
        Plot.RenderManager.RenderFinished += (_, render) =>
            _coordinates = new PlotCoordinates(render.DataRect, render.AxisLimits);
    }

    private bool InDomain(Vector2 p) => p.X is >= 0 and <= 1 && p.Y >= MinimumValue && p.Y <= 1;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == CurveProperty)
        {
            if (!_editing)
            {
                _selected = -1;
                EndDrag();
            }
            InvalidatePlot();
            UpdateReadout();
            UpdateCursor();
        }
        else if (change.Property == KindProperty || change.Property == DeleteColorProperty)
        {
            if (change.Property == KindProperty) InvalidateMeasure();
            InvalidatePlot();
        }
        else if (change.Property == IsReadOnlyProperty || change.Property == IsEffectivelyEnabledProperty)
        {
            if (IsReadOnly || !IsEffectivelyEnabled) EndDrag();
            UpdateCursor();
        }
    }

    private int PrepareSampleXs(ImmutableArray<Vector2> nodes)
    {
        // Include every knot so short segments still reach their nodes. Reuse the sorting buffer.
        if (_sampleXs.Length < 257 + nodes.Length) Array.Resize(ref _sampleXs, 257 + nodes.Length);
        for (int i = 0; i <= 256; i++) _sampleXs[i] = i / 256.0;
        int count = 257;
        foreach (var p in nodes) _sampleXs[count++] = p.X;
        Array.Sort(_sampleXs, 0, count);
        return count;
    }

    protected override void UpdatePlot()
    {
        // Preview the result without committing deletion to the bound model until pointer release.
        var previewNodes = _deletePending ? Curve.RemoveAt(_selected) : Curve;
        var curve = new NaturalCubicSpline(previewNodes);
        int count = PrepareSampleXs(previewNodes);
        var ink = ToPlot(CurveColor);
        _identity.IsVisible = Kind != CurveKind.Radial;
        _identity.Color = ToPlot(AxisColor).WithOpacity(.5);
        _guide.Color = ink.WithOpacity(.65);
        _line.Color = ink;
        _line.LineWidth = (float)CurveWidth;
        _nodes.Color = ink;
        _nodeCenters.Color = ToPlot(PlotAreaColor);

        _samples.Clear();
        for (int i = 0; i < count; i++)
        {
            if (i > 0 && _sampleXs[i] == _sampleXs[i - 1]) continue;
            float x = (float)_sampleXs[i];
            _samples.Add(new Coordinates(x, curve.Sample(x)));
        }
        _nodePoints.Clear();
        foreach (var p in previewNodes) _nodePoints.Add(new Coordinates(p.X, p.Y));
        _selection.IsVisible = _selected >= 0;
        _guide.IsVisible = _selection.IsVisible && !_deletePending;
        if (_selected >= 0)
        {
            var p = Curve[_selected];
            _guidePoints[0] = new Coordinates(0, p.Y);
            _guidePoints[1] = _selectedPoint[0] = new Coordinates(p.X, p.Y);
            _guidePoints[2] = new Coordinates(p.X, 0);
            _selection.MarkerShape = _deletePending ? MarkerShape.Eks : MarkerShape.OpenCircleWithDot;
            _selection.Color = _deletePending ? ToPlot(DeleteColor) : ink;
        }
    }

    private Vector2 Position(Point position) => _coordinates!.FromPixel(position);

    private int HitNode(Point position)
    {
        int nearest = -1;
        double distance = HitRadius * HitRadius;
        var coordinates = _coordinates!;
        for (int i = 0; i < Curve.Length; i++)
        {
            var pixel = coordinates.ToPixel(Curve[i]);
            double dx = position.X - pixel.X, dy = position.Y - pixel.Y;
            double candidate = dx * dx + dy * dy;
            if (candidate <= distance) { nearest = i; distance = candidate; }
        }
        return nearest;
    }

    private bool HitCurve(Point position)
    {
        var curve = new NaturalCubicSpline(Curve);
        var coordinates = _coordinates!;
        int count = PrepareSampleXs(Curve);
        var previous = coordinates.ToPixel(new Vector2(0, curve.Sample(0)));
        for (int i = 1; i < count; i++)
        {
            float x = (float)_sampleXs[i];
            var next = coordinates.ToPixel(new Vector2(x, curve.Sample(x)));
            var segment = next - previous;
            double lengthSquared = segment.X * segment.X + segment.Y * segment.Y;
            if (lengthSquared > 0)
            {
                var offset = position - previous;
                double t = Math.Clamp((offset.X * segment.X + offset.Y * segment.Y) / lengthSquared, 0, 1);
                var distance = offset - segment * t;
                if (distance.X * distance.X + distance.Y * distance.Y <= HitRadius * HitRadius) return true;
            }
            previous = next;
        }
        return false;
    }

    private void UpdateReadout()
    {
        Readout = _deletePending ? Localizer.Current["ReleaseToDelete"] : _selected < 0
            ? ""
            : $"{Curve[_selected].X:0.#%} → {Curve[_selected].Y:0.#%}";
    }

    private void UpdateCursor()
    {
        if (IsReadOnly || !IsEffectivelyEnabled || _coordinates is null)
            Cursor = AvCursor.Default;
        else if (_deletePending)
            Cursor = DeleteCursor;
        else if (_dragPointer is not null || (_pointerPosition is { } position && HitNode(position) >= 0))
            Cursor = MoveCursor;
        else if (_pointerPosition is { } p && InDomain(Position(p)))
            Cursor = AddCursor;
        else
            Cursor = AvCursor.Default;
    }

    private void SetDeletePending(bool pending)
    {
        if (_deletePending == pending) return;
        _deletePending = pending;
        InvalidatePlot();
        UpdateReadout();
        UpdateCursor();
    }

    private void DragTo(Point position)
    {
        var rect = _coordinates!.Rect;
        bool outside = position.X < rect.Left - DeleteRim || position.X > rect.Right + DeleteRim ||
                       position.Y < rect.Top - DeleteRim || position.Y > rect.Bottom + DeleteRim;
        SetDeletePending(Curve.Length > 1 && outside);
        if (!_deletePending) MoveSelected(Position(position) + _dragOffset);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (IsReadOnly || _dragPointer is not null || _coordinates is not { Rect.Width: > 0, Rect.Height: > 0 } ||
            !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Focus();
        var position = e.GetPosition(this);
        _pointerPosition = position;
        var point = Position(position);
        _selected = HitNode(position);
        _beforeDrag = Curve;
        if (_selected < 0 && Curve.Length < MaximumNodes &&
            InDomain(point) && HitCurve(position))
        {
            int index = 0;
            while (index < Curve.Length && Curve[index].X < point.X) index++;
            if ((index == 0 || point.X - Curve[index - 1].X >= NodeSpacing) &&
                (index == Curve.Length || Curve[index].X - point.X >= NodeSpacing))
            {
                _selected = index;
                Commit(Curve.Insert(index, point));
            }
        }
        if (_selected >= 0)
        {
            _dragOffset = Curve[_selected] - point;
            _dragPointer = e.Pointer;
            e.Pointer.Capture(this);
        }
        InvalidatePlot();
        UpdateReadout();
        UpdateCursor();
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        _pointerPosition = e.GetPosition(this);
        if (_dragPointer == e.Pointer)
        {
            DragTo(_pointerPosition.Value);
            e.Handled = true;
        }
        UpdateCursor();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_dragPointer is null) _pointerPosition = null;
        UpdateCursor();
    }

    private void MoveSelected(Vector2 point)
    {
        float left = _selected == 0 ? 0 : Curve[_selected - 1].X;
        float right = _selected == Curve.Length - 1 ? 1 : Curve[_selected + 1].X;
        // Imported nodes can be closer than the usual edit spacing; keep their current position reachable.
        float min = _selected == 0 ? 0 : Math.Min(left + NodeSpacing, Curve[_selected].X);
        float max = _selected == Curve.Length - 1 ? 1 : Math.Max(right - NodeSpacing, Curve[_selected].X);
        point = new(Math.Clamp(point.X, min, max), Math.Clamp(point.Y, MinimumValue, 1));
        if (point != Curve[_selected]) Commit(Curve.SetItem(_selected, point));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_dragPointer != e.Pointer) return;
        _pointerPosition = e.GetPosition(this);
        DragTo(_pointerPosition.Value);
        if (_deletePending) DeleteSelected();
        else EndDrag();
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragPointer = null;
        SetDeletePending(false);
        UpdateCursor();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Localizer.Current.PropertyChanged += LanguageChanged;
        UpdateReadout();
    }

    private void LanguageChanged(object? sender, PropertyChangedEventArgs e) => UpdateReadout();

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Localizer.Current.PropertyChanged -= LanguageChanged;
        EndDrag();
        _pointerPosition = null;
        UpdateCursor();
        base.OnDetachedFromVisualTree(e);
    }

    private void EndDrag()
    {
        var pointer = _dragPointer;
        _dragPointer = null;
        SetDeletePending(false);
        pointer?.Capture(null);
        UpdateCursor();
    }

    private void DeleteSelected()
    {
        EndDrag();
        var nodes = Curve.RemoveAt(_selected);
        _selected = -1;
        Commit(nodes);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (IsReadOnly) return;
        if (e.Key == Key.Escape && _dragPointer is not null)
        {
            EndDrag();
            _selected = -1;
            Commit(_beforeDrag);
            InvalidatePlot();
            UpdateReadout();
            UpdateCursor();
        }
        else if (e.Key is Key.Delete or Key.Back && _selected >= 0)
        {
            if (Curve.Length > 1) DeleteSelected();
        }
        else if (_selected >= 0 && e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            float step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 0.05f : 0.005f;
            var offset = e.Key switch
            {
                Key.Left => new Vector2(-step, 0), Key.Right => new Vector2(step, 0),
                Key.Up => new Vector2(0, step), _ => new Vector2(0, -step)
            };
            MoveSelected(Curve[_selected] + offset);
        }
        else return;
        e.Handled = true;
    }

    private void Commit(ImmutableArray<Vector2> nodes)
    {
        _editing = true;
        SetCurrentValue(CurveProperty, nodes);
        _editing = false;
    }
}
