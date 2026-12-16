using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Ciallo.Data;
using Ciallo.Geometry;
using Frent;
using R3;

namespace Ciallo.Rendering;

// Shared material edits publish once per scene. In particular they must not notify each
// PolygonFillView or each stroke's resolved color slot.
internal sealed class MaterialState : RenderResource
{
    private readonly CommonBrushSetting _settings;
    private bool _painting;
    internal MaterialUniform Parameters => new(_painting || _settings.IsVisible.Value ? 1u : 0u);

    internal MaterialState(CommonBrushSetting settings)
    {
        _settings = settings;
        Watch(settings.IsVisible, RenderChange.Parameters);
    }

    // A gesture can be cancelled. Reveal its material for the preview without dirtying the file.
    internal void PreviewPainting(CompositeDisposable lifetime)
    {
        if (_settings.IsVisible.Value) return;
        Set(ref _painting, true, RenderChange.Parameters);
        Disposable.Create(() => Set(ref _painting, false, RenderChange.Parameters)).AddTo(lifetime);
    }
}

internal abstract class BrushMaterial : RenderResource
{
    internal MaterialState? Shared { get; init; }
}

internal sealed class StrokeMaterial : BrushMaterial
{
    private readonly StrokeBrushSetting _settings;
    private static readonly ConditionalWeakTable<Vector2[], float[]> Curves = new();
    internal bool Erases => _settings.BlendMode.Value == BlendMode.Erase;
    public bool ScreenRadius { get; }
    internal (ImageTexture? Stamp, ImageTexture? Mask) TexturePair => _settings.RenderingType.Value == BrushRenderingType.Stamp
        ? (_settings.ActiveStampFlags.Value.HasFlag(StampFlags.StampTexture) ? _settings.StampTexture.Value : null,
           _settings.ActiveStampFlags.Value.HasFlag(StampFlags.MaskTexture) ? _settings.MaskTexture.Value : null) : default;
    // Godot's unit quad uses the configured dot size as its diameter. Below 150% zoom it shrinks with the image.
    public static StrokeMaterial WireframeDots { get; } = new(new StrokeBrushSetting
    {
        RenderingType = { Value = BrushRenderingType.Stamp },
        ActiveBrushFlags = { Value = 0 },
    }, screenRadius: true, minScreenZoom: 1.5f);
    private readonly float _minScreenZoom;
    public static StrokeMaterial Wireframe { get; } = CreateWireframe(0);
    public static StrokeMaterial DashedWireframe { get; } = CreateWireframe(BrushFlags.Dash);

    internal static void SetHighlightColor(Vector4 color) =>
        Wireframe._settings.Color.Value = DashedWireframe._settings.Color.Value = WireframeDots._settings.Color.Value = color;

    private static StrokeMaterial CreateWireframe(BrushFlags flags) => new(new StrokeBrushSetting
    {
        RenderingType = { Value = BrushRenderingType.Vanilla },
        ActiveBrushFlags = { Value = flags },
        DashLength = { Value = 10 }, GapLength = { Value = 5 }, DashForwardSpeed = { Value = 10 }
    }, screenRadius: true);

    // A tool can edit its own brush parameters while other strokes keep using the shared material.
    public StrokeMaterial Copy(out StrokeBrushSetting settings) => new(settings = _settings.CopySettings(), ScreenRadius, _minScreenZoom);

