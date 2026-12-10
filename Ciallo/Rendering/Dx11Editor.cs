using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Platform.Surfaces;
using Avalonia.Win32.DirectX;
using Microsoft.Win32.SafeHandles;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Ciallo.Rendering;

// The window, not a canvas control or an Avalonia render session, owns the only swap chain.
internal sealed class Dx11Editor : IDirect3D11TexturePlatformSurface2
{
    private static readonly ConcurrentDictionary<nint, Dx11Editor> Windows = new();
    private readonly nint _hwnd;
    private readonly object _gate = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly ManualResetEvent _stop = new(false);
    private readonly TaskCompletionSource _finished = new(
        TaskCreationOptions.RunContinuationsAsynchronously
    );
    private bool _started,
        _closed,
        _writing,
        _visible = true;
    private volatile bool _stopping;
    private ID3D11Device _device = null!;
    private readonly Dx11Paint.Target?[] _gui = new Dx11Paint.Target?[3];
    private int _front = -1,
        _reading = -1;

    private sealed record View(
        object Owner,
        CanvasSubmission Submission,
        Vector2 Origin,
        PixelRect Clip,
        Func<CanvasCamera, CanvasCamera>? LatePan
    );

    private View[] _views = [];

    private Dx11Editor(nint hwnd) => _hwnd = hwnd;

