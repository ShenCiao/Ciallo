using System.Collections.Concurrent;
using System.Diagnostics;
using Avalonia.Media;
using Avalonia.Rendering;
using Ciallo.Diagnostics;

namespace Ciallo.Rendering;

// The process-wide ANGLE timer is also the owner of the immediate context and DXGI.
// A sleeping compositor must not stop submissions, or impose its frame rate on the canvas.
internal sealed class Dx11SubmissionThread : IRenderTimer
{
    private readonly Thread _ui = Thread.CurrentThread;
    private readonly Thread _owner;
    private readonly ConcurrentQueue<Action> _pending = new();
    private readonly AutoResetEvent _wake = new(false);
    private volatile Action<TimeSpan>? _tick;

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public Dx11SubmissionThread()
    {
        _owner = new Thread(Run)
        {
            IsBackground = true,
            Name = "DxgiRenderTimerLoop",
            Priority = ThreadPriority.AboveNormal,
        };
        _owner.SetApartmentState(ApartmentState.STA);
        _owner.Start();
    }

    public bool RunsInBackground => true;
    public Action<TimeSpan>? Tick
    {
        get => _tick;
        set
        {
            _tick = value;
            if (value != null)
                _wake.Set();
        }
    }

    private void Run()
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            // Alternate under load. Never drain one producer at the expense of the other.
            if (_pending.TryDequeue(out var work))
                work();
            if (_tick is { } tick)
            {
                Dx11Trace.Mark(0, 0, Dx11Phase.GuiBegin);
                tick(clock.Elapsed);
                Dx11Trace.Mark(0, 0, Dx11Phase.GuiEnd);
            }
            else if (work == null)
                _wake.WaitOne();
        }
    }

    public bool CheckAccess() => Thread.CurrentThread == _owner;

    internal void Enqueue(Action work)
    {
        _pending.Enqueue(work);
        _wake.Set();
    }

    public void Invoke(Action action) => Invoke(() => { action(); return true; });

    public T Invoke<T>(Func<T> action)
    {
        // A frozen image can first be requested inside an Avalonia draw.
        if (CheckAccess())
            return action();

        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Enqueue(() =>
        {
            try { result.SetResult(action()); }
            catch (Exception error) { result.SetException(error); }
        });
        if (Thread.CurrentThread == _ui && !result.Task.IsCompleted)
            Win32CompositionWait.WaitForSentMessages(result.Task);
        return result.Task.GetAwaiter().GetResult();
    }
}
