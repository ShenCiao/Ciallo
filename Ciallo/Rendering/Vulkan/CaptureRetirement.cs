using Ciallo.Data;

namespace Ciallo.Rendering.Vulkan;

// One fence waiter per busy device, never the compositor thread. The cache key keeps the output
// alive, and the scene owns the input pages and textures until this render has finished.
internal sealed class CaptureRetirement
{
    private readonly Queue<(VulkanCanvasTexture Renderer, CanvasPresentation Scene, ImageTexture Output)> _pending = new();
    private bool _running;

    internal void Retire(VulkanCanvasTexture renderer, CanvasPresentation scene, ImageTexture output)
    {
        lock (_pending)
        {
            _pending.Enqueue((renderer, scene, output));
            if (_running) return;
            _running = true;
            ThreadPool.UnsafeQueueUserWorkItem(static queue => queue.Run(), this, preferLocal: false);
        }
    }

    private void Run()
    {
        while (true)
        {
            (VulkanCanvasTexture Renderer, CanvasPresentation Scene, ImageTexture Output) work;
            lock (_pending)
            {
                if (!_pending.TryDequeue(out work))
                {
                    _running = false; Monitor.PulseAll(_pending); return;
                }
            }
            work.Renderer.Dispose(); // Retires its submission before freeing command buffers and viewport targets.
            work.Scene.Release();
            GC.KeepAlive(work.Output);
        }
    }

    internal void Join()
    {
        lock (_pending) while (_running) Monitor.Wait(_pending);
    }
}
