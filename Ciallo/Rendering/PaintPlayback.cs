using System.Collections.Immutable;
using Ciallo.Data;
using Frent;

namespace Ciallo.Rendering;

// A presentation of an existing layer. An instance never mutates the document's visibility or material.
internal readonly record struct LayerAppearance(float Opacity, uint Tint)
{
    public static LayerAppearance Silhouette(byte red, byte green, byte blue, float opacity) =>
        new(opacity, 0xff000000u | (uint)red | (uint)green << 8 | (uint)blue << 16);
}
internal readonly record struct LayerInstance(Entity Layer, LayerAppearance? Appearance = null);

internal sealed record OnionSkin(Entity Track, ImmutableArray<int> Offsets, LayerAppearance Past, LayerAppearance Future);

internal sealed class PaintLayer(LayerView? view, Entity entity = default)
{
    public readonly LayerView? View = view;
    public readonly List<Item> Items = [];
    public readonly Entity Entity = entity;
    public bool HasEraser, HasSource;
    internal PaintLayer? Coverage;
    internal bool HasCoverage => Coverage?.View!.Enabled == true;

    internal PaintLayer? Find(Entity id)
    {
        if (Entity == id) return this;
        if (Coverage is { } input && input.Entity == id) return input;
        foreach (var item in Items)
        {
            if (item.Layer?.Find(id) is { } child) return child;
            if (item.Track is { } track)
                foreach (var cel in track.Cels.Values)
                    if (cel.Find(id) is { } found) return found;
        }
        return null;
    }
    // Usually empty. A bottom insertion can make an otherwise inert leading eraser visible.
    public List<CanvasItemView>? LeadingErasers;
    internal readonly record struct Item(int First = 0, int Count = 0, PaintLayer? Layer = null, TrackLayers? Track = null, LayerAppearance? Appearance = null);
    internal sealed record TrackLayers(CelFolderView View, Dictionary<Entity, PaintLayer> Cels);
}

// One entry per exposure boundary across all tracks, never one entry per timeline frame.
internal sealed class PaintPlayback
{
    private readonly int[] _keys;
    public readonly PaintPlan[] Plans;
    public readonly int TargetCount;
    public int Index { get; }
    internal PaintLayer Root { get; }
    public PaintPlayback(PaintScene scene, OnionSkin? onion, int frame, PaintLayer? root = null)
    {
        Root = root ?? scene.Root;
        _keys = ExposureKeys(Root);
        Plans = new PaintPlan[_keys.Length];
        for (int i = 0; i < Plans.Length; i++)
        {
            Plans[i] = new(scene, _keys[i], onion, Root);
            TargetCount = Math.Max(TargetCount, Plans[i].TargetCount);
        }
        Index = ExposureAt(frame);
    }
    // Only the displayed subtree contributes time dependencies. A static root has one plan.
    private static int[] ExposureKeys(PaintLayer root)
    {
        SortedSet<int>? keys = null;
        Visit(root);
        return keys == null ? [int.MinValue] : [.. keys];

        void Visit(PaintLayer layer)
        {
            foreach (var item in layer.Items)
            {
                if (item.Layer != null) Visit(item.Layer);
                if (item.Track is not { } track) continue;
                (keys ??= [int.MinValue]).UnionWith(track.View.ExposureKeys);
                foreach (var cel in track.Cels.Values) Visit(cel);
            }
        }
    }
    internal int ExposureAt(int frame)
    {
        if (_keys.Length == 1) return 0;
        int index = Array.BinarySearch(_keys, frame);
        return index >= 0 ? index : ~index - 1;
    }
}

internal sealed class PaintPlan
{
    private readonly int[] _draws;
    public readonly PaintStep[] Steps;
    public readonly int TargetCount, Output;
    private readonly bool _composites;
    public PaintPlan(PaintScene scene, int frame, OnionSkin? onion, PaintLayer root)
    {
        var b = new Builder(scene, frame, onion);
        int output = -1;
        b.Children(root, ref output);
        Output = b.Materialize(output);
        TargetCount = b.Peak;
        _draws = [.. b.Draws];
        Steps = [.. b.Steps];
        _composites = Steps.Any(s => s.IsComposite);
        Resolve(Steps, scene.Edits.Initial);
    }

