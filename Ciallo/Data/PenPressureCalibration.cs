using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Geometry;
using R3;

namespace Ciallo.Data;

/// <summary>Calibration selection and commands; the resulting curve belongs to preferences.</summary>
public sealed class PenPressureCalibration(Preference preference) : IDisposable
{
    public BindableReactiveProperty<PenPressureEntry?> Measurement { get; } = new(null);
    public BindableReactiveProperty<float> FullPressureReading { get; } = new(1);
    public BindableReactiveProperty<ImmutableArray<Vector2>> Curve => preference.PenPressureRemapCurve;

    public void Dispose() => Disposable.Dispose(Measurement, FullPressureReading);

    public bool Straighten()
    {
        if (Measurement.Value is not { } entry ||
            PressureRemapSolver.Straighten(entry.Records, FullPressureReading.Value) is not { } curve)
            return false;
        Curve.Value = curve;
        return true;
    }
}
