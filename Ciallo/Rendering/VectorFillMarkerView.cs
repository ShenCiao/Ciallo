using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Data;
using Ciallo.Geometry;
using Frent;
using R3;

namespace Ciallo.Rendering;

// A screen-sized editing overlay. The marker's document drawable is a separate PolygonFillView.
internal sealed class VectorFillMarkerView : CanvasItemView, IImagePrimitives
{
    private ImageTexture? _texture;
    private Vector4 _markerColor = new(0, 0, 0, 1);
    public ImageTexture? Texture { get => _texture; set => Set(ref _texture, value, RenderChange.Parameters); }
    public Vector4 MarkerColor { get => _markerColor; set => Set(ref _markerColor, value, RenderChange.Parameters); }
    internal ImmutableArray<Vector2> Seeds { get; private set; } = [];
    internal ImmutableArray<float> MarkerRadii { get; private set; } = [];
    public void SetMarkerGeometry(ImmutableArray<Vector2> positions, ImmutableArray<float> radii)
    {
        Seeds = positions;
        MarkerRadii = radii;
        Change(RenderChange.Geometry);
    }
    internal void Bind(Entity shape)
    {
        var shapeColor = shape.Get<ShapeSetting>().Color;
        var style = new SerialDisposable();
        style.AddTo(Bindings);
        shape.Get<VectorFillMarkerSetting>().BrushE.Subscribe(b =>
        {
            var bindings = new CompositeDisposable();
            style.Disposable = bindings;
            if (b.IsNull) { Texture = null; ShapeColor = MarkerColor = new(0, 0, 0, 1); return; }
            var brush = b.Get<FillBrushSetting>();
            brush.FillColor.CombineLatest(brush.ActiveBrushFlags, shapeColor, (_, _, c) => brush.ResolveColor(c))
                .Subscribe(v => ShapeColor = v).AddTo(bindings);
            brush.MarkerTexture.Subscribe(v => Texture = v).AddTo(bindings);
            brush.MarkerColor.Subscribe(v => MarkerColor = v).AddTo(bindings);
        }).AddTo(Bindings);
        var s = shape.Get<SampledPolyline>();
        s.Positions.CombineLatest(s.Radii, (p, r) => (p, r)).Subscribe(v => SetMarkerGeometry(v.p, v.r)).AddTo(Bindings);
    }
    public int ImageCount => 2;
    public ViewField<ImmutableArray<Vector2>> Positions => field ??= new(this, () => Seeds);
    public ImagePrimitive ReadImage(int slot) => ReadImage(slot, null);
    public ImagePrimitive ReadImage(int slot, SceneFields? fields)
    {
        var seeds = fields == null ? Seeds : Positions.Read(fields);
        if (seeds.Length != 1 || (slot == 1 && Texture == null)) return default;
        float diameter = 2 * MarkerRadii[0];
        return new(slot == 0 ? ImagePrimitive.White : Texture, new(seeds[0], new(diameter, 0), new(0, diameter), QuadSpace.ScreenPixels,
            slot == 0 ? QuadPaint.Disc : QuadPaint.Texture, (slot == 0 ? ShapeColor : MarkerColor).SrgbToLinear()));
    }
}
