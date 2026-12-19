using System.Numerics;
using System.Runtime.InteropServices;
using Ciallo.Data;
using Ciallo.Geometry;
using Frent;

namespace Ciallo.Rendering;

internal enum PaintOp { DrawRange = -1, Clear, Stroke, Erase, Fill, Composite, Image, Over, Add, DestinationIn, DestinationOut, ClipOver, ClipAdd, ClipMultiply }
// Shared with PaintSurface.m. For a primitive, Edited is its one-based indirect slot or zero.
// A DrawRange references [First, First + Count) in Source's draw table; Page identifies
// the layer range and Edited its command revision, including for cached pass comparisons.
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
    internal readonly Dictionary<Entity, PaintLayer> Layers;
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

    internal PaintScene(Entity document, Action<RenderResource>? observe, DocumentGeometry? geometry)
        : this(new Builder(observe, geometry),
            builder => builder.Layer(document, null)) { }

    internal static PaintScene FromViews(IEnumerable<CanvasItemView> views, Action<RenderResource> observe) =>
        new(new Builder(observe), builder => builder.Items(views, live: true));

    private PaintScene(Builder builder, Func<Builder, PaintLayer> buildRoot)
    {
        Root = buildRoot(builder); Layers = builder.Layers;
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
        Edits = new(this, builder.Lines, builder.Fills, builder.ImageSlots, builder.Styles, builder.Shared, builder.LiveBounds, builder.Ranges);
    }

    internal static PaintScene FromPlacements(PaintScene document, CanvasScene placements, Action<RenderResource> observe) =>
        new(new Builder(observe), builder => builder.Insert(document, placements));

    private sealed class Builder(Action<RenderResource>? observe, DocumentGeometry? geometry = null)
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
        internal readonly Dictionary<Entity, PaintLayer> Layers = [];
        private int SharedSlot(BrushMaterial? material)
        {
            if (material?.Shared is not { } state) return 0;
            if (Shared.TryGetValue(state, out int slot)) return slot;
            observe?.Invoke(state);
            Shared.Add(state, slot = 1 + Shared.Count);
            return slot;
        }
        private readonly Dictionary<StrokeMaterial, (uint Curve, int Pair)> _materials = [];
        private readonly Dictionary<(StrokeMaterial, Vector4), int> _staticStyles = [];
        public readonly List<BrushTexturePair> BrushTextures = [];
        private readonly Dictionary<BrushTexturePair, int> _pairs = [];
        private readonly List<int> _brushPairs = [];
        private int _batchStart;
        internal readonly List<PaintRange> Ranges = [];
        private void FinishRange(PaintLayer layer, int first, int input = 0)
        {
            if (first == Steps.Count) return;
            int start = first;
            while (start < Steps.Count && Steps[start].Op == PaintOp.Erase) start++;
            layer.Items.Add(new(Range: Ranges.Count, Input: input));
            Ranges.Add(new(first, Steps.Count - first, start - first, PaintBounds.Empty));
        }

        // Only replace the target's item list. Its ancestors, siblings and track dictionaries stay resident.
        internal PaintLayer Insert(PaintScene document, CanvasScene placements)
        {
            foreach (var id in placements.Targets)
            {
                if (!document.Layers.TryGetValue(id, out var original)) continue; // Target removed during a gesture.
                var layer = new PaintLayer(original.View, id) { HasEraser = original.HasEraser };
                Layers.Add(id, layer);
                bool source = false;
                void Append(CanvasItemView view)
                {
                    if (IsEraser(view))
                    {
                        if (!source) return;
                        layer.HasEraser = true;
                    }
                    int first = Steps.Count;
                    Draw(view, live: true);
                    source = true;
                    FinishRange(layer, first, 1);
                }
                foreach (var v in placements.At(id, ScenePosition.Bottom)) Append(v);
                if (source && original.LeadingErasers != null)
                    foreach (var v in original.LeadingErasers) Append(v);
                layer.Items.AddRange(original.Items);
                source |= original.HasSource;
                foreach (var v in placements.At(id, ScenePosition.Top)) Append(v);
            }
            return new(null);
        }

        public PaintLayer Items(IEnumerable<CanvasItemView> items, bool live = false)
        {
            var layer = new PaintLayer(null);
            foreach (var item in items) Draw(item, live);
            FinishRange(layer, 0);
            return layer;
        }

        public PaintLayer Layer(Entity parent, LayerView? view)
        {
            if (view != null) observe?.Invoke(view); // The document root is not a layer.
            var layer = new PaintLayer(view, parent);
            Layers.Add(parent, layer);
            if (parent.Has<CommonLayerSetting>() && !parent.Mask().IsNull)
            {
                var mask = parent.Mask();
                layer.Coverage = Layer(mask, mask.Get<LayerView>());
            }
            int first = Steps.Count;
            _batchStart = first;
            bool hasSource = false;
            void Flush() => FinishRange(layer, first);
            void Drawable(CanvasItemView item, bool live)
            {
                if (IsEraser(item))
                {
                    if (!hasSource) { (layer.LeadingErasers ??= []).Add(item); return; }
                    layer.HasEraser = true;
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
                    _pairs.Add(pair, pairIndex = BrushTextures.Count);
                    BrushTextures.Add(pair);
                }
                resources = ((uint)(_materials.Count), pairIndex);
                _materials.Add(material, resources);
                material.WriteCurves(Curves);
            }
            index = geometry == null ? Brushes.Count : Geometry.BrushSlot(primitive);
            if (observe == null) _staticStyles.Add(key, index);
            else Styles.Add(primitive, index);
            if (index >= Brushes.Count) { CollectionsMarshal.SetCount(Brushes,index+1); CollectionsMarshal.SetCount(_brushPairs,index+1); }
            _brushPairs[index] = resources.Pair;
            Brushes[index] = parameters with { CurveIndex = resources.Curve, MaterialIndex = (uint)SharedSlot(material) };
            return index;
        }

        private void Draw(CanvasItemView view, bool live = false, Entity layer = default)
        {
            observe?.Invoke(view);
            if (view is BrushPrimitiveView primitive)
            {
                if (primitive.Material == null) return;
                int brush = Material(primitive);
                int pair = _brushPairs[brush];
                var op = Brushes[brush].Erase != 0 ? PaintOp.Erase : PaintOp.Stroke;
                observe?.Invoke(primitive.Mesh);
                AddDraw(op, pair, live);
                int draw = Steps.Count - 1;
                LineParts.Add(new(layer,primitive.Mesh,draw,brush));
            }
            else if (view is IImagePrimitives images)
            {
                for (int slot = 0; slot < images.ImageCount; slot++)
                {
                    var image = images.ReadImage(slot);
                    if (image.Texture == null && observe == null) continue;
                    if (observe != null) ImageSlots.Add(new(images, slot, Steps.Count, Images.Count));
                    if (live) LiveBounds.Add(Steps.Count);
                    Steps.Add(new(PaintOp.Image, 0, Images.Count, 1, Source: Texture(image.Texture ?? ImagePrimitive.White)));
                    Images.Add(image);
                }
            }
            else if (view is PolygonFillView polygon)
            {
                int slot = SharedSlot(polygon.Material);
                AddDraw(PaintOp.Fill, 0, live);
                int draw = Steps.Count - 1;
                FillParts.Add(new(layer,view,draw,slot));
            }
            else throw new NotSupportedException($"No drawing primitive for {view.GetType().Name}.");
        }

        private int Texture(ImageTexture texture)
        {
            if (!_textureIndices.TryGetValue(texture, out int index))
            {
                _textureIndices.Add(texture, index = Textures.Count);
                Textures.Add(texture);
            }
            return index;
        }
        private void AddDraw(PaintOp op, int pair, bool live)
        {
            // The layer pages supply First/Count after all consecutively batchable items are known.
            if (live || Steps.Count == _batchStart || Steps[^1].Op != op || Steps[^1].Source != pair)
                Steps.Add(new(op, 0, Source: pair));
            if (live) { LiveBounds.Add(Steps.Count - 1); _batchStart = Steps.Count; }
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
