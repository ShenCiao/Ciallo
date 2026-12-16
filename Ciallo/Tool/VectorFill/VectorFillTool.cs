using System.Collections.Immutable;
using System.Runtime.Serialization;
using Avalonia.Input;
using Avalonia.Media;
using Ciallo.Data;
using Frent;
using R3;

namespace Ciallo.Tool;

[DataContract, RegisterState]
internal sealed partial class VectorFillTool : InteractionScope, ILayerDependent
{
    [DataMember] public BindableReactiveProperty<float> MarkerRadius { get; } = new(15);
    [DataMember] public BindableReactiveProperty<Color?> LayerBoundedAreaColor { get; } = new(Color.FromRgb(158, 158, 158));
    [DataMember] public BindableReactiveProperty<bool> ShowReferenceLayerWireframe { get; } = new(false);

    internal override bool IsValid => float.IsFinite(MarkerRadius.Value) && MarkerRadius.Value is > 0;

    public override void ConfigureStateMachine(InteractionMachine sm) =>
        sm.Configure(this).InternalTransition(Trigger.Press(MouseButton.Right), _ => RequestPopup(new FillBrushPopup(ShowMarker: true)));

    public static bool CanHandleLayers(ImmutableArray<Entity> layers) =>
        layers[0].Has<VectorFillLayerSetting>();
}
