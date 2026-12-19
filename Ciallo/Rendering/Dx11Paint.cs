using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Ciallo.Data;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Buffer = Vortice.Direct3D11.ID3D11Buffer;
using PixelFormat = Vortice.DXGI.Format;

namespace Ciallo.Rendering;

// Records into a private deferred context. Only ExecuteCommandList touches ANGLE's immediate context.
internal sealed class Dx11Paint(ID3D11Device device) : IDisposable
{
    internal sealed class Target : IDisposable
    {
        public readonly ID3D11Texture2D Texture;
        public readonly ID3D11RenderTargetView Rtv;
        public readonly ID3D11ShaderResourceView Srv;
        public readonly PixelSize Size;

        public Target(ID3D11Device device, PixelSize size, PixelFormat format)
        {
            Size = size;
            Texture = device.CreateTexture2D(
                new Texture2DDescription(
                    format,
                    (uint)size.Width,
                    (uint)size.Height,
                    1,
                    1,
                    BindFlags.RenderTarget | BindFlags.ShaderResource
                )
            );
            Rtv = device.CreateRenderTargetView(Texture);
            Srv = device.CreateShaderResourceView(Texture);
        }

        public void Dispose()
        {
            Srv.Dispose();
            Rtv.Dispose();
            Texture.Dispose();
        }
    }

    internal readonly ID3D11DeviceContext Context = device.CreateDeferredContext();
    private readonly Dictionary<(string, string), ID3D11DeviceChild> _shaders = [];
    private readonly Dictionary<PaintOp, ID3D11BlendState> _blend = [];
    private readonly Dictionary<(object, bool), ID3D11DeviceChild> _geometry = [];
    private readonly Dictionary<(ImageTexture, bool), ID3D11ShaderResourceView> _textures = [];
    private readonly HashSet<object> _used = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(int, int), Target> _targets = [];
    private readonly Dictionary<uint, Buffer> _constants = [];
    private ID3D11InputLayout? _fillLayout;
    private readonly ID3D11RasterizerState _raster = device.CreateRasterizerState(
        RasterizerDescription.CullNone
    );
    private readonly ID3D11SamplerState _linear = device.CreateSamplerState(
        SamplerDescription.LinearClamp
    );

