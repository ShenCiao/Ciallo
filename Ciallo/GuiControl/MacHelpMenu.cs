using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Ciallo.GuiControl;

[SupportedOSPlatform("macos")]
internal static class MacHelpMenu
{
    [DllImport("CialloPaint")]
    private static extern void cialloSetHelpMenu([MarshalAs(UnmanagedType.LPUTF8Str)] string manual,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string report);

    internal static void Attach(Window window)
    {
        // Avalonia exports each window's menu at Background priority. Use the installed NSMenu,
        // not a second copy of the managed menu or a guessed system-language title.
        window.Activated += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (window.IsActive) cialloSetHelpMenu(Localization.Localizer.Current["User manual"], Localization.Localizer.Current["Report bug"]);
        }, DispatcherPriority.ContextIdle);
    }
}