    internal bool DependsOnChanges(PaintStep[] steps, PaintBounds[] bounds, PaintFrame next)
    {
        bool commands = steps != next.Steps, boxes = _composites && bounds != next.DrawBounds;
        if (commands || boxes)
            foreach (int d in _draws)
                if (d >= 0 && ((commands && steps[d] != next.Steps[d]) || (boxes && bounds[d] != next.DrawBounds[d]))) return true;
        return false;
    }

    internal PaintStep[] Resolve(PaintFrame edits)
    {
        var steps = (PaintStep[])Steps.Clone();
        Resolve(steps, edits);
        return steps;
    }
    private void Resolve(PaintStep[] steps, PaintFrame edits)
    {
        Span<PaintBounds> bounds = TargetCount <= 128 ? stackalloc PaintBounds[TargetCount] : new PaintBounds[TargetCount];
        for (int i = 0; i < steps.Length; i++)
        {
            ref var s = ref steps[i];
            if (s.Op == PaintOp.Clear) bounds[s.Target] = PaintBounds.Empty;
            else if (s.IsComposite)
            {
                // DestinationIn must also clear destination pixels outside the source bounds.
                if (s.Op == PaintOp.DestinationIn)
                {
                    s = s with { Bounds = bounds[s.Backdrop] };
                    continue;
                }
                var box = s.Op is >= PaintOp.DestinationOut and <= PaintOp.ClipMultiply ? bounds[s.Backdrop] : bounds[s.Backdrop].Union(bounds[s.Source]);
                s = s with { Bounds = s.InPlace ? bounds[s.Source] : box };
                bounds[s.Target] = box;
            }
            else
            {
                int draw = _draws[i];
                s = edits.Steps[draw] with { Target = s.Target };
                bounds[s.Target] = bounds[s.Target].Union(edits.DrawBounds[draw]);
            }
        }
    }

    private sealed class Builder(PaintScene scene, int frame, OnionSkin? onion)
    {
        public readonly List<int> Draws = [];
        public readonly List<PaintStep> Steps = [];
        private readonly Stack<int> _free = [];
        public int Peak;
        private int Slot() => _free.TryPop(out int slot) ? slot : Peak++;
        private void Add(PaintStep step, int draw = -1) { Steps.Add(step); Draws.Add(draw); }
        public int Materialize(int target)
        {
            if (target >= 0) return target;
            int next = Slot(); Add(new(PaintOp.Clear, next)); return next;
        }
        private int Composite(int source, int backdrop, float opacity, LayerBlendMode blend, bool clip = false, uint tint = 0)
        {
            if (source < 0) return backdrop;
            if (backdrop < 0 && opacity == 1 && tint == 0) return source;
            backdrop = Materialize(backdrop);
            var op = (blend, clip) switch
            {
                (LayerBlendMode.Normal, false) => PaintOp.Over,
                (LayerBlendMode.Normal, true) => PaintOp.ClipOver,
                (LayerBlendMode.Add, false) => PaintOp.Add,
                (LayerBlendMode.Add, true) => PaintOp.ClipAdd,
                (LayerBlendMode.Multiply, true) => PaintOp.ClipMultiply,
                (LayerBlendMode.Multiply, false) => PaintOp.Composite,
                _ => throw new ArgumentOutOfRangeException(nameof(blend))
            };
            int target = op == PaintOp.Composite ? Slot() : backdrop;
            Add(new(op, target, Source: source, Backdrop: backdrop, Opacity: opacity, First: (int)tint));
            if (op == PaintOp.Composite) _free.Push(backdrop);
            _free.Push(source);
            return target;
        }
        private int ClipStack(int basis, LayerView layer, List<PaintLayer.Item> items, int start, int end)
        {
            // A hidden base supplies coverage once, after the clipped layers have blended together.
            int group = layer.Visible ? Composite(basis, -1, layer.Opacity, LayerBlendMode.Normal) : -1;
            for (int j = start; j < end; j++)
            {
                var clip = items[j].Layer!;
                if (!clip.View!.Visible || clip.View.Opacity == 0) continue;
                int front = Source(clip);
                group = Composite(front, group, clip.View.Opacity, clip.View.BlendMode, clip: layer.Visible);
            }
            if (layer.Visible) return group;
            return ApplyAlpha(group, basis, false, layer.Opacity);
        }

