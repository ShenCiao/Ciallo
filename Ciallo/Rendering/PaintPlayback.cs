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

    // Usually empty. A bottom insertion can make an otherwise inert leading eraser visible.
    public List<CanvasItemView>? LeadingErasers;
    internal readonly record struct Item(int Range = 0, PaintLayer? Layer = null, TrackLayers? Track = null, LayerAppearance? Appearance = null, int Input = 0);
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
    internal int Frame { get; }
    public PaintPlayback(PaintScene scene, OnionSkin? onion, int frame, PaintLayer? root = null, PaintScene? inserts = null)
    {
        Root = root ?? scene.Root;
        Frame = frame;
        _keys = inserts == null ? ExposureKeys(Root) : [frame];
        Plans = new PaintPlan[_keys.Length];
        for (int i = 0; i < Plans.Length; i++)
        {
            Plans[i] = new(scene, _keys[i], onion, Root, inserts);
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
    public readonly PaintStep[] Steps;
    public readonly int TargetCount, Output;
    private readonly bool _composites;
    public PaintPlan(PaintScene scene, int frame, OnionSkin? onion, PaintLayer root, PaintScene? inserts = null)
    {
        var b = new Builder(scene, frame, onion, inserts);
        int output = -1;
        b.Children(root, ref output);
        Output = b.Materialize(output);
        TargetCount = b.Peak;
        Steps = [.. b.Steps];
        _composites = Steps.Any(s => s.IsComposite);
        Resolve(Steps, scene.Edits.Initial, inserts?.Edits.Initial);
    }

    internal bool DependsOnChanges(PaintRange[] previous, PaintRange[] next, int input)
    {
        if (previous == next) return false;
        foreach (ref readonly var step in Steps.AsSpan())
        {
            if (step.Op != PaintOp.DrawRange || step.Source != input) continue;
            ref readonly var a = ref previous[step.Page];
            ref readonly var b = ref next[step.Page];
            if (a.Revision != b.Revision || (_composites && a.Bounds != b.Bounds)) return true;
        }
        return false;
    }

    internal PaintStep[] Resolve(PaintFrame edits, PaintFrame? inserts = null)
    {
        var steps = (PaintStep[])Steps.Clone();
        Resolve(steps, edits, inserts);
        return steps;
    }
    private void Resolve(PaintStep[] steps, PaintFrame edits, PaintFrame? inserts)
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
                var range = (s.Source == 0 ? edits : inserts!).Ranges[s.Page];
                s = s with { Edited = range.Revision };
                bounds[s.Target] = bounds[s.Target].Union(range.Bounds);
            }
        }
    }

    private sealed class Builder(PaintScene scene, int frame, OnionSkin? onion, PaintScene? inserts)
    {
        public readonly List<PaintStep> Steps = [];
        private readonly Stack<int> _free = [];
        public int Peak;
        private int Slot() => _free.TryPop(out int slot) ? slot : Peak++;
        private void Add(PaintStep step) => Steps.Add(step);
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
            parent = inserts?.Layers.GetValueOrDefault(parent.Entity) ?? parent;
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
                    var range = (item.Input == 0 ? scene : inserts!).Edits.Initial.Ranges[item.Range];
                    int skip = content < 0 ? range.Skip : 0;
                    if (skip == range.Count) continue;
                    content = Materialize(content);
                    Add(new(PaintOp.DrawRange, content, range.First + skip, range.Count - skip, item.Input, Page: item.Range));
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
internal sealed class ExposureSteps(PaintPlan plan, PaintFrame initial, PaintFrame? inserts = null)
{
    private PaintRange[] _ranges = initial.Ranges;
    private PaintRange[]? _insertRanges = inserts?.Ranges;
    internal PaintStep[] Steps { get; private set; } = plan.Steps;
    internal ExposureChange Update(PaintFrame next, PaintFrame? local = null)
    {
        bool resolve = plan.DependsOnChanges(_ranges, next.Ranges, 0) ||
            local != null && plan.DependsOnChanges(_insertRanges!, local.Ranges, 1);
        (_ranges, _insertRanges) = (next.Ranges, local?.Ranges);
        if (!resolve) return ExposureChange.None;
        var result = plan.Resolve(next, local);
        if (Steps.AsSpan().SequenceEqual(result)) return ExposureChange.Resolved;
        Steps = result;
        return ExposureChange.Changed;
    }
}