    public static Dx11Editor Attach(Window window, nint hwnd)
    {
        var editor = new Dx11Editor(hwnd);
        Windows[hwnd] = editor;
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty)
            {
                lock (editor._gate)
                    editor._visible = window.WindowState != WindowState.Minimized;
                if (!editor._stopping)
                    editor._wake.Set();
            }
        };
        window.Closed += (_, _) =>
        {
            Windows.TryRemove(hwnd, out _);
            editor.CloseHandles();
        };
        return editor;
    }

    public static bool TryMap(IPlatformRenderSurface surface, out Dx11Editor? editor)
    {
        if (surface is INativePlatformHandleSurface { HandleDescriptor: "HWND" } window)
            return Windows.TryGetValue(window.Handle, out editor);
        editor = null;
        return false;
    }

    public void Update(
        object owner,
        CanvasSubmission submission,
        Vector2 origin,
        PixelRect clip,
        Func<CanvasCamera, CanvasCamera>? latePan
    )
    {
        var v = new View(owner, submission, origin, clip, latePan);
        var prev = _views;
        int index = Array.FindIndex(prev, x => x.Owner == owner);
        View[] next = index < 0 ? [.. prev, v] : (View[])prev.Clone();
        if (index >= 0)
            next[index] = v;
        Volatile.Write(ref _views, next);
        if (!_stopping)
            _wake.Set();
    }

    public void Suspend(object owner)
    {
        Volatile.Write(ref _views, _views.Where(v => v.Owner != owner).ToArray());
        if (!_stopping)
            _wake.Set();
    }

    public IDirect3D11TextureRenderTarget2 CreateRenderTarget(
        IPlatformGraphicsContext context,
        nint device
    )
    {
        lock (_gate)
        {
            if (!_started && !_stopping)
            {
                _started = true;
                Marshal.AddRef(device);
                _device = new(device);
                using var protection = _device.ImmediateContext.QueryInterface<ID3D11Multithread>();
                protection.SetMultithreadProtected(true);
                GraphicsBackend.BindDx11(device);
                new Thread(Run)
                {
                    IsBackground = true,
                    Name = "Ciallo DX11 editor",
                    Priority = ThreadPriority.AboveNormal,
                }.Start();
            }
        }
        return new Target(this);
    }

    private sealed class Target(Dx11Editor owner) : IDirect3D11TextureRenderTarget2
    {
        public PlatformRenderTargetState State =>
            owner._stopping
                ? PlatformRenderTargetState.NotReadyTryLater
                : PlatformRenderTargetState.Ready;

        public IDirect3D11TextureRenderTargetRenderSession BeginDraw(
            IRenderTarget.RenderTargetSceneInfo sceneInfo
        ) => owner.Begin(sceneInfo);

        public void Dispose() { }
    }

    private sealed class Write(Dx11Editor owner, int slot, Dx11Paint.Target image, double scale)
        : IDirect3D11TextureRenderTargetRenderSession
    {
        public nint D3D11Texture2D => image.Texture.NativePointer;
        public PixelSize Size => image.Size;
        public PixelPoint Offset => default;
        public double Scaling => scale;

        public void Dispose()
        {
            lock (owner._gate)
            {
                owner._front = slot;
                owner._writing = false;
                if (!owner._stopping)
                    owner._wake.Set();
                if (owner._closed)
                    owner.ReleaseGui();
            }
        }
    }

    private IDirect3D11TextureRenderTargetRenderSession Begin(
        IRenderTarget.RenderTargetSceneInfo info
    )
    {
        int slot = 0;
        lock (_gate)
        {
            if (_stopping)
                throw new RenderTargetNotReadyException();
            while (slot == _front || slot == _reading)
                slot++;
            _writing = true;
        }
        // No reader can acquire this slot before Write.Dispose publishes it.
        if (_gui[slot]?.Size != info.Size)
        {
            _gui[slot]?.Dispose();
            _gui[slot] = new(_device, info.Size, Format.B8G8R8A8_UNorm);
        }
        return new Write(this, slot, _gui[slot]!, info.Scaling);
    }

    public Task Stop()
    {
        lock (_gate)
        {
            _stopping = true;
            _stop.Set();
            if (!_started)
                _finished.TrySetResult();
        }
        return _finished.Task;
    }

    private void CloseHandles()
    {
        lock (_gate)
        {
            _closed = true;
            if (!_writing)
                ReleaseGui();
        }
        _stop.Dispose();
        _wake.Dispose();
    }

    private void Run()
    {
        try
        {
            PresentLoop();
        }
        finally
        {
            _finished.TrySetResult();
        }
    }

    private void PresentLoop()
    {
        using var dxgi = _device.QueryInterface<IDXGIDevice>();
        using var adapter = dxgi.GetAdapter();
        using var factory = adapter.GetParent<IDXGIFactory2>();
        const SwapChainFlags flags =
            SwapChainFlags.AllowTearing | SwapChainFlags.FrameLatencyWaitableObject;
        var desc = new SwapChainDescription1
        {
            Width = 1,
            Height = 1,
            Format = Format.B8G8R8A8_UNorm,
            BufferCount = 2,
            SampleDescription = new(1, 0),
            BufferUsage = Usage.RenderTargetOutput,
            SwapEffect = SwapEffect.FlipDiscard,
            Scaling = Scaling.None,
            AlphaMode = AlphaMode.Ignore,
            Flags = flags,
        };
        using var chain = factory.CreateSwapChainForHwnd(_device, _hwnd, desc);
        using var chain2 = chain.QueryInterface<IDXGISwapChain2>();
        chain2.MaximumFrameLatency = 1;
        factory.MakeWindowAssociation(_hwnd, WindowAssociationFlags.IgnoreAltEnter);
        using var capacity = new EventWaitHandle(false, EventResetMode.AutoReset);
        capacity.SafeWaitHandle = new SafeWaitHandle(chain2.FrameLatencyWaitableObject, true);
        WaitHandle[] work = [_stop, _wake],
            budget = [_stop, capacity];
        using var paint = new Dx11Paint(_device);
        ID3D11RenderTargetView? back = null;
        PixelSize size = default;
        try
        {
            while (true)
            {
                bool ready;
                lock (_gate)
                    ready = _visible && _front >= 0;
                if (!ready || Volatile.Read(ref _views).Length == 0)
                {
                    if (WaitHandle.WaitAny(work) == 0)
                        break;
                    lock (_gate)
                        ready = _visible && _front >= 0;
                    if (!ready)
                        continue;
                }
                // Wait BEFORE sampling the scene/camera, never after recording an obsolete input sample.
                if (WaitHandle.WaitAny(budget) == 0)
                    break;
                Dx11Paint.Target gui;
                lock (_gate)
                {
                    _reading = _front;
                    gui = _gui[_reading]!;
                }
                if (gui.Size != size)
                {
                    back?.Dispose();
                    size = gui.Size;
                    chain
                        .ResizeBuffers(2, (uint)size.Width, (uint)size.Height, desc.Format, flags)
                        .CheckError();
                    using var tex = chain.GetBuffer<ID3D11Texture2D>(0);
                    back = _device.CreateRenderTargetView(tex);
                }
                var views = Volatile.Read(ref _views);
                if (views.Length == 0)
                    paint.Composite(back!, size, gui, null, default, default);
                for (int i = 0; i < views.Length; i++)
                {
                    var view = views[i];
                    var frame = view.Submission;
                    var art = paint.Canvas(
                        frame,
                        view.LatePan?.Invoke(frame.Camera) ?? frame.Camera
                    );
                    paint.Composite(back!, size, gui, art, view.Origin, view.Clip, i > 0);
                }
                using (var cmds = paint.Context.FinishCommandList(false))
                    _device.ImmediateContext.ExecuteCommandList(cmds, true);
                // Same device and ordered immediate context: subsequent writes come after these GPU reads.
                lock (_gate)
                    _reading = -1;
                chain.Present(0, PresentFlags.AllowTearing).CheckError();
                paint.Reclaim();
            }
        }
        finally
        {
            back?.Dispose();
        }
    }

    // Both the presenter and the final GUI writer have finished before releasing the slots.
    private void ReleaseGui()
    {
        lock (_gate)
        {
            foreach (var t in _gui)
                t?.Dispose();
            if (_started)
                _device.Dispose();
        }
    }
}
