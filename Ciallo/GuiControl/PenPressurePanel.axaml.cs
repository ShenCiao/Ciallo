using System.Collections.Immutable;
using System.ComponentModel;
using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.Localization;
using Ciallo.Widget;
using R3;

namespace Ciallo.GuiControl;

public partial class PenPressurePanel : UserControl, IDisposable
{
    private readonly PenPressureCalibration _calibration = new(AppPreference);
    private readonly CompositeDisposable _bindings = new();

    public PenPressurePanel()
    {
        InitializeComponent();
        CurveEditor.BindCurve(_calibration.Curve, _bindings);
        FullPressureSlider.BindNumber(_calibration.FullPressureReading, _bindings);
        StraightenButton.EnabledIf(_calibration.Measurement, entry => entry is not null, _bindings);
        ResponseChart.BindSeries(_calibration.Measurement.Select(SampleMeasurement)
            .CombineLatest(_calibration.Curve, BuildSeries), _bindings);
        // ComboBox also builds the selection template with null while its selection is cleared.
        PenPicker.ItemTemplate = TabletPicker.ItemTemplate = new FuncDataTemplate<string>((id, _) =>
            id is null ? null : new TextBlock { Text = PenPressureEntry.ShortName(id) });
        MeasurementPicker.ItemTemplate = new FuncDataTemplate<PenPressureEntry>((entry, _) =>
            entry is null ? null : new TextBlock { Text = entry.Date });
        BrandPicker.ItemsSource = PenPressureResponseLibrary.Brands();
        BrandPicker.SelectedIndex = 0;
    }

    public void Dispose()
    {
        _bindings.Dispose();
        _calibration.Dispose();
    }

    private static (ImmutableArray<Vector2> Raw, ImmutableArray<Vector2> Sampled) SampleMeasurement(PenPressureEntry? entry)
    {
        if (entry is null) return ([], []);
        var sampled = ImmutableArray.CreateBuilder<Vector2>((entry.Records.Length - 1) * 8 + 1);
        // Subdivide the measured polyline before mapping: a bend can fall between recorded samples.
        for (int i = 0; i < entry.Records.Length - 1; i++)
            for (int step = 0; step < 8; step++)
            {
                sampled.Add(Vector2.Lerp(entry.Records[i], entry.Records[i + 1], step / 8f));
            }
        sampled.Add(entry.Records[^1]);
        return (entry.Records, sampled.MoveToImmutable());
    }

    private static ImmutableArray<PolylineSeries> BuildSeries(
        (ImmutableArray<Vector2> Raw, ImmutableArray<Vector2> Sampled) measurement, ImmutableArray<Vector2> nodes)
    {
        if (measurement.Raw.IsEmpty) return [];
        var curve = new NaturalCubicSpline(nodes);
        var corrected = ImmutableArray.CreateBuilder<Vector2>(measurement.Sampled.Length);
        foreach (var p in measurement.Sampled) corrected.Add(new(p.X, curve.Sample(p.Y)));
        return [new(measurement.Raw, ScottPlot.Color.FromHex("#E49B35"), MarkerSize: 3),
            new(corrected.MoveToImmutable(), ScottPlot.Color.FromHex("#549EFF"))];
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Localizer.Current.PropertyChanged += LanguageChanged;
        UpdateMeasurementSummary();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Localizer.Current.PropertyChanged -= LanguageChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void LanguageChanged(object? sender, PropertyChangedEventArgs e) => UpdateMeasurementSummary();

    private void BrandChanged(object? sender, SelectionChangedEventArgs e)
    {
        PenPicker.ItemsSource = BrandPicker.SelectedItem is string brand ? PenPressureResponseLibrary.PensOf(brand) : [];
        PenPicker.SelectedIndex = 0;
    }

    private void PenChanged(object? sender, SelectionChangedEventArgs e)
    {
        TabletPicker.ItemsSource = BrandPicker.SelectedItem is string brand && PenPicker.SelectedItem is string pen
            ? PenPressureResponseLibrary.TabletsOf(brand, pen) : [];
        TabletPicker.SelectedIndex = 0;
    }

    private void TabletChanged(object? sender, SelectionChangedEventArgs e)
    {
        MeasurementPicker.ItemsSource = BrandPicker.SelectedItem is string brand && PenPicker.SelectedItem is string pen &&
            TabletPicker.SelectedItem is string tablet
            ? PenPressureResponseLibrary.Match(brand, pen, tablet).OrderByDescending(entry => entry.Date).ToArray() : [];
        MeasurementPicker.SelectedIndex = 0;
    }

    private void MeasurementChanged(object? sender, SelectionChangedEventArgs e)
    {
        _calibration.Measurement.Value = (PenPressureEntry?)MeasurementPicker.SelectedItem;
        CalibrationError.IsVisible = false;
        if (_calibration.Measurement.Value is { } entry)
            ResponseChart.Limits = new ScottPlot.AxisLimits(0, entry.Records[^1].X * 1.03, 0, 1.05);
        UpdateMeasurementSummary();
    }

    private void UpdateMeasurementSummary()
    {
        MeasurementSummary.Text = _calibration.Measurement.Value is { } entry
            ? string.Format(CultureInfo.CurrentCulture, Localizer.Current["SelectedMeasurement"], entry.Date, entry.Records.Length)
            : Localizer.Current["NoMeasurements"];
    }

    private void Straighten(object? sender, RoutedEventArgs e) => CalibrationError.IsVisible = !_calibration.Straighten();
    private void SetLinear(object? sender, RoutedEventArgs e) => SetCurve(MappingCurveFactory.Linear());
    private void SetSoft(object? sender, RoutedEventArgs e) => SetCurve(MappingCurveFactory.Soft());
    private void SetFirm(object? sender, RoutedEventArgs e) => SetCurve(MappingCurveFactory.Firm());
    private void SetSCurve(object? sender, RoutedEventArgs e) => SetCurve(MappingCurveFactory.EaseInOut());

    private void SetCurve(ImmutableArray<Vector2> curve)
    {
        _calibration.Curve.Value = curve;
        CalibrationError.IsVisible = false;
    }
}
