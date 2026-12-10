using Avalonia.Input;
using System.Collections.Immutable;
using Ciallo.Data;
using Frent;

namespace Ciallo.Tool;

[RegisterState]
internal sealed class ImageLayerSelectTool : InteractionScope, ILayerDependent
{
    [Substate]
    internal ImageSelectHover Hover = null!;

    [Substate]
    internal ImageSelectDrag Drag = null!;

    public static bool CanHandleLayers(ImmutableArray<Entity> layers) =>
        layers.Length == 1 && layers[0].Has<ImageLayerSetting>();

    internal ImageLayerSetting Image => PrimaryLayer.Get<ImageLayerSetting>();
    public override StandardCursorType PointerShape => (InteractionManager.IsCapturing ? Drag.Grip : Hover.Grip).Pointer(Hover.Box.Transform);

    public override void ConfigureStateMachine(InteractionMachine sm)
    {
        sm.Configure(this).InitialTransition(Hover);
        sm.Configure(Hover)
            .PermitReentry(Trigger.VersionChanged)
            .PermitReentry(() => Image.ImageTransform)
            .PermitReentry(() => Image.Texture)
            .PermitIf(Trigger.Press(MouseButton.Left), Drag, () => Hover.CanBegin(LatestCursor));
        sm.Configure(Drag)
            .PermitEnd(Trigger.Release(MouseButton.Left), Hover)
            .PermitStandardExits(Hover);
    }
}
