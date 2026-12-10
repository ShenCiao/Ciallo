using System.Runtime.ExceptionServices;
using Ciallo.Diagnostics;
using Avalonia;
using Avalonia.Vulkan;
using System.Numerics;
using Silk.NET.Vulkan;

namespace Ciallo.Rendering.Vulkan;

internal readonly record struct CanvasView(CanvasCamera Camera, Extent2D Size, float? Seconds, Vector2 Origin, NavigatorGuide Guide);

internal sealed class VulkanCanvasLoop
{
    private readonly object _sync = new();
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly nint _window;
    private CanvasPresentation? _requested;
    private PixelSize _size;
    private CanvasCamera _camera;
    private Vector2 _origin;
    private NavigatorGuide _guide;
    private bool _dirty, _visible = true;
    private VulkanEditorFrames? _ui;
    internal void Publish(VulkanImageInfo image)
    {
        // Called holding the editor queue lease; teardown takes the same lease before disposing slots.
        if (_closing.Task.IsCompleted) return;
        (_ui ??= new((VulkanGraphicsDevice)GraphicsBackend.Device.Result)).Publish(image);
        Invalidate();
    }
    private void Invalidate() { lock (_sync) { _dirty = true; Monitor.Pulse(_sync); } }
    internal void SetGuide(NavigatorGuide guide) { lock (_sync) { _guide = guide; } }
    internal void SetVisible(bool visible) { lock (_sync) { _visible = visible; _dirty = true; Monitor.Pulse(_sync); } }
    private Func<CanvasCamera, CanvasCamera>? _sampleCamera;
    private float? _seconds;
    private readonly TaskCompletionSource _closing = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public VulkanCanvasLoop(nint window)
    {
        _window = window;
        new Thread(Run) { IsBackground = true, Name = "Ciallo canvas" }.Start();
    }

    public void Update(CanvasSubmission viewport, Vector2 origin, Func<CanvasCamera, CanvasCamera>? sampleCamera)
    {
        lock (_sync)
        {
            _seconds = viewport.Seconds; _origin = origin;
            bool wake = _requested == null || _size.Width == 0 || _size.Height == 0;
            (_requested, _camera, _size, _sampleCamera) = (viewport.Scene, viewport.Camera, viewport.Size, sampleCamera);
            if (wake) Monitor.Pulse(_sync);
        }
    }

    public void Suspend()
    {
        lock (_sync) { _requested = null; _sampleCamera = null; _size = default; _dirty = true; Monitor.Pulse(_sync); } // An acquired image finishes with its submitted view.
    }

    public Task Stop()
    {
        lock (_sync)
        {
            _closing.TrySetResult();
            Monitor.Pulse(_sync);
        }
        return _stopped.Task;
    }

    private CanvasView ReadView()
    {
        CanvasView view;
        Func<CanvasCamera, CanvasCamera>? sample;
        lock (_sync)
        {
            view = new(_camera, new((uint)_size.Width, (uint)_size.Height), _seconds, _origin, _guide);
            sample = _sampleCamera;
        }
        return sample == null ? view : view with { Camera = sample(view.Camera) };
    }

    private void Run()
    {
        CanvasPresentation? resident = null, sampled = null;
        PixelSize sampledSize = default;
        string stage = "Canvas.Start";
        VulkanCanvasSurface? surface = null;
        VulkanGraphicsDevice? gpu = null;
        ExceptionDispatchInfo? failure = null;
        void Failed(Exception error, string operation)
        {
            failure ??= ExceptionDispatchInfo.Capture(error);
            if (sampled != null) sampled.Origin.Failed(error, operation, sampled.Frames, sampledSize);
            else AppLog.Failed(error, Serilog.Log.Logger, operation);
        }
        Func<CanvasView> latestView = ReadView;
        try
        {
            var device = GraphicsBackend.Device;
            if (!device.IsCompleted) Task.WhenAny(device, _closing.Task).GetAwaiter().GetResult();
            if (_closing.Task.IsCompleted) return;
            gpu = (VulkanGraphicsDevice)device.GetAwaiter().GetResult();
            surface = new VulkanCanvasSurface(gpu, _window);
            while (true)
            {
                stage = "Canvas.WaitForDraw";
                DockResizeTrace.Mark(ResizePhase.FrameFenceBegin);
                surface.WaitForDraw();
                DockResizeTrace.Mark(ResizePhase.FrameFenceEnd);
                CanvasView view;
                CanvasPresentation? scene;
                lock (_sync)
                {
                    while (!_closing.Task.IsCompleted && (!_visible || (!_dirty && _requested == null))) Monitor.Wait(_sync);
                    if (_closing.Task.IsCompleted) break;
                    _dirty = false; scene = _requested;
                    view = new(_camera, new((uint)_size.Width, (uint)_size.Height), _seconds, _origin, _guide);
                }
                sampled = scene; sampledSize = new((int)view.Size.Width, (int)view.Size.Height);
                var previous = resident;
                if (previous != scene && scene != null)
                {
                    stage = "Canvas.RetainScene";
                    scene.Retain(gpu, previous);

                }
                stage = "Canvas.Present";
                DockResizeTrace.Mark(ResizePhase.FrameRequest, (int)view.Size.Width, (int)view.Size.Height);
                var pending = false;
                var slot = _ui?.Select(out pending);
                if (slot != null)
                {
                    if (!surface.Present(scene, view, latestView, slot)) { Thread.Sleep(2); Invalidate(); }
                }
                if (pending) Invalidate();
                if (slot == null || (pending && scene == null)) Thread.Sleep(1);
                resident = scene;
                if (previous != scene) previous?.Release(scene);
            }
        }
        catch (Exception error) { Failed(error, stage); }
        finally
        {
            try { surface?.Dispose(); }
            catch (Exception error) { Failed(error, "Canvas.CloseSurface"); }
            try { if (gpu != null) { using (gpu.LockQueue()) _ui?.Dispose(); } }
            catch (Exception error) { Failed(error, "Editor.CloseTextures"); }
            try { resident?.Release(); }
            catch (Exception error) { Failed(error, "Canvas.ReleaseScene"); }
            DockResizeTrace.Mark(ResizePhase.CanvasThreadExit);
            if (failure == null) _stopped.SetResult();
            else
            {
                _stopped.SetException(failure.SourceException);
                failure.Throw();
            }
        }
    }
}
