using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using SkiaSharp;

namespace Ciallo.Rendering.Metal;

[SupportedOSPlatform("macos")]
internal static unsafe class MetalPaint
{
    internal const string Library = "CialloPaint";
    [DllImport(Library)] internal static extern void paintRelease(nint handle);
    [DllImport(Library)] private static extern nint paintErrorDomain(nint error);
    [DllImport(Library)] private static extern long paintErrorCode(nint error);
    [DllImport(Library)] private static extern nint paintErrorDescription(nint error);
    internal static Exception Failure(string operation, nint error)
    {
        if (error == 0) return new InvalidOperationException($"{operation} failed (no Metal command-buffer error).");
        var text = paintErrorDescription(error);
        try
        {
            var domain = Marshal.PtrToStringUTF8(paintErrorDomain(error));
            long code = paintErrorCode(error);
            return new InvalidOperationException($"{operation}: {domain} ({code}): {Marshal.PtrToStringUTF8(text)}")
                { Data = { ["GpuOperation"] = operation, ["MetalDomain"] = domain, ["MetalCode"] = code } };
        }
        finally { NativeMemory.Free((void*)text); paintRelease(error); }
    }
    [DllImport(Library)] private static extern nint paintFunction(nint device, [MarshalAs(UnmanagedType.LPUTF8Str)] string source, [MarshalAs(UnmanagedType.LPUTF8Str)] string entry, byte* error, int capacity);
    [DllImport(Library)] private static extern nint paintMaterial(nint device, nint vertex, nint fragment, int op, FillAttribute* attributes, int count, int stride, byte* error, int capacity);
    [DllImport(Library)] private static extern nint paintGeometry(nint device, nint* lines, int lineCount, nint* fills, int fillCount, void** data, nuint* lengths, ImageDraw* images, int imageCount, nint* textures, int textureCount, BrushTexturePair* brushPairs, int pairCount);
    [DllImport(Library)] internal static extern nint paintPage(nint device, void* data, nuint length);
    [DllImport(Library)] private static extern nint paintImage(nint device, nint queue, int width, int height, byte* rgba);
    [DllImport(Library)] internal static extern nint paintSurface(nint device, int width, int height, int mips = 0);
    [DllImport(Library)] internal static extern nint paintKeepOutput(nint surface);
    [DllImport(Library)] internal static extern int paintReadPixels(nint texture, nint queue, byte* rgba, out nint error);
    [DllImport(Library)] internal static extern nint paintOutput(nint surface);
    internal readonly record struct Pass(nint State, nint Geometry, nint InsertState, nint InsertGeometry, nint Steps, nint Draws, nint InsertDraws, int Count, int Slots, int Output);
    [DllImport(Library)] internal static extern nint paintCreatePass();
    [DllImport(Library)] internal static extern int paintEncode(nint surface, nint queue, nint* materials, in View view, in Pass content, in Pass overlay, in Pass underlay, out nint error);
    [DllImport(Library)] internal static extern void paintResetEditedBuffers(nint pass);
    internal enum BufferKind { Segments, FillPatches, Brushes, Ranges, Materials, Count }
    [DllImport(Library)] internal static extern nint paintMapBuffer(nint device, nint pass, BufferKind buffer, nuint bytes, out int slot, out int fresh, out nint error);
    [DllImport(Library)] internal static extern void paintEditImage(nint pass, int slot, in ImageDraw draw, nint replacement);
    [DllImport(Library)] internal static extern double paintWaitTime(nint surface, out nint error);
    [DllImport(Library)] internal static extern int paintPrepareReadback(nint surface);
    [DllImport(Library)] internal static extern int paintCopyReadback(nint surface, byte* rgba, out nint error);
    [DllImport(Library)] internal static extern void paintCommit(nint surface);
    internal readonly record struct View(float Width, float Height, Vector2 Center, float Zoom, float Time, Vector2 Right, Vector2 Down, uint FillAA, uint Padding);
    internal static nint[] Materials(nint device)
    {
        string Source(string name, string stage)
        {
            using var reader = new StreamReader(typeof(MetalPaint).Assembly.GetManifestResourceStream($"Ciallo.Shaders.{name}.{stage}.metal")!);
            return reader.ReadToEnd();
        }
        int present = (int)PaintOp.ClipMultiply + 1;
        var result = new nint[present + 1];
        byte* error = stackalloc byte[2048];
        var functions = new Dictionary<(string Name, string Stage), nint>();
        nint Function(string name, string stage)
        {
            if (functions.TryGetValue((name, stage), out var fn)) return fn;
            string entry = stage switch { "vert" => "vertexMain", "source" => "sourceMain", _ => "fragmentMain" };
            fn = paintFunction(device, Source(name, stage), entry, error, 2048);
            if (fn == 0) throw new NotSupportedException(Marshal.PtrToStringUTF8((nint)error));
            return functions[(name, stage)] = fn;
        }
        try
        {
            fixed (FillAttribute* layout = FillPatch.Layout)
                for (int i = 1; i <= present; i++)
                {
                    var op = (PaintOp)i;
                    var shader = op switch { PaintOp.Stroke or PaintOp.Erase => "stroke", PaintOp.Fill => "fill",
                        PaintOp.Image => "image", _ => i == present ? "present" : "composite" };
                    var fragment = op is >= PaintOp.Over and <= PaintOp.ClipMultiply ? "source" : "frag";
                    result[i] = paintMaterial(device, Function(shader,"vert"), Function(shader,fragment), i,
                        layout, FillPatch.Layout.Length, sizeof(FillPatch), error, 2048);
                    if (result[i] == 0) throw new NotSupportedException(Marshal.PtrToStringUTF8((nint)error));
                }
            return result;
        }
        catch { foreach (var material in result) paintRelease(material); throw; }
        finally { foreach (var fn in functions.Values) paintRelease(fn); }
    }
    internal static nint UploadImage(nint device, nint queue, Data.ImageTexture image)
    {
        fixed (byte* pixels = image.Pixels)
        {
            nint texture = paintImage(device, queue, image.Width, image.Height, pixels);
            return texture != 0 ? texture : throw new OutOfMemoryException("Metal image texture");
        }
    }
    internal static nint Upload(MetalGraphicsDevice device, PaintScene scene)
    {
        fixed (nint* lines = Array.ConvertAll(scene.LinePages, device.GetPage))
        fixed (nint* fills = Array.ConvertAll(scene.FillPages, device.GetPage))
        fixed (BrushTexturePair* pairs = scene.BrushTextures)
        fixed (nint* handles = Array.ConvertAll(scene.Textures, device.GetImage))
        fixed (ImageDraw* images = Array.ConvertAll(scene.Images, static image => image.Draw))
        fixed (BrushUniform* brushes = scene.Brushes) fixed (float* curves = scene.Curves)
        {
            void** buffers = stackalloc void*[2] { brushes, curves };
            nuint* lengths = stackalloc nuint[2] { (nuint)scene.Brushes.Length * (nuint)sizeof(BrushUniform), (nuint)scene.Curves.Length * 4 };
            var result = paintGeometry(device.DeviceHandle, lines, scene.LinePages.Length, fills, scene.FillPages.Length, buffers, lengths,
                images, scene.Images.Length, handles, scene.Textures.Length, pairs, scene.BrushTextures.Length);
            return result != 0 ? result : throw new OutOfMemoryException("Metal document buffers");
        }
    }
}

