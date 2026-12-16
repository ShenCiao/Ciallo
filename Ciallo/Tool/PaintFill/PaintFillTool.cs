using System.Collections.Immutable;
using System.Runtime.Serialization;
using Ciallo.Data;
using Avalonia.Input;
using Frent;
using R3;

namespace Ciallo.Tool;

public enum FillMode
{
    Freehand,
    PolyCubicBezier,
}

public enum FillOperation
{
    New,
    Union,
    Difference,
    Intersection,
    Xor,
}

internal sealed record FillBrushPopup(bool ShowMarker = false) : ToolPopup;

[DataContract, RegisterState]
internal sealed partial class PaintFillTool : PathPaintTool, ILayerDependent
{
    [DataMember]
    public BindableReactiveProperty<FillMode> Mode { get; } = new(FillMode.Freehand);

    [DataMember]
    public BindableReactiveProperty<FillOperation> Operation { get; } = new(FillOperation.New);

    [Substate]
    internal FillHover Hover = null!;

    [Substate]
    internal PaintFillInteractor Freehand = null!;
    [Substate] internal PaintFillPolyCubicBezierInteractor PolyCubicBezier = null!;

    internal override PaintOutput BeginPaint(ToolCursor cursor, CompositeDisposable lifetime) =>
        new PolygonPaint(Document, PrimaryLayer, Operation.Value, Scene, lifetime);
    public override Avalonia.Input.StandardCursorType PointerShape => Avalonia.Input.StandardCursorType.Cross;
    internal override bool IsValid => Enum.IsDefined(Mode.Value) && Enum.IsDefined(Operation.Value);

    public static bool CanHandleLayers(ImmutableArray<Entity> layers) =>
        layers[0].Has<ShapeLayerSetting>();

    public override void ConfigureStateMachine(InteractionMachine sm)
    {
        sm.Configure(this).InitialTransition(Hover);
        sm.Configure(Hover)
            .InternalTransition(Trigger.Press(MouseButton.Right), _ => RequestPopup(new FillBrushPopup()))
            .PermitDynamic(Trigger.Press(MouseButton.Left), () => Mode.Value == FillMode.Freehand ? Freehand : PolyCubicBezier);
        sm.Configure(Freehand).PermitEnd(Trigger.Release(MouseButton.Left), Hover).PermitStandardExits(Hover);
        sm.Configure(PolyCubicBezier)
            .PermitEnd(Trigger.Release(MouseButton.Left), Hover, () => PolyCubicBezier.Closing)
            .PermitStandardExits(Hover);
    }
}
