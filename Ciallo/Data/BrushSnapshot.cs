using System.Collections.Immutable;
using System.Numerics;

namespace Ciallo.Data;

// Copies share immutable curves and textures. Only the file boundary encodes textures as PNGs.
internal sealed record BrushSnapshot(
    string Name,
    BrushLabel[] Labels,
    Vector4 Color,
    BrushFlags ActiveBrushFlags,
    BlendMode BlendMode,
    float? BaseRadius,
    ImmutableArray<Vector2> Pressure2RadiusCurve,
    BrushRenderingType RenderingType,
    ImmutableArray<Vector2> Pressure2FlowCurve,
    float DashLength,
    float GapLength,
    float DashForwardSpeed,
    StampFlags ActiveStampFlags,
    float StampInterval,
    ImageTexture? StampTexture,
    ImmutableArray<Vector2> DiskOpacityCurve,
    float StampRotation,
    ImageTexture? MaskTexture,
    float RotationNoiseAmplitude,
    ImmutableArray<Vector2> FalloffCurve,
    float AlphaDensity)
{
    internal static BrushSnapshot Capture(StrokeBrushSetting brush) => new(
        brush.Name.Value,
        brush.Labels.ToArray(),
        brush.Color.Value,
        brush.ActiveBrushFlags.Value,
        brush.BlendMode.Value,
        brush.IndependentRadius.Value,
        brush.Pressure2RadiusCurve.Value,
        brush.RenderingType.Value,
        brush.Pressure2FlowCurve.Value,
        brush.DashLength.Value,
        brush.GapLength.Value,
        brush.DashForwardSpeed.Value,
        brush.ActiveStampFlags.Value,
        brush.StampInterval.Value,
        brush.StampTexture.Value,
        brush.DiskOpacityCurve.Value,
        brush.StampRotation.Value,
        brush.MaskTexture.Value,
        brush.RotationNoiseAmplitude.Value,
        brush.FalloffCurve.Value,
        brush.AlphaDensity.Value);

    internal StrokeBrushSetting Restore()
    {
        var brush = new StrokeBrushSetting
        {
            Name = { Value = Name },
            Color = { Value = Color },
            ActiveBrushFlags = { Value = ActiveBrushFlags },
            BlendMode = { Value = BlendMode },
            IndependentRadius = { Value = BaseRadius },
            Pressure2RadiusCurve = { Value = Pressure2RadiusCurve },
            RenderingType = { Value = RenderingType },
            Pressure2FlowCurve = { Value = Pressure2FlowCurve },
            DashLength = { Value = DashLength },
            GapLength = { Value = GapLength },
            DashForwardSpeed = { Value = DashForwardSpeed },
            ActiveStampFlags = { Value = ActiveStampFlags },
            StampInterval = { Value = StampInterval },
            StampTexture = { Value = StampTexture },
            DiskOpacityCurve = { Value = DiskOpacityCurve },
            StampRotation = { Value = StampRotation },
            MaskTexture = { Value = MaskTexture },
            RotationNoiseAmplitude = { Value = RotationNoiseAmplitude },
            FalloffCurve = { Value = FalloffCurve },
            AlphaDensity = { Value = AlphaDensity },
        };
        brush.Labels.AddRange(Labels);
        return brush;
    }
}
