using System.Collections.Immutable;
using System.Runtime.Serialization;
using Avalonia.Input;
using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.Input;
using Frent;
using R3;

namespace Ciallo.Tool;

public enum StrokeMode
{
    Freehand,
    Bezier,
    PolyCubicBezier,
}

internal sealed record StrokeBrushPopup : ToolPopup;

[DataContract, RegisterState]
internal sealed partial class PaintStrokeTool : PathPaintTool, ILayerDependent
{
    [DataMember]
    public BindableReactiveProperty<StrokeMode> Mode { get; } = new(StrokeMode.Freehand);

    [DataMember]
    public BindableReactiveProperty<float> CurvePressure { get; } = new(1);

    [DataMember]
    public BindableReactiveProperty<bool> PressureTaperStartEnabled { get; } = new(false);

    [DataMember]
    public BindableReactiveProperty<float> PressureTaperStartLength { get; } = new(24);

    [DataMember]
    public BindableReactiveProperty<bool> PressureTaperEndEnabled { get; } = new(false);

    [DataMember]
    public BindableReactiveProperty<float> PressureTaperEndLength { get; } = new(24);

    [DataMember]
    public BindableReactiveProperty<bool> SnapEnabled { get; } = new(false);

    [DataMember]
    public BindableReactiveProperty<float> SnapDistance { get; } = new(24);

    [Substate]
    internal StrokeHover Hover = null!;

    [Substate]
    internal PaintStrokeInteractor Freehand = null!;
    [Substate] internal PaintStrokeBezierInteractor Bezier = null!;
    [Substate] internal PaintStrokePolyCubicBezierInteractor PolyCubicBezier = null!;

    internal override PaintOutput BeginPaint(ToolCursor cursor, CompositeDisposable lifetime) =>
        new StrokePaint(this, Document, Scene, cursor, lifetime);
    internal ReadOnlyReactiveProperty<StrokeArrangement?> Topology => LayerStrokeTopology.For(PrimaryLayer);
    internal override bool IsValid =>
        Enum.IsDefined(Mode.Value)
        && float.IsFinite(CurvePressure.Value)
        && CurvePressure.Value is >= 0 and <= 1
        && float.IsFinite(PressureTaperStartLength.Value)
        && PressureTaperStartLength.Value is >= 0
        && float.IsFinite(PressureTaperEndLength.Value)
        && PressureTaperEndLength.Value is >= 0
        && float.IsFinite(SnapDistance.Value)
        && SnapDistance.Value is >= 1;

    public static bool CanHandleLayers(ImmutableArray<Entity> layers) =>
        layers[0].Has<ShapeLayerSetting>() || layers[0].Has<VectorFillLayerSetting>();

    public override StandardCursorType PointerShape =>
        InteractionManager.IsCapturing ? StandardCursorType.None : StandardCursorType.Cross;

    internal Entity Target =>
        PrimaryLayer.Has<VectorFillLayerSetting>()
            ? PrimaryLayer.Get<VectorFillLayerSetting>().ReferenceLayers.FirstOrDefault()
            : PrimaryLayer;
    private readonly PaintStrokeSnap _snap = new();

    // Deliberately approximate for drawing: the octagon tests its perimeter, so a short stroke
    // entirely inside can be missed. Moving the pointer can pick it up; this isn't a precision snap.
    internal PaintStrokeSnapTarget? Find(System.Numerics.Vector2 p) =>
        SnapEnabled.Value && Topology.CurrentValue is { } arrangement
            ? _snap.TryFindTarget(
                arrangement
                    .IntersectingSources(
                        PolylineShapeBuilder.BuildClosedOctagon(p, SnapDistance.Value).AsSpan()
                    )
                    .Select(LayerStrokeTopology.SourceEntity),
                p,
                SnapDistance.Value
            )
            : null;

    public override void ConfigureStateMachine(InteractionMachine sm)
    {
        sm.Configure(Hover)
            .InternalTransition(Trigger.Press(MouseButton.Right), _ => RequestPopup(new StrokeBrushPopup()))
            .PermitReentry(Trigger.ToolParametersChanged)
            .PermitReentry(() => SnapEnabled.Value ? Topology : null)
            .PermitDynamicIf(Trigger.Press(MouseButton.Left), () => Mode.Value switch
            {
                StrokeMode.Freehand => Freehand,
                StrokeMode.Bezier => Bezier,
                StrokeMode.PolyCubicBezier => PolyCubicBezier,
                _ => throw new ArgumentOutOfRangeException(),
            }, () => !Document.Get<SelectionManager>().WorkingStrokeBrush.Value.IsNull && !Target.IsNull);
        sm.Configure(Freehand).PermitEnd(Trigger.Release(MouseButton.Left), Hover);
        sm.Configure(Bezier).PermitEnd(PaintStrokeBezierInteractor.Finished, Hover);
        sm.Configure(PolyCubicBezier).PermitEnd(Trigger.Release(MouseButton.Left), Hover, () => PolyCubicBezier.Closing);
        foreach (var paint in new PaintGesture[] { Freehand, Bezier, PolyCubicBezier })
            sm.Configure(paint)
                .InternalTransition(Trigger.ToolParametersChanged, _ => paint.RefreshPreview())
                .PermitStandardExits(Hover);
        sm.Configure(this)
            .InitialTransition(Hover)
            .InternalTransition(Trigger.Press(AppHotkeys.Brush.Snapping), _ =>
                SnapEnabled.Value = !SnapEnabled.Value
            )
            .InternalTransition(Trigger.Press(AppHotkeys.Brush.StartTaper), _ =>
                PressureTaperStartEnabled.Value = !PressureTaperStartEnabled.Value
            )
            .InternalTransition(Trigger.Press(AppHotkeys.Brush.EndTaper), _ =>
                PressureTaperEndEnabled.Value = !PressureTaperEndEnabled.Value
            );
    }
}
