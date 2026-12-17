using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Platform.Surfaces;
using Avalonia.Threading;
using Avalonia.Win32.DirectX;
using Ciallo.Diagnostics;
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
    private Dx11GraphicsDevice _gpu = null!;
    private readonly Dx11Paint.Target?[] _gui = new Dx11Paint.Target?[3];
    private int _front = -1,
        _reading = -1;

    // Stable across view publications. Each canvas can request one UI update for its next frame.
    internal sealed class ViewHandle
    {
        private Action? _nextFrame;

        public void RequestFrame(Action callback) => Volatile.Write(ref _nextFrame, callback);

        public void DispatchFrame()
        {
            if (Volatile.Read(ref _nextFrame) != null && Interlocked.Exchange(ref _nextFrame, null) is { } callback)
                Dispatcher.UIThread.Post(callback, DispatcherPriority.Render);
        }
    }

    private readonly record struct View(
        ViewHandle Owner,
        CanvasSubmission Submission,
        Vector2 Origin,
        PixelRect Clip,
        CameraTransition? Transition,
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
        ViewHandle owner,
        CanvasSubmission submission,
        Vector2 origin,
        PixelRect clip,
        CameraTransition? transition,
        Func<CanvasCamera, CanvasCamera>? latePan
    )
    {
        var prev = _views;
        int index = 0;
        while (index < prev.Length && prev[index].Owner != owner)
            index++;
        var next = new View[Math.Max(prev.Length, index + 1)];
        prev.CopyTo(next, 0);
        next[index] = new(owner, submission, origin, clip, transition, latePan);
        Volatile.Write(ref _views, next);
        if (!_stopping)
            _wake.Set();
    }

    public void Suspend(ViewHandle owner)
    {
        Volatile.Write(ref _views, _views.Where(v => v.Owner != owner).ToArray());
        // No more frames while suspended. Hand any pending animation back to the UI clock.
        owner.DispatchFrame();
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
                _gpu = GraphicsBackend.BindDx11(device);
                new Thread(Run)
                {
                    IsBackground = true,
                    Name = "Ciallo DX11 recorder",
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
            Dx11Trace.Mark(owner._hwnd, 0, Dx11Phase.GuiDrawEnd);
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
        Dx11Trace.Mark(_hwnd, 0, Dx11Phase.GuiDrawBegin);
        // No reader can acquire this slot before Write.Dispose publishes it.
        if (_gui[slot]?.Size != info.Size)
        {
            _gui[slot]?.Dispose();
            _gui[slot] = new(_gpu.Native, info.Size, Format.B8G8R8A8_UNorm);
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

    // JIT this long-lived loop up front: on-stack replacement stalls the recorder mid-frame.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void PresentLoop()
    {
        var submission = _gpu.Submission;
        var chain = submission.Invoke(() => new SwapChain(_gpu.Native, _hwnd));
        try
        {
            using var paint = new Dx11Paint(_gpu.Native);
            WaitHandle[] work = [_stop, _wake],
                budget = [_stop, chain.Capacity];
            ID3D11RenderTargetView? back = null;
            PixelSize size = default;
            // One outstanding frame per recorder: reuse the callback and its completion signal.
            using var returned = new AutoResetEvent(false);
            ExceptionDispatchInfo? failure = null;
            ID3D11CommandList commands = null!;
            long id = 0;
            Action submit = () =>
            {
                try
                {
                    Dx11Trace.Mark(_hwnd, id, Dx11Phase.Execute);
                    _gpu.Execute(commands);
                    Dx11Trace.Mark(_hwnd, id, Dx11Phase.Present);
                    chain.Present();
                    Dx11Trace.Mark(_hwnd, id, Dx11Phase.PresentReturned);
                }
                catch (Exception error)
                {
                    failure = ExceptionDispatchInfo.Capture(error);
                }
                returned.Set();
            };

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
                ++id;
                Dx11Trace.Mark(_hwnd, id, Dx11Phase.WaitCapacity);
                if (WaitHandle.WaitAny(budget) == 0)
                    break;
                Dx11Trace.Mark(_hwnd, id, Dx11Phase.CapacityReady);
                Dx11Paint.Target gui;
                lock (_gate)
                {
                    _reading = _front;
                    gui = _gui[_reading]!;
                }
                if (gui.Size != size)
                {
                    size = gui.Size;
                    back = submission.Invoke(() => chain.Resize(size));
                }
                Dx11Trace.Mark(_hwnd, id, Dx11Phase.Sample);
                var views = Volatile.Read(ref _views);
                if (views.Length == 0)
                    paint.Composite(back!, size, gui, null, default, default);
                for (int i = 0; i < views.Length; i++)
                {
                    ref readonly var view = ref views[i];
                    var frame = view.Submission;
                    var camera = view.Transition?.SampleAtDraw(Stopwatch.GetTimestamp()) ?? frame.Camera;
                    var art = paint.Canvas(frame, view.LatePan?.Invoke(camera) ?? camera);
                    paint.Composite(back!, size, gui, art, view.Origin, view.Clip, i > 0);
                }
                // Keep the command list and GUI slot alive until the owner has consumed both.
                using (commands = paint.Context.FinishCommandList(false))
                {
                    Dx11Trace.Mark(_hwnd, id, Dx11Phase.Recorded);
                    submission.Enqueue(submit);
                    foreach (ref readonly var view in views.AsSpan())
                        view.Owner.DispatchFrame();
                    returned.WaitOne();
                    failure?.Throw();
                }
                lock (_gate)
                    _reading = -1;
                paint.Reclaim();
            }
        }
        finally
        {
            submission.Invoke(chain.Dispose);
        }
    }

    // Only the submission thread calls DXGI. The recorder waits on Capacity and borrows
    // the RTV until the next resize, without holding a lock across the handoff.
    private sealed class SwapChain : IDisposable
    {
        private const SwapChainFlags Flags =
            SwapChainFlags.AllowTearing | SwapChainFlags.FrameLatencyWaitableObject;
        private const Format BackBufferFormat = Format.B8G8R8A8_UNorm;
        private readonly ID3D11Device _device;
        private readonly IDXGISwapChain2 _chain;
        private ID3D11RenderTargetView? _back;
        public EventWaitHandle Capacity { get; }

        public SwapChain(ID3D11Device device, nint hwnd)
        {
            _device = device;
            using var dxgi = device.QueryInterface<IDXGIDevice>();
            using var adapter = dxgi.GetAdapter();
            using var factory = adapter.GetParent<IDXGIFactory2>();
            var desc = new SwapChainDescription1
            {
                Width = 1,
                Height = 1,
                Format = BackBufferFormat,
                BufferCount = 2,
                SampleDescription = new(1, 0),
                BufferUsage = Usage.RenderTargetOutput,
                SwapEffect = SwapEffect.FlipDiscard,
                Scaling = Scaling.None,
                AlphaMode = AlphaMode.Ignore,
                Flags = Flags,
            };
            using var chain = factory.CreateSwapChainForHwnd(device, hwnd, desc);
            _chain = chain.QueryInterface<IDXGISwapChain2>();
            _chain.MaximumFrameLatency = 1;
            factory.MakeWindowAssociation(hwnd, WindowAssociationFlags.IgnoreAltEnter);
            Capacity = new EventWaitHandle(false, EventResetMode.AutoReset)
            {
                SafeWaitHandle = new SafeWaitHandle(_chain.FrameLatencyWaitableObject, true),
            };
        }

        public ID3D11RenderTargetView Resize(PixelSize size)
        {
            _back?.Dispose();
            _chain.ResizeBuffers(2, (uint)size.Width, (uint)size.Height, BackBufferFormat, Flags).CheckError();
            using var tex = _chain.GetBuffer<ID3D11Texture2D>(0);
            return _back = _device.CreateRenderTargetView(tex);
        }

        public void Present() => _chain.Present(0, PresentFlags.AllowTearing).CheckError();

        public void Dispose()
        {
            _back?.Dispose();
            Capacity.Dispose();
            _chain.Dispose();
        }
    }

    // Both the presenter and the final GUI writer have finished before releasing the slots.
    private void ReleaseGui()
    {
        lock (_gate)
        {
            foreach (var t in _gui)
                t?.Dispose();
        }
    }
}