[SupportedOSPlatform("macos")]
internal sealed unsafe class MetalCanvasTexture : CanvasTexture
{
    private readonly MetalGraphicsDevice _gpu;
    private readonly OutputPool<nint> _outputs;
    private readonly MetalPaintPass _content;
    private MetalPaintPass? _overlay, _underlay;
    private readonly bool _window;
    public MetalCanvasTexture(MetalGraphicsDevice device, int width, int height, bool window = true) : base(width, height)
    {
        _window = window;
        _gpu = device;
        _outputs = new(() => MetalPaint.paintSurface(device.DeviceHandle, width, height, window ? 0 : 1) is var s && s != 0 ? s : throw new OutOfMemoryException("Metal canvas texture"), MetalPaint.paintRelease);
        _content = new(device);
    }
    internal override SKImage Render(GRContext skia, CanvasSubmission viewport, out CanvasFrames frames)
    {
        var surface = _outputs.Rent();
        frames = RenderTo(surface, viewport);
        return BorrowTexture(skia, MetalPaint.paintOutput(surface), Width, Height, !_window && Math.Max(Width, Height) > 1, SKColorType.Rgba8888,
            SKAlphaType.Unpremul, _outputs.ReturnBorrowed, surface);
    }

    internal static nint Capture(MetalGraphicsDevice gpu, CanvasSubmission viewport) => viewport.OnDevice(gpu, () =>
    {
        using var target = new MetalCanvasTexture(gpu, viewport.Size.Width, viewport.Size.Height, window: false);
        var surface = target._outputs.Rent();
        target.RenderTo(surface, viewport);
        var texture = MetalPaint.paintKeepOutput(surface);
        target._outputs.Return(surface);
        return texture;
    });

