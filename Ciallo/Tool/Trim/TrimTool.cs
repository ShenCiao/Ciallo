using Avalonia.Input;
using System.Collections.Immutable;
using Ciallo.Data;
using Ciallo.Geometry;
using Frent;
using R3;

namespace Ciallo.Tool;

[RegisterState]
internal sealed class TrimTool : InteractionScope, ILayerDependent
{
    [Substate] internal TrimHover Hover = null!;
    [Substate] internal TrimInteractor Trim = null!;
    internal ReadOnlyReactiveProperty<StrokeArrangement?> Topology => LayerStrokeTopology.For(PrimaryLayer);
    public BindableReactiveProperty<bool> HasBoundaries { get; } = new(false);
    public override StandardCursorType PointerShape => HasBoundaries.Value ? StandardCursorType.Cross : StandardCursorType.Arrow;
    public static bool CanHandleLayers(ImmutableArray<Entity> layers) => layers[0].Has<ShapeLayerSetting>() || layers[0].Has<VectorFillLayerSetting>();

    public override void ConfigureStateMachine(InteractionMachine sm)
    {
        sm.Configure(this).InitialTransition(Hover);
        sm.Configure(Hover)
            .PermitReentry(() => Topology)
            .PermitIf(Trigger.Press(MouseButton.Left), Trim, () => HasBoundaries.Value);
        sm.Configure(Trim).PermitEnd(Trigger.Release(MouseButton.Left), Hover)
            .PermitStandardExits(Hover);
    }
}
