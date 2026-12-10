using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.Serialization;
using ObservableCollections;
using R3;

namespace Ciallo.Data;

[DataContract, ToSerialize]
public sealed partial class StrokeBrushSetting
{
    [DataMember] public BindableReactiveProperty<string> Name { get; } = new("");
    [DataMember] public readonly ObservableList<BrushLabel> Labels = [];
    [DataMember] public BindableReactiveProperty<Vector4> Color { get; } = new(new(0, 0, 0, 1));
    [DataMember] public BindableReactiveProperty<BrushFlags> ActiveBrushFlags { get; } = new(BrushFlags.UseShapeRgb);
    [DataMember] public BindableReactiveProperty<BlendMode> BlendMode { get; } = new();
    [DataMember(Name = "BaseRadius")] public BindableReactiveProperty<float?> IndependentRadius { get; } = new();
    [DataMember] public BindableReactiveProperty<ImmutableArray<Vector2>> Pressure2RadiusCurve { get; } = new([new(0, .2f), new(1, 1)]);
    [DataMember] public BindableReactiveProperty<BrushRenderingType> RenderingType { get; } = new(BrushRenderingType.Stamp);
    [DataMember] public BindableReactiveProperty<ImmutableArray<Vector2>> Pressure2FlowCurve { get; } = new([new(0, 1), new(1, 1)]);
    [DataMember] public BindableReactiveProperty<float> DashLength { get; } = new(2);
    [DataMember] public BindableReactiveProperty<float> GapLength { get; } = new(2);
    [DataMember] public BindableReactiveProperty<float> DashForwardSpeed { get; } = new(0);
    [DataMember] public BindableReactiveProperty<StampFlags> ActiveStampFlags { get; } = new();
    [DataMember] public BindableReactiveProperty<float> StampInterval { get; } = new(.4f);
    [DataMember] public BindableReactiveProperty<ImageTexture?> StampTexture { get; } = new();
    [DataMember] public BindableReactiveProperty<ImmutableArray<Vector2>> DiskOpacityCurve { get; } = new([new(0, 1), new(.25f, .9f), new(.75f, .1f), new(1, 0)]);
    [DataMember] public BindableReactiveProperty<float> StampRotation { get; } = new();
    [DataMember] public BindableReactiveProperty<ImageTexture?> MaskTexture { get; } = new();
    [DataMember] public BindableReactiveProperty<float> RotationNoiseAmplitude { get; } = new();
    [DataMember] public BindableReactiveProperty<ImmutableArray<Vector2>> FalloffCurve { get; } = new([new(0, 1), new(1, 0)]);
    [DataMember] public BindableReactiveProperty<float> AlphaDensity { get; } = new(1);

    public Vector4 ResolveColor(Vector4 shape)
    {
        var flags = ActiveBrushFlags.Value;
        var color = flags.HasFlag(BrushFlags.UseShapeRgb) ? shape : Color.Value;
        color.W = flags.HasFlag(BrushFlags.UseShapeAlpha) ? shape.W : Color.Value.W;
        return color;
    }

    public StrokeBrushSetting CopySettings()
    {
        var brush = new StrokeBrushSetting
        {
            Name = { Value = Name.Value },
            Color = { Value = Color.Value },
            ActiveBrushFlags = { Value = ActiveBrushFlags.Value },
            BlendMode = { Value = BlendMode.Value },
            IndependentRadius = { Value = IndependentRadius.Value },
            Pressure2RadiusCurve = { Value = Pressure2RadiusCurve.Value },
            RenderingType = { Value = RenderingType.Value },
            Pressure2FlowCurve = { Value = Pressure2FlowCurve.Value },
            DashLength = { Value = DashLength.Value },
            GapLength = { Value = GapLength.Value },
            DashForwardSpeed = { Value = DashForwardSpeed.Value },
            ActiveStampFlags = { Value = ActiveStampFlags.Value },
            StampInterval = { Value = StampInterval.Value },
            StampTexture = { Value = StampTexture.Value },
            DiskOpacityCurve = { Value = DiskOpacityCurve.Value },
            StampRotation = { Value = StampRotation.Value },
            MaskTexture = { Value = MaskTexture.Value },
            RotationNoiseAmplitude = { Value = RotationNoiseAmplitude.Value },
            FalloffCurve = { Value = FalloffCurve.Value },
            AlphaDensity = { Value = AlphaDensity.Value },
        };
        brush.Labels.AddRange(Labels);
        return brush;
    }
}

public enum BlendMode { Normal, Erase }
[Flags]
public enum BrushFlags
{
    Pressure2Flow = 1 << 0, Dash = 1 << 1, Pressure2Radius = 1 << 2,
    UseShapeRgb = 1 << 3, UseShapeAlpha = 1 << 4,
}
[Flags]
public enum StampFlags
{
    StampTexture = 1 << 0, MaskTexture = 1 << 1, RotationNoise = 1 << 2, MaskDisk = 1 << 3,
}
public enum BrushRenderingType { Vanilla, Stamp, Airbrush }
public enum BrushLabel { BuiltIn }