    private long _submitted;
    internal CanvasFrames RenderTo(nint surface, CanvasSubmission viewport, bool readback = false)
    {
        var presentation = viewport.Scene;
        var camera = viewport.Camera;
        var content = presentation.Content;
        var overlay = presentation.Overlay;
        var frames = presentation.Frames;
        int index = frames.Exposure;
        var commands = _content.Prepare(content, frames.Content, index, frames.Inserts);
        var front = PrepareBatch(ref _overlay, overlay, frames.Overlay);
        var back = PrepareBatch(ref _underlay, presentation.Underlay, frames.Underlay);
        var (right, down) = camera.Basis;
        var view = new MetalPaint.View(Width, Height, camera.Center, camera.Zoom, viewport.Seconds ?? CanvasShaderSettings.Time, right, down, CanvasShaderSettings.FillAA ? 1u : 0u, 0);
        fixed (PaintStep* steps = commands, guides = front, below = back)
        fixed (PaintStep* draws = frames.Content.Steps, inserted = frames.Inserts?.Steps, above = frames.Overlay?.Steps, behind = frames.Underlay?.Steps)
        fixed (nint* materials = _gpu.PaintMaterials)
        {
            var paint = _content.Describe(content, index, steps, commands.Length, draws, inserted);
            var guide = overlay == null ? default : _overlay!.Describe(overlay, 0, guides, front.Length, above);
            var under = presentation.Underlay is { } u ? _underlay!.Describe(u, 0, below, back.Length, behind) : default;
            if (MetalPaint.paintEncode(surface, _gpu.QueueHandle, materials, view, paint, guide, under, out var error) != 1)
                throw MetalPaint.Failure("Metal encode", error);
        }
        if (readback && MetalPaint.paintPrepareReadback(surface) == 0) throw new OutOfMemoryException("Metal readback buffer");
        using (_gpu.AcquireQueue()) MetalPaint.paintCommit(surface);
        presentation.Origin.TraceOnce("MetalSubmitted", frames, Width, Height, ref _submitted);
        return frames;
    }
    private PaintStep[] PrepareBatch(ref MetalPaintPass? pass, CanvasSceneVersion? version, PaintFrame? frame)
    {
        if (version == null) { pass?.Dispose(); pass = null; return []; }
        pass ??= new(_gpu);
        return pass.Prepare(version, frame!, 0);
    }
    internal static SKImage BorrowTexture(GRContext skia,nint texture,int width,int height,bool mipmapped,SKColorType color,SKAlphaType alpha,SKImageTextureReleaseDelegate release,object owner)
    {
        using var backend = new GRBackendTexture(width,height,mipmapped,new GRMtlTextureInfo(texture));
        return SKImage.FromTexture(skia,backend,GRSurfaceOrigin.TopLeft,color,alpha,null,release,owner) ?? throw new NotSupportedException("Skia cannot sample the shared Metal texture.");
    }
    public override void Dispose() { _underlay?.Dispose(); _overlay?.Dispose(); _content.Dispose(); _outputs.Dispose(); }
}

[SupportedOSPlatform("macos")]
internal sealed unsafe class MetalPaintPass(MetalGraphicsDevice gpu) : IDisposable
{
    private readonly MetalPaintInput _document = new(gpu);
    private MetalPaintInput? _inserts;
    private PaintPlayback? _playback;
    private ExposureSteps[] _commands = [];

