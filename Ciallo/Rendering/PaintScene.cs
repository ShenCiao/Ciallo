using System.Numerics;
using System.Runtime.InteropServices;
using Ciallo.Data;
using Ciallo.Geometry;
using Frent;

namespace Ciallo.Rendering;

internal enum PaintOp { Clear, Stroke, Erase, Fill, Composite, Image, Over, Add, DestinationIn, DestinationOut, ClipOver, ClipAdd, ClipMultiply }
// Shared with the Metal command encoder in PaintSurface.m. Edited is zero for a resident draw,
// otherwise its one-based indirect draw slot (the current instance range lives in the viewport).
[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal readonly record struct PaintStep(PaintOp Op, int Target, int First = 0, int Count = 0,
    int Source = 0, int Backdrop = 0, float Opacity = 1, PaintBounds Bounds = default, int Edited = 0, int Page = 0)
{
    public bool InPlace => Op is >= PaintOp.Over and <= PaintOp.ClipMultiply;
    public bool IsComposite => Op == PaintOp.Composite || InPlace;
}
internal readonly record struct BrushTexturePair(int Stamp, int Mask);
internal readonly record struct MaterialUniform(uint Visible);
internal readonly record struct BrushUniform(Vector4 Color, float Density, BrushFlags Flags, uint Erase, uint CurveIndex,
    BrushRenderingType Type, StampFlags StampFlags, float Interval, float Rotation, float Noise, float Dash, float Gap, float Speed,
    uint ScreenRadius, float MinScreenZoom = 0, uint MaterialIndex = 0, uint Pad2 = 0);
internal readonly record struct Segment(Vector2 Start, Vector2 End, Vector2 Radii, Vector2 Pressure, int Brush, float N0 = 0, float N1 = 0, int Pad = 0)
{
    public static Segment Dot(Vector2 center, float radius, float pressure, int brush) =>
        new(center, center, new(radius), new(pressure), brush);
}

// In shader location order; the native backends translate only the scalar formats.
internal enum FillFormat { Float2, Float3, Float4, UInt }
internal readonly record struct FillAttribute(FillFormat Format, int Offset);

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal readonly record struct FillPatch
{
    public const uint Fringe = 2;
    public readonly Vector2 A, B, C;
    public readonly Vector4 Color;
    public readonly uint Flags;
    public readonly Vector3 JoinA, JoinB, JoinC;
    public readonly uint MaterialIndex;

    public FillPatch(Vector2 a, Vector2 b, Vector2 c, Vector4 color, uint flags, Vector3 joinA, Vector3 joinB, Vector3 joinC, uint materialIndex = 0) =>
        (A, B, C, Color, Flags, JoinA, JoinB, JoinC, MaterialIndex) = (a, b, c, color, flags, joinA, joinB, joinC, materialIndex);
    internal static readonly FillAttribute[] Layout = [
        At(nameof(A), FillFormat.Float2), At(nameof(B), FillFormat.Float2), At(nameof(C), FillFormat.Float2),
        At(nameof(Color), FillFormat.Float4), At(nameof(Flags), FillFormat.UInt), At(nameof(JoinA), FillFormat.Float3),
        At(nameof(JoinB), FillFormat.Float3), At(nameof(JoinC), FillFormat.Float3), At(nameof(MaterialIndex), FillFormat.UInt)];
    private static FillAttribute At(string field, FillFormat format) => new(format, (int)Marshal.OffsetOf<FillPatch>(field));
}

/// <summary>Immutable document-space draws. No viewport, camera, or per-view GPU resources.</summary>
internal sealed class PaintScene
{
    private readonly int CurveCount;
    public readonly Segment[][] LinePages;
    public readonly BrushUniform[] Brushes;
    public readonly float[] Curves;
    public readonly FillPatch[][] FillPages;
    public readonly ImageTexture[] Textures;
    public readonly ImagePrimitive[] Images;
    public readonly BrushTexturePair[] BrushTextures;
    // Draw indices are stable across every exposure and viewport presentation of this scene.
    internal readonly PaintStep[] Draws;
    internal readonly PaintEditIndex Edits;
    internal readonly PaintBounds[] DrawBounds;
    internal readonly PaintLayer Root;
    internal readonly int[] ExposureKeys;
    internal readonly PaintPlayback Playback;

    internal PaintScene(Entity document, int frame, Action<RenderResource>? observe, DocumentGeometry? geometry)
        : this(new Builder(null, observe, geometry), frame,
            builder => builder.Layer(document, null)) { }

    internal static PaintScene FromViews(IEnumerable<CanvasItemView> views, Action<RenderResource> observe) =>
        new(new Builder(null, observe), 0, builder => builder.Items(views, live: true));

    private PaintScene(Builder builder, int frame, Func<Builder, PaintLayer> buildRoot)
    {
        Root = buildRoot(builder); CurveCount = builder.MaterialCount;
        ExposureKeys = [.. builder.Keys];
        BrushTextures = [.. builder.BrushTextures];
        Brushes = [.. builder.Brushes];
        Curves = [.. builder.Curves];
        Draws = [.. builder.Steps];
        Textures = [.. builder.Textures];
        Images = [.. builder.Images];
        DrawBounds = Enumerable.Repeat(PaintBounds.Empty, Draws.Length).ToArray();
        LinePages = builder.Geometry.Lines.Build(builder.LineParts, Draws, DrawBounds, builder.Lines, PaintBounds.Of);
        FillPages = builder.Geometry.Fills.Build(builder.FillParts, Draws, DrawBounds, builder.Fills, PaintBounds.Of);
        builder.Geometry.Finish();
        for (int i=0; i<Draws.Length; i++)
        {
            if (builder.LiveBounds.Contains(i)) DrawBounds[i] = PaintBounds.Viewport;
            else if (Draws[i].Op == PaintOp.Image) DrawBounds[i] = Images[Draws[i].First].Bounds;
        }
        Edits = new(this, builder.Lines, builder.Fills, builder.ImageSlots, builder.Styles, builder.Shared, builder.LiveBounds);
        Playback = new(this, null, frame);
    }

    // Resident draw numbers and brush slots remain valid. Only the new draws get editable
    // geometry; their layer items splice into the playback order, not the resident buffers.
    internal PaintScene(PaintScene resident, CanvasScene placements, Action<RenderResource> observe, int frame)
    {
        var b = new Builder(placements, observe);
        ExposureKeys = resident.ExposureKeys;
        LinePages = resident.LinePages; FillPages = resident.FillPages;
        Root = b.Insert(resident, placements.PlacementPaths());
        Draws = [.. resident.Draws, .. b.Steps];
        Brushes = [.. resident.Brushes, .. b.Brushes]; Curves = [.. resident.Curves, .. b.Curves];
        Images = [.. resident.Images, .. b.Images]; Textures = [.. resident.Textures, .. b.Textures];
        BrushTextures = [.. resident.BrushTextures, .. b.BrushTextures];
        DrawBounds = [.. resident.DrawBounds, .. Enumerable.Repeat(PaintBounds.Viewport, b.Steps.Count)];
        Edits = new(this, b.Lines, b.Fills, b.ImageSlots, b.Styles, b.Shared, b.LiveBounds, resident.Edits);
        Playback = new(this, null, frame);
    }

    private sealed class Builder(CanvasScene? placements, Action<RenderResource>? observe, DocumentGeometry? geometry = null)
    {
        public readonly DocumentGeometry Geometry = geometry ?? new();
        public readonly List<PagePart> LineParts = [], FillParts = [];
        public readonly List<BrushUniform> Brushes = [];
        public readonly List<float> Curves = [];
        public readonly List<PaintStep> Steps = [];
        public readonly List<ImageTexture> Textures = [];
        public readonly List<ImagePrimitive> Images = [];
        private readonly Dictionary<ImageTexture, int> _textureIndices = [];
        public readonly List<PrimitiveRange> Lines = [], Fills = [];
        public readonly List<ImageSlot> ImageSlots = [];
        public readonly HashSet<int> LiveBounds = [];
        public readonly Dictionary<BrushPrimitiveView, int> Styles = [];
        // Slot zero is always visible: tool guides, missing brushes and library samples.
        public readonly Dictionary<MaterialState, int> Shared = [];
        private PaintEditIndex? _resident;
        private int SharedSlot(BrushMaterial? material)
        {
            if (material?.Shared is not { } state) return 0;
            if (Shared.TryGetValue(state, out int slot)) return slot;
            if (_resident != null && _resident.TryGetMaterialSlot(state, out slot)) return slot;
            observe?.Invoke(state);
            Shared.Add(state, slot = (_resident?.Initial.Materials.Length ?? 1) + Shared.Count);
            return slot;
        }
        private readonly Dictionary<StrokeMaterial, (uint Curve, int Pair)> _materials = [];
        private readonly Dictionary<(StrokeMaterial, Vector4), int> _staticStyles = [];
        public readonly SortedSet<int> Keys = [int.MinValue];
        public readonly List<BrushTexturePair> BrushTextures = [];
        private readonly Dictionary<BrushTexturePair, int> _pairs = [];
        private readonly List<int> _brushPairs = [];
        private int _batchStart, _drawBase, _brushBase, _textureBase, _pairBase, _curveBase, _imageBase;
        private bool _inserting;
        internal PaintLayer Insert(PaintScene resident, HashSet<Entity> paths)
        {
            _inserting = true; _drawBase = resident.Draws.Length; _brushBase = resident.Brushes.Length;
            _textureBase = resident.Textures.Length; _pairBase = resident.BrushTextures.Length;
            _resident = resident.Edits;
            _curveBase = resident.CurveCount; _imageBase = resident.Images.Length;
            return Visit(resident.Root);
            PaintLayer Visit(PaintLayer old)
            {
                if (!paths.Contains(old.Entity)) return old;
                var layer = new PaintLayer(old.View, old.Entity) { Isolate = old.Isolate };
                if (old.Coverage is { } input)
                    layer.Coverage = input with { Layer = Visit(input.Layer) };
                bool source = false;
                void Append(CanvasItemView v)
                {
                    if (IsEraser(v)) { if (!source) return; layer.Isolate = true; }
                    int first = Steps.Count;
                    Draw(v, true); source = true;
                    layer.Items.Add(new(_drawBase + first, Steps.Count - first));
                }
                foreach (var v in placements!.At(old.Entity, ScenePosition.Bottom)) Append(v);
                if (source && old.LeadingErasers != null) foreach (var v in old.LeadingErasers) Append(v);
                foreach (var item in old.Items)
                    layer.Items.Add(item.Layer != null ? item with { Layer = Visit(item.Layer) } : item.Track is { } t
                        ? item with { Track = new(t.View, t.Cels.ToDictionary(x => x.Key, x => Visit(x.Value))) } : item);
                source |= old.HasSource;
                foreach (var v in placements.At(old.Entity, ScenePosition.Top)) Append(v);
                return layer;
            }
        }
        internal int MaterialCount => _materials.Count;

        public PaintLayer Items(IEnumerable<CanvasItemView> items, bool live = false)
        {
            var layer = new PaintLayer(null);
            foreach (var item in items) Draw(item, live);
            layer.Items.Add(new(0,Steps.Count));
            return layer;
        }

        public PaintLayer Layer(Entity parent, LayerView? view)
        {
            if (view != null) observe?.Invoke(view); // The document root is not a layer.
            var layer = new PaintLayer(view, parent);
            if (parent.Has<CommonLayerSetting>() && !parent.Mask().IsNull)
            {
                var mask = parent.Mask();
                var setting = mask.Get<LayerMaskSetting>();
                var input = Layer(mask, mask.Get<LayerView>());
                layer.Coverage = new(input, setting.Enabled.Value, setting.Invert.Value);
            }
            int first = Steps.Count;
            _batchStart = first;
            bool hasSource = false;
            void Flush()
            {
                if (Steps.Count != first) layer.Items.Add(new(first, Steps.Count - first));
            }
            void Drawable(CanvasItemView item, bool live)
            {
                if (IsEraser(item))
                {
                    if (!hasSource) { (layer.LeadingErasers ??= []).Add(item); return; }
                    layer.Isolate = true;
                }
                Draw(item, live, parent);
                hasSource = true;
            }
            if (view is ImageLayerView image) Drawable(image, false);
            if (view is CelFolderView track)
            {
                Flush();
                var cels = new Dictionary<Entity, PaintLayer>();
                foreach (var (id, cel) in Geometry.ChildrenOf(parent)) cels.Add(id, Layer(id, (LayerView)cel));
                foreach (var key in track.ExposureKeys) Keys.Add(key);
                layer.Items.Add(new(Track: new(track, cels)));
                hasSource = true;
                _batchStart = first = Steps.Count;
            }
            else foreach (var (id, child) in Geometry.ChildrenOf(parent))
            {
                if (child is LayerView childLayer)
                {
                    Flush();
                    var sub = Layer(id, childLayer);
                    layer.Isolate |= sub.View!.BlendMode != LayerBlendMode.Normal;
                    layer.Items.Add(new(Layer: sub));
                    hasSource = true;
                    _batchStart = first = Steps.Count;
                }
                else Drawable(child, false);
            }
            layer.HasSource = hasSource;
            Flush();
            return layer;
        }

        private bool IsEraser(CanvasItemView view)
        {
            if (view is not BrushPrimitiveView primitive) return false;
            observe?.Invoke(primitive);
            if (primitive.Material is not { } material) return false;
            observe?.Invoke(material);
            return material.Erases;
        }

        private int Material(BrushPrimitiveView primitive)
        {
            var material = primitive.Material!;
            observe?.Invoke(material);
            if (Styles.TryGetValue(primitive, out int index)) return index;
            var parameters = material.Parameters(primitive.ShapeColor);
            var key = (material, parameters.Color);
            if (observe == null && _staticStyles.TryGetValue(key, out index)) return index;
            if (!_materials.TryGetValue(material, out var resources))
            {
                var textures = material.TexturePair;
                var pair = new BrushTexturePair(Texture(textures.Stamp ?? ImagePrimitive.White), Texture(textures.Mask ?? ImagePrimitive.White));
                if (!_pairs.TryGetValue(pair, out int pairIndex))
                {
                    _pairs.Add(pair, pairIndex = _pairBase + BrushTextures.Count);
                    BrushTextures.Add(pair);
                }
                resources = ((uint)(_curveBase + _materials.Count), pairIndex);
                _materials.Add(material, resources);
                material.WriteCurves(Curves);
            }
            index = geometry == null ? _brushBase + Brushes.Count : Geometry.BrushSlot(primitive);
            if (observe == null) _staticStyles.Add(key, index);
            else Styles.Add(primitive, index);
            int local = index - _brushBase;
            if (local >= Brushes.Count) { CollectionsMarshal.SetCount(Brushes,local+1); CollectionsMarshal.SetCount(_brushPairs,local+1); }
            _brushPairs[local] = resources.Pair;
            Brushes[local] = parameters with { CurveIndex = resources.Curve, MaterialIndex = (uint)SharedSlot(material) };
            return index;
        }

        private void Draw(CanvasItemView view, bool live = false, Entity layer = default)
        {
            observe?.Invoke(view);
            if (view is BrushPrimitiveView primitive)
            {
                if (primitive.Material == null) return;
                int brush = Material(primitive);
                int pair = _brushPairs[brush - _brushBase];
                var op = Brushes[brush - _brushBase].Erase != 0 ? PaintOp.Erase : PaintOp.Stroke;
                observe?.Invoke(primitive.Mesh);
                AddDraw(op, pair, live);
                int draw = _drawBase + Steps.Count - 1;
                if (_inserting) Lines.Add(new(primitive.Mesh, draw, 0, 0, brush, PaintBounds.Empty));
                else LineParts.Add(new(layer,primitive.Mesh,draw,brush));
            }
            else if (view is IImagePrimitives images)
            {
                for (int slot = 0; slot < images.ImageCount; slot++)
                {
                    var image = images.ReadImage(slot);
                    if (image.Texture == null && observe == null) continue;
                    if (observe != null) ImageSlots.Add(new(images, slot, _drawBase + Steps.Count, _imageBase + Images.Count));
                    if (live) LiveBounds.Add(_drawBase + Steps.Count);
                    Steps.Add(new(PaintOp.Image, 0, _imageBase + Images.Count, 1, Source: Texture(image.Texture ?? ImagePrimitive.White)));
                    Images.Add(image);
                }
            }
            else if (view is PolygonFillView polygon)
            {
                int slot = SharedSlot(polygon.Material);
                AddDraw(PaintOp.Fill, 0, live);
                int draw = _drawBase + Steps.Count - 1;
                if (_inserting) Fills.Add(new(view,draw,0,0,slot,PaintBounds.Empty));
                else FillParts.Add(new(layer,view,draw,slot));
            }
            else throw new NotSupportedException($"No drawing primitive for {view.GetType().Name}.");
        }

        private int Texture(ImageTexture texture)
        {
            if (!_textureIndices.TryGetValue(texture, out int index))
            {
                _textureIndices.Add(texture, index = _textureBase + Textures.Count);
                Textures.Add(texture);
            }
            return index;
        }
        private void AddDraw(PaintOp op, int pair, bool live)
        {
            // The layer pages supply First/Count after all consecutively batchable items are known.
            if (live || Steps.Count == _batchStart || Steps[^1].Op != op || Steps[^1].Source != pair)
                Steps.Add(new(op, 0, Source: pair));
            if (live) { LiveBounds.Add(_drawBase + Steps.Count - 1); _batchStart = Steps.Count; }
        }
    }
}

internal readonly record struct PaintBounds(Vector2 Min, Vector2 Max)
{
    // Unmeasured live draws can move anywhere; composite them over the viewport, not the original paper.
    public static PaintBounds Viewport => new(new(float.MinValue), new(float.MaxValue));
    public static PaintBounds Empty => new(new(float.PositiveInfinity), new(float.NegativeInfinity));
    public PaintBounds Union(PaintBounds other) => new(Vector2.Min(Min, other.Min), Vector2.Max(Max, other.Max));
    public PaintBounds Include(Vector2 point) => new(Vector2.Min(Min, point), Vector2.Max(Max, point));
    public PaintBounds Disc(Vector2 center, float radius) => Union(new(center - new Vector2(radius), center + new Vector2(radius)));
    internal static PaintBounds Of(ReadOnlySpan<Segment> segments)
    {
        var bounds = Empty;
        foreach (var line in segments) bounds = bounds.Disc(line.Start, line.Radii.X).Disc(line.End, line.Radii.Y);
        return bounds;
    }
    internal static PaintBounds Of(ReadOnlySpan<FillPatch> triangles)
    {
        var bounds = Empty; foreach (var t in triangles) bounds = bounds.Include(t.A).Include(t.B).Include(t.C);
        return bounds;
    }
    internal bool MayShrink(PaintBounds old, PaintBounds next) =>
        (Min.X == old.Min.X && next.Min.X > Min.X) || (Min.Y == old.Min.Y && next.Min.Y > Min.Y) ||
        (Max.X == old.Max.X && next.Max.X < Max.X) || (Max.Y == old.Max.Y && next.Max.Y < Max.Y);
    public bool IsEmpty => Max.X < Min.X;
}

// Mirrors the two mode words in image.wgsl. Checker tint stores the two linear levels and tile size in pixels.
internal enum QuadSpace : uint { World, ScreenPixels, Viewport }
internal enum QuadPaint : uint { Texture, Disc, Checker }
internal readonly record struct ImageDraw(Vector2 Center, Vector2 AxisX, Vector2 AxisY, QuadSpace Space, QuadPaint Paint, Vector4 Tint)
{
    internal PaintBounds Bounds
    {
        get
        {
            var half = (Vector2.Abs(AxisX) + Vector2.Abs(AxisY)) * .5f;
            return new(Center - half, Center + half);
        }
    }
}
