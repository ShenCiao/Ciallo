using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Geometry;
using R3;

namespace Ciallo.Data;

/// <summary>Calibration selection and commands; the resulting curve belongs to preferences.</summary>
public sealed class PenPressureCalibration(Preference preference) : IDisposable
{
    public BindableReactiveProperty<PenPressureEntry?> Measurement { get; } = new(null);
    public BindableReactiveProperty<ImmutableArray<Vector2>> Curve => preference.PenPressureRemapCurve;

    public void Dispose() => Measurement.Dispose();

    public bool Straighten()
    {
        if (Measurement.Value is not { } entry ||
            PressureRemapSolver.Straighten(entry.Records, Curve.Value[^1].X) is not { } curve)
            return false;
        Curve.Value = curve;
        return true;
    }
}