    public MetalPaint.Pass Describe(CanvasSceneVersion version, int index, PaintStep* steps, int length, PaintStep* draws, PaintStep* inserted = null) =>
        new(_document.State, version.Metal, _inserts?.State ?? 0, version.Inserts?.Metal ?? 0,
            (nint)steps, (nint)draws, (nint)inserted, length, version.Playback.TargetCount, version.Playback.Plans[index].Output);
    public PaintStep[] Prepare(CanvasSceneVersion version, PaintFrame next, int index, PaintFrame? inserts = null)
    {
        if (_playback != version.Playback)
        {
            _playback = version.Playback;
            _commands = _playback.Plans.Select(p => new ExposureSteps(p, version.Scene.Edits.Initial, version.Inserts?.Scene.Edits.Initial)).ToArray();
        }
        _document.Update(version.Resources, next);
        if (version.Inserts != null) (_inserts ??= new(gpu)).Update(version.Inserts, inserts!);
        else if (_inserts != null) { _inserts.Dispose(); _inserts = null; }
        _commands[index].Update(next, inserts);
        return _commands[index].Steps;
    }
    public void Dispose() { _document.Dispose(); _inserts?.Dispose(); }
}

[SupportedOSPlatform("macos")]
internal sealed unsafe class MetalPaintInput(MetalGraphicsDevice gpu) : IDisposable
{
    private readonly nint _pass = MetalPaint.paintCreatePass();
    internal nint State => _pass;
    private CanvasSceneResources? _resources;
    private PaintFrame _frame = null!;
    private readonly PaintFrame?[,] _uploaded = new PaintFrame?[(int)MetalPaint.BufferKind.Count, 3];
    public void Update(CanvasSceneResources resources, PaintFrame next)
    {
        var scene = resources.Scene;
        bool newScene = _resources != resources;
        _resources = resources;
        if (newScene)
        {
            _frame = scene.Edits.Initial; Array.Clear(_uploaded);
            MetalPaint.paintResetEditedBuffers(_pass);
        }
        if (newScene || next.Materials != _frame.Materials) UploadMaterials(next);
        if (!ReferenceEquals(next, _frame))
        {
            var edits = next.ChangesSince(_frame);
            if (edits.Lines || edits.Fills)
            {
                var ranges = Map<InstanceDraw>(MetalPaint.BufferKind.Ranges, scene.Draws.Length, next, out var prior);
                next.Lines.WriteRanges(prior?.Lines ?? GeometryFrame<Segment>.Empty, ranges);
                next.Fills.WriteRanges(prior?.Fills ?? GeometryFrame<FillPatch>.Empty, ranges);
            }
            if (edits.Lines && next.Lines.Capacity != 0)
            {
                var data = Map<Segment>(MetalPaint.BufferKind.Segments, next.Lines.Capacity, next, out var prior);
                next.Lines.Upload(prior?.Lines ?? GeometryFrame<Segment>.Empty, data, prior == null);
            }
            if (edits.Fills && next.Fills.Capacity != 0)
            {
                var data = Map<FillPatch>(MetalPaint.BufferKind.FillPatches, next.Fills.Capacity, next, out var prior);
                next.Fills.Upload(prior?.Fills ?? GeometryFrame<FillPatch>.Empty, data, prior == null);
            }
            if (edits.Styles)
            {
                var data = Map<BrushUniform>(MetalPaint.BufferKind.Brushes, scene.Brushes.Length, next, out var prior);
                next.UploadStyles(scene, prior ?? scene.Edits.Initial, data, prior == null);
            }
            if (edits.Images)
                foreach (var (slot, image) in next.ImageChanges(_frame, scene))
                {
                    var before = _frame.Images.GetValueOrDefault(slot, scene.Images[slot]);
                    if (before == image) continue;
                    MetalPaint.paintEditImage(_pass, slot, image.Draw, image.Texture == before.Texture ? 0 : gpu.GetImage(image.Texture ?? ImagePrimitive.White));
                }
            _frame = next;
        }
    }
    private void UploadMaterials(PaintFrame frame) =>
        frame.Materials.CopyTo(Map<MaterialUniform>(MetalPaint.BufferKind.Materials, frame.Materials.Length, frame, out _));

    private Span<T> Map<T>(MetalPaint.BufferKind kind, int count, PaintFrame frame, out PaintFrame? previous) where T : unmanaged
    {
        nint data = MetalPaint.paintMapBuffer(gpu.DeviceHandle, _pass, kind, (nuint)count * (nuint)sizeof(T), out int slot, out int fresh, out var error);
        if (data == 0) throw MetalPaint.Failure("Metal map geometry", error);
        previous = fresh != 0 ? null : _uploaded[(int)kind,slot];
        _uploaded[(int)kind,slot] = frame;
        return new((void*)data, count);
    }
    public void Dispose() => MetalPaint.paintRelease(_pass);
}