    private static byte[] Code(string name, string entry)
    {
        using var stream = typeof(Dx11Paint).Assembly.GetManifestResourceStream(
            $"Ciallo.Dx11.{name}.{entry}.cso"
        )!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    private void Program(string name, string pixel = "fragmentMain")
    {
        var vertex = name == "window" ? "present" : name;
        if (!_shaders.TryGetValue((vertex, "vertexMain"), out var vs))
            _shaders[(vertex, "vertexMain")] = vs = device.CreateVertexShader(
                Code(vertex, "vertexMain")
            );
        if (!_shaders.TryGetValue((name, pixel), out var ps))
            _shaders[(name, pixel)] = ps = device.CreatePixelShader(
                Code(name, pixel)
            );
        Context.VSSetShader((ID3D11VertexShader)vs);
        Context.PSSetShader((ID3D11PixelShader)ps);
    }

    private void Constant<T>(uint slot, T value)
        where T : unmanaged
    {
        // Per-slot buffers have room for every parameter block using that slot. Do not read past T on upload.
        if (!_constants.TryGetValue(slot, out var b))
            _constants[slot] = b = device.CreateBuffer(
                80,
                BindFlags.ConstantBuffer,
                ResourceUsage.Dynamic,
                CpuAccessFlags.Write
            );
        var data = Context.Map(b, MapMode.WriteDiscard);
        unsafe
        {
            Unsafe.WriteUnaligned((void*)data.DataPointer, value);
        }
        Context.Unmap(b, 0);
        Context.VSSetConstantBuffer(slot, b);
        Context.PSSetConstantBuffer(slot, b);
    }

    private void Resource(uint slot, ID3D11ShaderResourceView? srv)
    {
        Context.VSSetShaderResource(slot, srv);
        Context.PSSetShaderResource(slot, srv!);
    }

    private Target Surface(int group, int slot, PixelSize size)
    {
        if (_targets.TryGetValue((group, slot), out var t))
        {
            if (t.Size == size)
                return t;
            t.Dispose();
        }
        return _targets[(group, slot)] = new(
            device,
            size,
            group == 3 ? PixelFormat.R8G8B8A8_UNorm : PixelFormat.R16G16B16A16_Float
        );
    }

    private ID3D11DeviceChild Geometry<T>(T[] array, bool vertex = false)
        where T : unmanaged
    {
        _used.Add(array);
        if (_geometry.TryGetValue((array, vertex), out var result))
            return result;
        if (vertex)
            result = device.CreateBuffer(array, BindFlags.VertexBuffer, ResourceUsage.Immutable);
        else
        {
            using var b = device.CreateBuffer(
                array,
                BindFlags.ShaderResource,
                ResourceUsage.Immutable,
                CpuAccessFlags.None,
                ResourceOptionFlags.BufferAllowRawViews
            );
            result = device.CreateShaderResourceView(
                b,
                new ShaderResourceViewDescription(
                    b,
                    PixelFormat.R32_Typeless,
                    0,
                    (uint)(array.Length * Unsafe.SizeOf<T>() / 4),
                    BufferExtendedShaderResourceViewFlags.Raw
                )
            );
        }
        return _geometry[(array, vertex)] = result;
    }

    private unsafe ID3D11ShaderResourceView Texture(ImageTexture image, bool raw)
    {
        _used.Add(image);
        if (_textures.TryGetValue((image, raw), out var view))
            return view;
        var desc = new Texture2DDescription(
            raw ? PixelFormat.R8G8B8A8_UNorm : PixelFormat.R8G8B8A8_UNorm_SRgb,
            (uint)image.Width,
            (uint)image.Height,
            1,
            (uint)image.Levels,
            BindFlags.RenderTarget | BindFlags.ShaderResource,
            miscFlags: ResourceOptionFlags.GenerateMips
        );
        using var tex = device.CreateTexture2D(desc);
        fixed (byte* p = image.Pixels)
            Context.UpdateSubresource(tex, 0, null, (nint)p, (uint)image.Width * 4, 0);
        _textures[(image, raw)] = view = device.CreateShaderResourceView(tex);
        Context.GenerateMips(view);
        return view;
    }

    private ID3D11BlendState BlendState(PaintOp op)
    {
        if (_blend.TryGetValue(op, out var state))
            return state;
        var d = BlendDescription.Opaque;
        ref var b = ref d.RenderTarget[0];
        b.BlendEnable = op != PaintOp.Composite;
        b.SourceBlend = op switch
        {
            PaintOp.Erase or PaintOp.DestinationOut => Blend.Zero,
            PaintOp.ClipOver or PaintOp.ClipAdd => Blend.DestinationAlpha,
            PaintOp.ClipMultiply => Blend.DestinationColor,
            _ => Blend.One,
        };
        b.DestinationBlend = op is PaintOp.Add or PaintOp.ClipAdd
            ? Blend.One
            : Blend.InverseSourceAlpha;
        b.SourceBlendAlpha = op is PaintOp.Erase or PaintOp.DestinationOut ? Blend.Zero : Blend.One;
        b.DestinationBlendAlpha = Blend.InverseSourceAlpha;
        if (op == PaintOp.DestinationIn)
        {
            b.SourceBlend = b.SourceBlendAlpha = Blend.Zero;
            b.DestinationBlend = b.DestinationBlendAlpha = Blend.SourceAlpha;
        }
        if (op >= PaintOp.ClipOver)
            b.RenderTargetWriteMask =
                ColorWriteEnable.Red | ColorWriteEnable.Green | ColorWriteEnable.Blue;
        return _blend[op] = device.CreateBlendState(d);
    }

    private sealed class PassCache : IDisposable
    {
        public PaintFrame? Frame;
        private PaintScene? _scene;
        public PaintPlan? Plan;
        public ExposureSteps? Commands;
        public BrushUniform[] Brushes = [];
        public Segment[] Lines = [];
        public FillPatch[] Fills = [];

        private Buffer _materials = null!;
        private ID3D11ShaderResourceView _materialView = null!;

        // Keep the SRV and its backing buffer across publications, including undo and playback.
        public unsafe void BindMaterials(ID3D11Device device, ID3D11DeviceContext context, MaterialUniform[] data)
        {
            if (Frame?.Materials.Length != data.Length)
            {
                _materialView?.Dispose();
                _materials?.Dispose();
                _materials = device.CreateBuffer(data, BindFlags.ShaderResource, ResourceUsage.Default,
                    CpuAccessFlags.None, ResourceOptionFlags.BufferAllowRawViews);
                _materialView = device.CreateShaderResourceView(_materials, new ShaderResourceViewDescription(
                    _materials, PixelFormat.R32_Typeless, 0, (uint)(data.Length * sizeof(MaterialUniform) / 4),
                    BufferExtendedShaderResourceViewFlags.Raw));
            }
            else if (Frame.Materials != data)
            {
                fixed (MaterialUniform* p = data) context.UpdateSubresource(_materials, 0, null, (nint)p, 0, 0);
            }
            context.VSSetShaderResource(4, _materialView);
        }

        public void Dispose()
        {
            _materialView?.Dispose();
            _materials?.Dispose();
        }

        public void Set(PaintScene scene, PaintFrame frame)
        {
            if (_scene == scene && ReferenceEquals(Frame, frame))
                return;
            if (Frame?.Styles != frame.Styles || _scene != scene)
            {
                Brushes = frame.Styles.IsEmpty
                    ? scene.Brushes
                    : (BrushUniform[])scene.Brushes.Clone();
                foreach (var (i, v) in frame.Styles)
                    Brushes[i] = v;
            }
            if (Frame?.Lines != frame.Lines)
            {
                Lines = new Segment[frame.Lines.Capacity];
                frame.Lines.Upload(GeometryFrame<Segment>.Empty, Lines, true);
            }
            if (Frame?.Fills != frame.Fills)
            {
                Fills = new FillPatch[frame.Fills.Capacity];
                frame.Fills.Upload(GeometryFrame<FillPatch>.Empty, Fills, true);
            }
            _scene = scene;
            Frame = frame;
        }
    }

    private readonly PassCache[] _passes = [new(), new(), new()];
    private PassCache? _inserts;

    private Target Pass(
        int group,
        CanvasSceneVersion version,
        PaintFrame frame,
        int exposure,
        PixelSize size,
        PaintFrame? inserts = null
    )
    {
        var plan = version.Playback.Plans[exposure];
        var pass = _passes[group];
        if (pass.Plan != plan)
        {
            pass.Plan = plan;
            pass.Commands = new(plan, version.Scene.Edits.Initial, version.Inserts?.Scene.Edits.Initial);
        }
        pass.Commands!.Update(frame, inserts);
        if (group == 1 && inserts == null && _inserts != null) { _inserts.Dispose(); _inserts = null; }
        int bound = -1;
        foreach (var step in pass.Commands.Steps)
        {
            // Explicitly unbind sampled targets before they become render targets again.
            Resource(0, null);
            Resource(1, null);
            var target = Surface(group, step.Target, size);
            Context.OMSetRenderTargets(target.Rtv);
            if (step.Op is PaintOp.Clear or PaintOp.Composite)
                Context.ClearRenderTargetView(target.Rtv, new Color4(0, 0, 0, 0));
            if (step.Op == PaintOp.Clear)
                continue;
            Context.IASetInputLayout(null!);
            if (step.IsComposite)
            {
                if (step.Bounds.IsEmpty)
                    continue;
                Context.OMSetBlendState(BlendState(step.Op));
                Program("composite", step.InPlace ? "sourceMain" : "fragmentMain");
                Constant(5, new LayerParams(step.Opacity, (uint)step.First, step.Bounds));
                Resource(0, Surface(group, step.Source, size).Srv);
                if (!step.InPlace)
                    Resource(1, Surface(group, step.Backdrop, size).Srv);
                Context.Draw(4, 0);
                continue;
            }
            var scene = step.Source == 0 ? version.Scene : version.Inserts!.Scene;
            var current = step.Source == 0 ? frame : inserts!;
            var cache = step.Source == 0 ? pass : (_inserts ??= new());
            if (bound != step.Source)
            {
                cache.BindMaterials(device, Context, current.Materials);
                cache.Set(scene, current);
                bound = step.Source;
            }
            foreach (ref readonly var s in current.Steps.AsSpan(step.First, step.Count))
            {
                Context.OMSetBlendState(BlendState(s.Op));
                Context.IASetInputLayout(null!);
                if (s.Op == PaintOp.Image)
                {
                    var im = current.Images.GetValueOrDefault(s.First, scene.Images[s.First]);
                    Program("image");
                    Constant(1, im.Draw);
                    Resource(0, Texture(im.Texture ?? ImagePrimitive.White, false));
                    Context.Draw(4, 0);
                    continue;
                }
                bool fill = s.Op == PaintOp.Fill;
                int first = s.First,
                    count = s.Count;
                if (s.Edited != 0)
                {
                    (first, count) = fill
                        ? (
                            current.Fills.Batches[s.Edited - 1].First,
                            current.Fills.Batches[s.Edited - 1].Count
                        )
                        : (
                            current.Lines.Batches[s.Edited - 1].First,
                            current.Lines.Batches[s.Edited - 1].Count
                        );
                }
                if (count == 0)
                    continue;
                if (fill)
                {
                    Program("fill");
                    _fillLayout ??= device.CreateInputLayout(
                        FillPatch
                            .Layout.Select(
                                (a, i) =>
                                    new InputElementDescription(
                                        "TEXCOORD",
                                        (uint)i,
                                        a.Format switch
                                        {
                                            FillFormat.Float2 => PixelFormat.R32G32_Float,
                                            FillFormat.Float3 => PixelFormat.R32G32B32_Float,
                                            FillFormat.Float4 => PixelFormat.R32G32B32A32_Float,
                                            _ => PixelFormat.R32_UInt,
                                        },
                                        (uint)a.Offset,
                                        0,
                                        InputClassification.PerInstanceData,
                                        1
                                    )
                            )
                            .ToArray(),
                        Code("fill", "vertexMain")
                    );
                    Context.IASetInputLayout(_fillLayout);
                    var b = (Buffer)Geometry(
                        s.Edited != 0 ? cache.Fills : scene.FillPages[s.Page],
                        true
                    );
                    Context.IASetVertexBuffer(
                        0,
                        b,
                        (uint)Unsafe.SizeOf<FillPatch>(),
                        (uint)(first * Unsafe.SizeOf<FillPatch>())
                    );
                }
                else
                {
                    Program("stroke");
                    Constant(6, (uint)first);
                    Resource(
                        1,
                        (ID3D11ShaderResourceView)Geometry(
                            s.Edited != 0 ? cache.Lines : scene.LinePages[s.Page]
                        )
                    );
                    Resource(2, (ID3D11ShaderResourceView)Geometry(cache.Brushes));
                    Resource(3, (ID3D11ShaderResourceView)Geometry(scene.Curves));
                    var pair = scene.BrushTextures[s.Source];
                    Context.PSSetShaderResource(4, Texture(scene.Textures[pair.Stamp], true));
                    Resource(5, Texture(scene.Textures[pair.Mask], true));
                }
                Context.DrawInstanced(4, (uint)count, 0, 0);
            }
        }
        Context.OMSetRenderTargets((ID3D11RenderTargetView)null!);
        return Surface(group, plan.Output, size);
    }

    private record struct LayerParams(float Opacity, uint Tint, PaintBounds Bounds);

    private record struct View(
        Vector2 Size,
        Vector2 Center,
        float Zoom,
        float Time,
        Vector2 Right,
        Vector2 Down,
        uint Aa
    );

    internal readonly record struct Layers(Target Content, Target? Overlay, Target? Underlay);

    private record struct Output(uint HasOverlay, uint HasUnderlay, Vector2 Origin, Vector4 Clip);

    private readonly ID3D11RasterizerState _clip = device.CreateRasterizerState(
        new RasterizerDescription(CullMode.None, FillMode.Solid) { ScissorEnable = true }
    );

    public Layers Canvas(CanvasSubmission frame, CanvasCamera camera)
    {
        var scene = frame.Scene;
        var sample = scene.Frames;
        var (right, down) = camera.Basis;
        var size = frame.Size;
        var view = new View(
            new(size.Width, size.Height),
            camera.Center,
            camera.Zoom,
            frame.Seconds ?? CanvasShaderSettings.Time,
            right,
            down,
            CanvasShaderSettings.FillAA ? 1u : 0u
        );
        Context.RSSetState(_raster);
        Context.RSSetViewport(0, 0, size.Width, size.Height);
        Context.IASetPrimitiveTopology(PrimitiveTopology.TriangleStrip);
        Context.PSSetSampler(3, _linear);
        Constant(0, view);
        Constant(2, view);
        var under =
            scene.Underlay == null ? null : Pass(0, scene.Underlay, sample.Underlay!, 0, size);
        var art = Pass(1, scene.Content, sample.Content, sample.Exposure, size, sample.Inserts);
        var over = scene.Overlay == null ? null : Pass(2, scene.Overlay, sample.Overlay!, 0, size);
        return new(art, over, under);
    }

    public Target ResolveOffscreen(Layers art, PixelSize size)
    {
        var output = Surface(3, 0, size);
        Context.OMSetRenderTargets(output.Rtv);
        Context.OMSetBlendState(null);
        Context.IASetInputLayout(null!);
        Program("present");
        Constant(
            5,
            new Output(
                art.Overlay == null ? 0u : 1u,
                art.Underlay == null ? 0u : 1u,
                default,
                default
            )
        );
        Resource(0, art.Content.Srv);
        Resource(1, art.Overlay?.Srv);
        Resource(3, art.Underlay?.Srv);
        Context.Draw(3, 0);
        Context.OMSetRenderTargets((ID3D11RenderTargetView)null!);
        return output;
    }

    public void Composite(
        ID3D11RenderTargetView back,
        PixelSize window,
        Target gui,
        Layers? art,
        Vector2 origin,
        PixelRect clip,
        bool onlyCanvas = false
    )
    {
        Context.RSSetState(onlyCanvas ? _clip : _raster);
        if (onlyCanvas)
            Context.RSSetScissorRect(clip.X, clip.Y, clip.Right, clip.Bottom);
        Context.RSSetViewport(0, 0, window.Width, window.Height);
        Context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        Context.IASetInputLayout(null!);
        Context.OMSetBlendState(null);
        Context.OMSetRenderTargets(back);
        Program("window");
        Constant(
            5,
            new Output(
                art?.Overlay == null ? 0u : 1u,
                art?.Underlay == null ? 0u : 1u,
                origin,
                new(clip.X, clip.Y, clip.Right, clip.Bottom)
            )
        );
        Resource(4, gui.Srv);
        Resource(0, art?.Content.Srv);
        Resource(1, art?.Overlay?.Srv);
        Resource(3, art?.Underlay?.Srv);
        Context.Draw(3, 0);
    }

    public void Reclaim()
    {
        foreach (var key in _geometry.Keys)
        {
            if (_used.Contains(key.Item1))
                continue;
            _geometry[key].Dispose();
            _geometry.Remove(key);
        }
        foreach (var key in _textures.Keys)
        {
            if (_used.Contains(key.Item1))
                continue;
            _textures[key].Dispose();
            _textures.Remove(key);
        }
        _used.Clear();
    }

    public void Dispose()
    {
        foreach (var pass in _passes) pass.Dispose();
        _inserts?.Dispose();
        foreach (var d in _geometry.Values)
            d.Dispose();
        foreach (var d in _textures.Values)
            d.Dispose();
        foreach (var d in _targets.Values)
            d.Dispose();
        foreach (var d in _shaders.Values)
            d.Dispose();
        foreach (var d in _constants.Values)
            d.Dispose();
        foreach (var d in _blend.Values)
            d.Dispose();
        _fillLayout?.Dispose();
        _linear.Dispose();
        _raster.Dispose();
        _clip.Dispose();
        Context.Dispose();
    }
}
