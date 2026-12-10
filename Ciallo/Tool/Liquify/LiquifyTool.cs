using System.Collections.Immutable;
using System.Runtime.Serialization;
using Avalonia.Input;
using System.Numerics;
using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.Rendering;
using Frent;
using R3;

namespace Ciallo.Tool;

[DataContract, RegisterState]
internal sealed partial class LiquifyTool : InteractionScope, ILayerDependent
{
    [DataMember] public BindableReactiveProperty<LiquifyMode> Mode { get; } = new(LiquifyMode.Push);
    [DataMember] public BindableReactiveProperty<float> Radius { get; } = new(64);
    // Knots on the smoothstep profile, more closely spaced at its flattened ends.
    private static readonly ImmutableArray<Vector2> DefaultFalloff = [.. new[] { 0f, .125f, .5f, .875f, 1f }
        .Select(t => new Vector2(t, 1 - t * t * (3 - 2 * t)))];
    [DataMember] public BindableReactiveProperty<ImmutableArray<Vector2>> FalloffCurve { get; } = new(DefaultFalloff);
    private NaturalCubicSpline _falloff = new(DefaultFalloff);
    internal NaturalCubicSpline Falloff => _falloff.Nodes == FalloffCurve.Value ? _falloff : _falloff = new(FalloffCurve.Value);
    [DataMember] public BindableReactiveProperty<float> Strength { get; } = new(.5f);
    [DataMember] public BindableReactiveProperty<float> RadialStrength { get; } = new(.5f);
    [DataMember] public BindableReactiveProperty<float> ThicknessStrength { get; } = new(.5f);
    [DataMember] public BindableReactiveProperty<float> PressureStrength { get; } = new(.5f);
    [DataMember] public BindableReactiveProperty<bool> ShowSelectionWireframe { get; } = new(true);
    [DataMember] public BindableReactiveProperty<bool> SyncPressureToThickness { get; } = new(true);

    [Substate] internal LiquifyHover Hover = null!;
    [Substate] internal LiquifyDrag Drag = null!;
    internal SelectionManager Selection => Document.Get<SelectionManager>();
    public override StandardCursorType PointerShape => StandardCursorType.Cross;

    public override void ConfigureStateMachine(InteractionMachine sm)
    {
        sm.Configure(this).InitialTransition(Hover);
        sm.Configure(Hover)
            .PermitReentry(Trigger.VersionChanged)
            .PermitReentry(() => Radius)
            .PermitReentry(() => Mode)
            .PermitReentry(() => ShowSelectionWireframe)
            .PermitReentry(() => Selection.SelectedShapes)
            .PermitReentry(() => Selection.CurrentFrame)
            .Permit(Trigger.Press(MouseButton.Left), Drag);
        sm.Configure(Drag)
            .PermitEnd(Trigger.Release(MouseButton.Left), Hover)
            .PermitStandardExits(Hover);
    }

    internal float StrengthFor(LiquifyMode mode) => mode switch
    {
        LiquifyMode.Push => Strength.Value,
        LiquifyMode.Radial => RadialStrength.Value,
        LiquifyMode.Thickness => ThicknessStrength.Value,
        LiquifyMode.Pressure => PressureStrength.Value,
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    internal IEnumerable<Entity> Targets()
    {
        var selected = Selection.SelectedShapes.Value;
        var frame = Selection.CurrentFrame.Value;
        var candidates = selected.IsEmpty
            ? SelectedLayers.Where(l => l.IsExposedAt(frame)).SelectMany(l => l.Node().Children)
            : selected.Where(e => e.ParentLayer().IsExposedAt(frame));
        bool strokesOnly = Mode.Value is LiquifyMode.Thickness or LiquifyMode.Pressure;
        return candidates.Where(e => (!strokesOnly || e.Has<StrokeSetting>()) && e.Get<SampledPolyline>().Count != 0);
    }

    internal void ShowMarkerOverlay(Entity target, CompositeDisposable lifetime)
    {
        if (target.Has<VectorFillMarkerSetting>()) Scene.Add(target.Get<VectorFillMarkerView>()).AddTo(lifetime);
    }

    internal override bool IsValid =>
        Enum.IsDefined(Mode.Value) && NaturalCubicSpline.IsValidMapping(FalloffCurve.Value) &&
        float.IsFinite(Radius.Value) && Radius.Value is >= 1 &&
        float.IsFinite(Strength.Value) && Strength.Value is > 0 &&
        float.IsFinite(RadialStrength.Value) && RadialStrength.Value is >= -1 and <= 1 &&
        float.IsFinite(ThicknessStrength.Value) && ThicknessStrength.Value is >= -1 and <= 1 &&
        float.IsFinite(PressureStrength.Value) && PressureStrength.Value is >= -1 and <= 1;

    public static bool CanHandleLayers(ImmutableArray<Entity> layers) =>
        layers.All(l => l.Has<ShapeLayerSetting>() || l.Has<VectorFillLayerSetting>());
}
