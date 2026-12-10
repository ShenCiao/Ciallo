using Avalonia.Controls;
using System.Diagnostics;
using System.Diagnostics.Tracing;

namespace Ciallo.Diagnostics;

[EventSource(Name = "Ciallo-DockResize", Guid = "6CE18E35-A403-4A27-976B-3F2BA5330B84")]
internal sealed class DockResizeTrace : EventSource
{
    private static readonly DockResizeTrace Source = new();
    public static bool Active => Source.IsEnabled();

    [Conditional("DEBUG")]
    public static void Mark(ResizePhase phase, int a = 0, int b = 0)
    {
        if (Source.IsEnabled()) Source.Stage((int)phase, a, b);
    }

#if DEBUG
    internal static void AttachPointerTrace(Window window)
    {
        if (Active) Win32Properties.AddWndProcHookCallback(window, TracePointer);
    }
    private static nint TracePointer(nint hwnd, uint message, nint keys, nint position, ref bool handled)
    {
        if (message is 0x201 or 0x202 || (message == 0x200 && (keys & 1) != 0))
            DockResizeTrace.Mark(message == 0x201 ? ResizePhase.PointerDown : message == 0x202 ? ResizePhase.PointerUp : ResizePhase.PointerMove,
                (short)position, (short)(position >> 16));
        return 0;
    }
#endif

    [Event(1, Level = EventLevel.Informational)]
    public void Stage(int phase, int a, int b) => WriteEvent(1, phase, a, b);
}

internal enum ResizePhase
{
    PointerDown, PointerMove, PointerUp, LayoutPixels, CanvasHwndSize, HolderHwndSize,
    EditorPaint, FrameFenceBegin, FrameFenceEnd, FrameRequest, RebuildBegin, NativeExtent,
    RetireQueueLock, RetireQueueIdle, RetireQueueDone, Destroyed, SwapchainCreated,
    ViewportAllocated, CommandsRecorded, AcquireBegin, AcquireResult, SubmitBegin,
    PresentQueueLock, PresentBegin, PresentResult, CanvasThreadExit, PresentedSize, SurfaceHwndSize
}
