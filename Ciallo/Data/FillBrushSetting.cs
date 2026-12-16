using System.Numerics;
using System.Runtime.Serialization;
using R3;

namespace Ciallo.Data;

[DataContract, ToSerialize, GenerateSettings(CopyOnly = true)]
public sealed partial class FillBrushSetting
{
    [DataMember] public BindableReactiveProperty<string> Name { get; } = new("");
    [DataMember] public BindableReactiveProperty<ImageTexture?> MarkerTexture { get; } = new();
    [DataMember] public BindableReactiveProperty<Vector4> MarkerColor { get; } = new(new(0, 0, 0, 1));
    [DataMember] public BindableReactiveProperty<Vector4> FillColor { get; } = new(new(0, 0, 0, 1));
    [DataMember] public BindableReactiveProperty<FillBrushFlags> ActiveBrushFlags { get; } = new(FillBrushFlags.UseShapeRgb);

    public Vector4 ResolveColor(Vector4 shapeColor)
    {
        var flags = ActiveBrushFlags.Value;
        var color = flags.HasFlag(FillBrushFlags.UseShapeRgb) ? shapeColor : FillColor.Value;
        color.W = flags.HasFlag(FillBrushFlags.UseShapeAlpha) ? shapeColor.W : FillColor.Value.W;
        return color;
    }

    internal Observable<Vector4> ObserveResolvedColor(Observable<Vector4> shapeColor) =>
        FillColor.CombineLatest(ActiveBrushFlags, shapeColor, (_, _, color) => ResolveColor(color));

    public FillBrushSetting CopySettings() => CopySettingsTo(new());
}

[Flags]
public enum FillBrushFlags { UseShapeRgb = 1 << 0, UseShapeAlpha = 1 << 1 }

