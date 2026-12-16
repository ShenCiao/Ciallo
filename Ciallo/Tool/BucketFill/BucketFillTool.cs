using System.Collections.Immutable;
using System.Runtime.Serialization;
using Ciallo.Data;
using Frent;
using R3;

namespace Ciallo.Tool;

[DataContract, RegisterState]
internal sealed partial class BucketFillTool : InteractionScope, ILayerDependent
{
    [DataMember]
    public BindableReactiveProperty<bool> PlaceAtBottom { get; } = new(true);

    [DataMember]
    public BindableReactiveProperty<bool> IgnoreHoles { get; } = new(false);

    [DataMember]
    public BindableReactiveProperty<bool> GapAware { get; } = new(true);

    [DataMember]
    public BindableReactiveProperty<float> GapFactor { get; } = new(.5f);

    [Substate]
    internal BucketHover Hover = null!;

    [Substate]
    internal BucketPaint Paint = null!;
    private Avalonia.Input.StandardCursorType _pointer = Avalonia.Input.StandardCursorType.Cross;
    public override Avalonia.Input.StandardCursorType PointerShape => _pointer;

    internal void SetRegion(Ciallo.Geometry.BucketFillRegion? region)
    {
        var next = region is { IsEmpty: true }
            ? Avalonia.Input.StandardCursorType.No
            : Avalonia.Input.StandardCursorType.Cross;
        if (next != _pointer)
        {
            _pointer = next;
            RefreshPointerShape();
        }
    }

    internal BucketBoundaries Boundaries = null!;

    protected override void OnActivated() => Boundaries = new(PrimaryLayer);

    protected override void OnDeactivated() => Boundaries.Dispose();

    public override void ConfigureStateMachine(InteractionMachine sm)
    {
        sm.Configure(this).InitialTransition(Hover);
        sm.Configure(Hover)
            .InternalTransition(Trigger.Press(Avalonia.Input.MouseButton.Right), _ => RequestPopup(new FillBrushPopup()))
            .PermitReentry(Trigger.ToolParametersChanged)
            .PermitReentry(() => Boundaries.Changed)
            .Permit(Trigger.Press(Avalonia.Input.MouseButton.Left), Paint);
        sm.Configure(Paint)
            .InternalTransition(Trigger.ToolParametersChanged, _ => Paint.RefreshPreview())
            .PermitEnd(Trigger.Release(Avalonia.Input.MouseButton.Left), Hover)
            .PermitStandardExits(Hover);
    }

    internal override bool IsValid =>
        float.IsFinite(GapFactor.Value) && GapFactor.Value is >= 0 and <= 1;

    public static bool CanHandleLayers(ImmutableArray<Entity> layers) =>
        layers[0].Has<ShapeLayerSetting>();
}
