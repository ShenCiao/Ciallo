using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Ciallo.Rendering;

[SupportedOSPlatform("windows")]
internal sealed class WindowsGameScheduling : IDisposable
{
    [ThreadStatic] private static ThreadRegistration? _registration;
    private readonly ThreadRegistration _mainThread;
    private readonly uint _previousProcessPriority;

    public WindowsGameScheduling()
    {
        _previousProcessPriority = GetPriorityClass(GetCurrentProcess());
        if (_previousProcessPriority == 0 || !SetPriorityClass(GetCurrentProcess(), 0x8000))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot set AboveNormal process priority.");
        _mainThread = RegisterCurrentThread();
    }

    // Avalonia owns the render thread and exposes no thread-exit callback. Its registration
    // lasts until thread/process exit. Never revert MMCSS from a different thread.
    public static void PrioritizeRenderThread() => RegisterCurrentThread();

    private static ThreadRegistration RegisterCurrentThread() => _registration ??= new ThreadRegistration();

    public void Dispose()
    {
        _mainThread.Dispose();
        _registration = null;
        if (!SetPriorityClass(GetCurrentProcess(), _previousProcessPriority))
            Serilog.Log.Warning("Cannot restore process priority: {Win32Error}", Marshal.GetLastWin32Error());
    }

    private sealed class ThreadRegistration : IDisposable
    {
        private readonly nint _mmcss;
        private readonly int _previousPriority;

        public ThreadRegistration()
        {
            _previousPriority = GetThreadPriority(GetCurrentThread());
            uint taskIndex = 0;
            _mmcss = AvSetMmThreadCharacteristicsW("Games", ref taskIndex);
            if (_mmcss == 0)
                Serilog.Log.Warning("MMCSS Games unavailable on thread {ThreadId}: {Win32Error}",
                    GetCurrentThreadId(), Marshal.GetLastWin32Error());
            else if (!AvSetMmThreadPriority(_mmcss, 2)) // AVRT_PRIORITY_CRITICAL
                Serilog.Log.Warning("MMCSS Games priority request failed: {Win32Error}", Marshal.GetLastWin32Error());

            // Matches Godot's game main-thread policy. The process is AboveNormal, never Realtime.
            if (!SetThreadPriority(GetCurrentThread(), 15)) // THREAD_PRIORITY_TIME_CRITICAL
                Serilog.Log.Warning("Cannot raise interactive thread priority: {Win32Error}", Marshal.GetLastWin32Error());
            Serilog.Log.Information("ThreadScheduling {ThreadId} {MmcssGames} {Priority}", GetCurrentThreadId(), _mmcss != 0, GetThreadPriority(GetCurrentThread()));
        }

        public void Dispose()
        {
            if (_mmcss != 0 && !AvRevertMmThreadCharacteristics(_mmcss))
                Serilog.Log.Warning("Cannot unregister MMCSS Games: {Win32Error}", Marshal.GetLastWin32Error());
            if (!SetThreadPriority(GetCurrentThread(), _previousPriority))
                Serilog.Log.Warning("Cannot restore thread priority: {Win32Error}", Marshal.GetLastWin32Error());
        }
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern nint GetCurrentProcess();
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern nint GetCurrentThread();
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern uint GetPriorityClass(nint process);
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetPriorityClass(nint process, uint priorityClass);
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int GetThreadPriority(nint thread);
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetThreadPriority(nint thread, int priority);
    [DllImport("avrt.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint AvSetMmThreadCharacteristicsW(string taskName, ref uint taskIndex);
    [DllImport("avrt.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AvSetMmThreadPriority(nint handle, int priority);
    [DllImport("avrt.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AvRevertMmThreadCharacteristics(nint handle);
}
