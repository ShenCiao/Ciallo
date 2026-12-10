using System.Collections.Immutable;
using System.Runtime.Serialization;
using Ciallo.Data;
using Frent;
using R3;

namespace Ciallo.Tool;

[DataContract, RegisterState]
internal sealed partial class GapBridgeTool : InteractionScope, ILayerDependent
{
    [DataMember] public BindableReactiveProperty<float> DetectMaxGapLength { get; } = new(24);
    [DataMember] public BindableReactiveProperty<float> HitRadius { get; } = new(6);

    internal override bool IsValid =>
        float.IsFinite(DetectMaxGapLength.Value) && DetectMaxGapLength.Value is >= 1 &&
        float.IsFinite(HitRadius.Value) && HitRadius.Value is > 0;

    public static bool CanHandleLayers(ImmutableArray<Entity> layers) =>
        layers[0].Has<ShapeLayerSetting>() || layers[0].Has<VectorFillLayerSetting>();

    [Substate] internal GapBridgeHover Hover = null!;
    public override void ConfigureStateMachine(InteractionMachine sm) => sm.Configure(this).InitialTransition(Hover);
}
