using System.Collections.Immutable;
using System.Numerics;
using Avalonia.Data;
using Ciallo.Widget;
using R3;

namespace Ciallo;

public static class ChartBindings
{
    public static MappingCurveEditor BindCurve(this MappingCurveEditor control,
        BindableReactiveProperty<ImmutableArray<Vector2>> property, CompositeDisposable? bindings = null) =>
        BindingHelpers.BindValue(control, MappingCurveEditor.CurveProperty, property, BindingMode.TwoWay, bindings);

    public static MappingCurveEditor BindCurve(this MappingCurveEditor control,
        BindableReactiveProperty<ImmutableArray<Vector2>> property, out IDisposable binding) =>
        BindingHelpers.BindValue(control, MappingCurveEditor.CurveProperty, property, BindingMode.TwoWay, out binding);

    public static PolylineChart BindSeries(this PolylineChart control,
        BindableReactiveProperty<ImmutableArray<PolylineSeries>> property, CompositeDisposable? bindings = null) =>
        BindingHelpers.BindValue(control, PolylineChart.SeriesProperty, property, BindingMode.OneWay, bindings);

    public static PolylineChart BindSeries(this PolylineChart control,
        BindableReactiveProperty<ImmutableArray<PolylineSeries>> property, out IDisposable binding) =>
        BindingHelpers.BindValue(control, PolylineChart.SeriesProperty, property, BindingMode.OneWay, out binding);

    public static PolylineChart BindSeries(this PolylineChart control,
        Observable<ImmutableArray<PolylineSeries>> source, CompositeDisposable? bindings = null) =>
        BindingHelpers.BindObservable(control, PolylineChart.SeriesProperty, source, bindings);

    public static PolylineChart BindSeries(this PolylineChart control,
        Observable<ImmutableArray<PolylineSeries>> source, out IDisposable binding) =>
        BindingHelpers.BindObservable(control, PolylineChart.SeriesProperty, source, out binding);
}
