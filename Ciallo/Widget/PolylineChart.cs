using System.Collections.Immutable;
using System.Numerics;
using Avalonia;
using ScottPlot;
using ScottPlot.Plottables;
using ThemeColor = Avalonia.Media.Color;

namespace Ciallo.Widget;

public enum PolylineStyle { Curve, Samples }
public sealed record PolylineSeries(ImmutableArray<Vector2> Points, PolylineStyle Style = PolylineStyle.Curve);

public sealed class PolylineChart : ChartControl
{
    private readonly List<SeriesPlot> _plots = [];
    public static readonly StyledProperty<ImmutableArray<PolylineSeries>> SeriesProperty =
        AvaloniaProperty.Register<PolylineChart, ImmutableArray<PolylineSeries>>(nameof(Series), []);
    public static readonly StyledProperty<AxisLimits> LimitsProperty =
        AvaloniaProperty.Register<PolylineChart, AxisLimits>(nameof(Limits), new(0, 1, 0, 1));
    public static readonly StyledProperty<ThemeColor> ReferenceColorProperty =
        AvaloniaProperty.Register<PolylineChart, ThemeColor>(nameof(ReferenceColor));

    public ImmutableArray<PolylineSeries> Series { get => GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }
    public AxisLimits Limits { get => GetValue(LimitsProperty); set => SetValue(LimitsProperty, value); }
    public ThemeColor ReferenceColor { get => GetValue(ReferenceColorProperty); set => SetValue(ReferenceColorProperty, value); }
    protected override AxisLimits DataLimits => Limits;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SeriesProperty || change.Property == LimitsProperty || change.Property == ReferenceColorProperty)
            InvalidatePlot();
    }

    protected override void UpdatePlot()
    {
        while (_plots.Count > Series.Length)
        {
            Plot.Remove(_plots[^1].Scatter);
            _plots.RemoveAt(_plots.Count - 1);
        }
        while (_plots.Count < Series.Length) _plots.Add(new SeriesPlot(Plot));
        for (int i = 0; i < Series.Length; i++)
        {
            var series = Series[i];
            var plot = _plots[i];
            plot.SetPoints(series.Points);
            bool samples = series.Style == PolylineStyle.Samples;
            plot.Scatter.Color = ToPlot(samples ? ReferenceColor : CurveColor);
            plot.Scatter.MarkerSize = samples ? 5 : 0;
            plot.Scatter.LineWidth = samples ? 0 : (float)CurveWidth;
        }
    }

    private sealed class SeriesPlot
    {
        private readonly List<Coordinates> _points = [];
        private ImmutableArray<Vector2> _source;
        public Scatter Scatter { get; }

        public SeriesPlot(Plot plot) => Scatter = plot.Add.Scatter(_points);

        public void SetPoints(ImmutableArray<Vector2> points)
        {
            if (_source == points) return;
            _points.Clear();
            foreach (var point in points) _points.Add(new Coordinates(point.X, point.Y));
            _source = points;
            Scatter.IsVisible = _points.Count > 0;
        }
    }
}