        private int ApplyAlpha(int target, int source, bool invert, float opacity = 1)
        {
            if (source < 0)
            {
                if (invert || target < 0) return target;
                _free.Push(target);
                return -1;
            }
            if (target >= 0)
                Add(new(invert ? PaintOp.DestinationOut : PaintOp.DestinationIn, target,
                    Source: source, Backdrop: target, Opacity: opacity));
            _free.Push(source);
            return target;
        }

        private int Source(PaintLayer layer)
        {
            int result = -1;
            Children(layer, ref result);
            if (result < 0 || !layer.HasCoverage) return result;
            int alpha = -1;
            var input = layer.Coverage!;
            Children(input, ref alpha);
            return ApplyAlpha(result, alpha, input.View!.Invert);
        }

        public void Children(PaintLayer parent, ref int target, bool flatten = false)
        {
            var items = parent.Items;
            bool isolate = parent.HasEraser;
            if (parent.View is CelFolderView)
            {
                items = [];
                foreach (var item in parent.Items)
                    if (item.Track is { } track)
                    {
                        foreach (var instance in track.View.LayersAt(frame, onion))
                        {
                            var cel = track.Cels[instance.Layer];
                            items.Add(new(Layer: cel, Appearance: instance.Appearance));
                        }
                    }
                    else items.Add(item);
            }
            if (flatten && !isolate)
                isolate = items.Exists(static item => item.Appearance == null && item.Layer?.View is { BlendMode: not LayerBlendMode.Normal });
            int content = flatten && isolate ? -1 : target;
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item.Layer is not { } child)
                {
                    for (int d = item.First; d < item.First + item.Count; d++)
                    {
                        var draw = scene.Draws[d];
                        if (draw.Op == PaintOp.Erase && content < 0) continue;
                        content = Materialize(content);
                        Add(draw with { Target = content }, d);
                    }
                    continue;
                }
                var layer = child.View!;
                if (item.Appearance is { } style)
                {
                    if (!layer.Visible || layer.Opacity == 0) continue;
                    int source = Source(child);
                    content = Composite(source, content, layer.Opacity * style.Opacity, LayerBlendMode.Normal, tint: style.Tint);
                    continue;
                }
                if (layer.ClippingMask) continue;
                int end = i + 1;
                while (end < items.Count && items[end].Appearance == null && items[end].Layer?.View is { ClippingMask: true }) end++;
                bool clipping = end > i + 1;
                if ((layer.Visible || clipping) && layer.Opacity > 0)
                {
                    if (!clipping && !child.HasCoverage && layer.Opacity == 1 && layer.BlendMode == LayerBlendMode.Normal) Children(child, ref content, true);
                    else
                    {
                        int source = Source(child);
                        if (clipping && source >= 0) source = ClipStack(source, layer, items, i + 1, end);
                        content = Composite(source, content, clipping ? 1 : layer.Opacity, layer.BlendMode);
                    }
                }
                i = end - 1;
            }
            target = flatten && isolate ? Composite(content, target, 1, LayerBlendMode.Normal) : content;
        }
    }
}

// A viewport may skip publications or revisit an exposure after edits to other cels.
// Keep only its plan inputs, never the old geometry or textures.
internal enum ExposureChange { None, Resolved, Changed }
internal sealed class ExposureSteps(PaintPlan plan, PaintFrame initial)
{
    private PaintStep[] _inputs = initial.Steps;
    private PaintBounds[] _bounds = initial.DrawBounds;
    internal PaintStep[] Steps { get; private set; } = plan.Steps;
    internal ExposureChange Update(PaintFrame next)
    {
        bool resolve = plan.DependsOnChanges(_inputs, _bounds, next);
        (_inputs, _bounds) = (next.Steps, next.DrawBounds);
        if (!resolve) return ExposureChange.None;
        var result = plan.Resolve(next);
        if (Steps.AsSpan().SequenceEqual(result)) return ExposureChange.Resolved;
        Steps = result;
        return ExposureChange.Changed;
    }
}
