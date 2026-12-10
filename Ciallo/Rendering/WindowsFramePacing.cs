using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Ciallo.Rendering;

[SupportedOSPlatform("windows")]
internal sealed class WindowsFramePacing : IDisposable
{
    private const uint TimerPeriodMilliseconds = 1;
    private const int ProcessPowerThrottling = 4;
    private const uint ExecutionSpeed = 0x1;
    private const uint IgnoreTimerResolution = 0x4;

    public WindowsFramePacing()
    {
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
        {
            // Explicit HighQoS. Windows 11 also needs the timer opt-out when occluded.
            var state = new ProcessPowerThrottlingState
            {
                Version = 1,
                ControlMask = ExecutionSpeed | (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)
                    ? IgnoreTimerResolution : 0),
                StateMask = 0
            };
            if (!SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling,
                    ref state, (uint)Marshal.SizeOf<ProcessPowerThrottlingState>()))
                throw new Win32Exception(Marshal.GetLastWin32Error(),
                    "Could not enable the Windows high-performance execution and timer policy.");
        }

        // Keep the request for the entire desktop lifetime, including idle and floating windows.
        // This improves Avalonia's timed waits; it does not request frames or invalidate layout.
        var result = TimeBeginPeriod(TimerPeriodMilliseconds);
        if (result != 0)
            throw new InvalidOperationException($"Windows rejected the 1 ms timer resolution request ({result}).");
    }

    public void Dispose() => TimeEndPeriod(TimerPeriodMilliseconds);

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessPowerThrottlingState
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern nint GetCurrentProcess();

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessInformation(nint process, int informationClass,
        ref ProcessPowerThrottlingState information, uint informationSize);

    [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod", ExactSpelling = true)]
    private static extern uint TimeBeginPeriod(uint period);

    [DllImport("winmm.dll", EntryPoint = "timeEndPeriod", ExactSpelling = true)]
    private static extern uint TimeEndPeriod(uint period);
}
