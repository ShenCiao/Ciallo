using System.Diagnostics.Tracing;

namespace Ciallo.Diagnostics;

// EventPipe/ETW timestamps let us measure the handoff separately from recording and Present.
[EventSource(Name = "Ciallo-Dx11")]
internal sealed class Dx11Trace : EventSource
{
    private static readonly Dx11Trace Source = new();

    [NonEvent]
    internal static void Mark(nint hwnd, long frame, Dx11Phase phase)
    {
        if (Source.IsEnabled())
            Source.Stage(hwnd, frame, phase);
    }

    [Event(1, Level = EventLevel.Informational)]
    public void Stage(long hwnd, long frame, Dx11Phase phase) => WriteEvent(1, hwnd, frame, (long)phase);
}

internal enum Dx11Phase : long
{
    WaitCapacity, CapacityReady, Sample, Recorded, Execute, Present, PresentReturned,
    GuiBegin, GuiEnd, MapBegin, MapEnd, GuiDrawBegin, GuiDrawEnd,
}
