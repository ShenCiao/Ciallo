using System.Collections.Immutable;
using System.Numerics;
using Avalonia;
using ScottPlot;
using ScottPlot.Plottables;

namespace Ciallo.Widget;

/// <summary>Replace a series or its points to update the chart; the chart never mutates source data.</summary>
public sealed record PolylineSeries(ImmutableArray<Vector2> Points, Color Color, string Label = "", float MarkerSize = 0);

public sealed class PolylineChart : ChartControl
{
    private readonly List<SeriesPlot> _plots = [];
    public static readonly StyledProperty<ImmutableArray<PolylineSeries>> SeriesProperty =
        AvaloniaProperty.Register<PolylineChart, ImmutableArray<PolylineSeries>>(nameof(Series), []);
    public static readonly StyledProperty<AxisLimits?> LimitsProperty =
        AvaloniaProperty.Register<PolylineChart, AxisLimits?>(nameof(Limits));

    public ImmutableArray<PolylineSeries> Series { get => GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }
    /// <summary>Null automatically fits all series.</summary>
    public AxisLimits? Limits { get => GetValue(LimitsProperty); set => SetValue(LimitsProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SeriesProperty || change.Property == LimitsProperty) InvalidatePlot();
    }

    protected override void UpdatePlot()
    {
        lock (Plot.Sync)
        {
            while (_plots.Count > Series.Length)
            {
                Plot.Remove(_plots[^1].Scatter);
                _plots.RemoveAt(_plots.Count - 1);
            }
            while (_plots.Count < Series.Length) _plots.Add(new SeriesPlot(Plot));
            for (int i = 0; i < Series.Length; i++) _plots[i].Update(Series[i]);
            Plot.Legend.IsVisible = Series.Any(series => series.Label.Length > 0);
            if (Limits is { } limits) Plot.Axes.SetLimits(limits);
            else if (Series.Any(s => !s.Points.IsEmpty)) Plot.Axes.AutoScale();
            else Plot.Axes.SetLimits(0, 1, 0, 1);
        }
    }

    private sealed class SeriesPlot
    {
        private readonly List<Coordinates> _points = [];
        private ImmutableArray<Vector2> _source;
        public Scatter Scatter { get; }

        public SeriesPlot(Plot plot)
        {
            Scatter = plot.Add.Scatter(_points);
            Scatter.LineWidth = 2;
        }

        public void Update(PolylineSeries series)
        {
            if (_source != series.Points)
            {
                _points.Clear();
                foreach (var point in series.Points) _points.Add(new Coordinates(point.X, point.Y));
                _source = series.Points;
            }
            Scatter.IsVisible = _points.Count > 0;
            Scatter.Color = series.Color;
            Scatter.LegendText = series.Label;
            Scatter.MarkerSize = series.MarkerSize;
        }
    }
}