    internal static StrokeMaterial Missing { get; } = new(new() { RenderingType = { Value = BrushRenderingType.Vanilla },
        Color = { Value = new(220/255f, 20/255f, 60/255f, 1) }, ActiveBrushFlags = { Value = BrushFlags.Dash },
        DashLength = { Value = 5 }, GapLength = { Value = 5 }, DashForwardSpeed = { Value = 7 } });
    internal BrushUniform Parameters(Vector4 shape)
    {
        var flags = _settings.ActiveBrushFlags.Value;
        var color = _settings.ResolveColor(shape);
        return new(color.SrgbToLinear(), _settings.AlphaDensity.Value, flags, Erases ? 1u : 0u, 0,
            _settings.RenderingType.Value, _settings.ActiveStampFlags.Value, _settings.StampInterval.Value, _settings.StampRotation.Value,
            _settings.RotationNoiseAmplitude.Value, _settings.DashLength.Value, _settings.GapLength.Value, _settings.DashForwardSpeed.Value,
            ScreenRadius ? 1u : 0u, _minScreenZoom);
    }
    internal void WriteCurves(List<float> destination)
    {
        destination.AddRange(BakeCurve(_settings.Pressure2FlowCurve.Value));
        destination.AddRange(BakeCurve(_settings.FalloffCurve.Value));
        destination.AddRange(BakeCurve(_settings.DiskOpacityCurve.Value));
    }
    internal static float[] BakeCurve(ImmutableArray<Vector2> nodes) => Curves.GetValue(ImmutableCollectionsMarshal.AsArray(nodes)!, static points =>
        {
            var curve = new NaturalCubicSpline(ImmutableCollectionsMarshal.AsImmutableArray(points));
            var values = new float[512];
            for (int i = 0; i < values.Length; i++) values[i] = curve.Sample(i / 512f);
            return values;
        });
    public StrokeMaterial(StrokeBrushSetting settings, bool screenRadius = false, float minScreenZoom = 0)
    {
        _minScreenZoom = minScreenZoom;
        _settings = settings;
        ScreenRadius = screenRadius;
        Watch(settings.Color, RenderChange.Parameters); Watch(settings.ActiveBrushFlags, RenderChange.Parameters);
        Watch(settings.DashLength, RenderChange.Parameters); Watch(settings.GapLength, RenderChange.Parameters);
        Watch(settings.DashForwardSpeed, RenderChange.Parameters); Watch(settings.StampInterval, RenderChange.Parameters);
        Watch(settings.StampRotation, RenderChange.Parameters); Watch(settings.RotationNoiseAmplitude, RenderChange.Parameters);
        var boundTextures = TexturePair;
        void StampChanged(bool uniformChanged)
        {
            var next = TexturePair;
            if (next != boundTextures) { boundTextures = next; Change(RenderChange.Structure); }
            else if (uniformChanged) Change(RenderChange.Parameters);
        }
        settings.StampTexture.Skip(1).Subscribe(_ => StampChanged(false)).AddTo(Bindings);
        settings.MaskTexture.Skip(1).Subscribe(_ => StampChanged(false)).AddTo(Bindings);
        settings.ActiveStampFlags.Skip(1).Subscribe(_ => StampChanged(true)).AddTo(Bindings);
        settings.RenderingType.Skip(1).Subscribe(_ => StampChanged(true)).AddTo(Bindings);
        Watch(settings.DiskOpacityCurve);
        Watch(settings.BlendMode); Watch(settings.AlphaDensity, RenderChange.Parameters); Watch(settings.FalloffCurve); Watch(settings.Pressure2FlowCurve);
    }
    internal static StrokeMaterial From(Entity brush) => brush.IsNull ? Missing : brush.Get<StrokeMaterial>();
}

internal sealed class FillMaterial : BrushMaterial
{
    private readonly FillBrushSetting _settings;
    public Vector4 ResolveColor(Vector4 shape) => _settings.ResolveColor(shape).SrgbToLinear();
    public FillMaterial(FillBrushSetting settings)
    {
        _settings = settings;
        Watch(settings.FillColor, RenderChange.Parameters); Watch(settings.ActiveBrushFlags, RenderChange.Parameters);
    }
    internal static FillMaterial Hint { get; } = new(new() { ActiveBrushFlags = { Value = 0 }, FillColor = { Value = new(221/255f,137/255f,124/255f,1) } });
    internal static FillMaterial From(Entity brush) => brush.IsNull ? Hint : brush.Get<FillMaterial>();
}
