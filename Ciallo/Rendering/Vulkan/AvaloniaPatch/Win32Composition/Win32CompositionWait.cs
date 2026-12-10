using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Avalonia.Media;

internal static unsafe partial class Win32CompositionWait
{
    private const uint QsSendMessage = 0x0040, MwmoInputAvailable = 0x0004;

    internal static void WaitForSentMessages(Task completion)
    {
        // A Win32 Vulkan present on another HWND can synchronously call the window
        // thread. Dispatch sent messages only: no queued input, timers or dispatcher jobs.
        var wait = ((IAsyncResult)completion).AsyncWaitHandle;
        var handle = wait.SafeWaitHandle.DangerousGetHandle();
        for (;;)
        {
            uint result = MsgWaitForMultipleObjectsEx(1, &handle, uint.MaxValue, QsSendMessage, MwmoInputAvailable);
            if (result == 0) break; // The compositor processed the disposal batch.
            if (result == uint.MaxValue) throw new Win32Exception(Marshal.GetLastPInvokeError());
            PeekMessageW(out _, 0, 0, 0, QsSendMessage << 16); // PM_QS_SENDMESSAGE | PM_NOREMOVE
        }
        GC.KeepAlive(wait);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Id;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public int X, Y;
        public uint Private;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial uint MsgWaitForMultipleObjectsEx(uint count, nint* handles, uint timeout, uint mask, uint flags);

    [LibraryImport("user32.dll")]
    private static partial int PeekMessageW(out Message message, nint window, uint min, uint max, uint remove);
}
