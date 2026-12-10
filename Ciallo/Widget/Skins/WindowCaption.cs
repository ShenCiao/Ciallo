using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Ciallo.Widget;

// A native Windows caption isn't in Avalonia's visual tree. Keep the frame and its system buttons.
public sealed class WindowCaption : AvaloniaObject
{
    public static readonly AttachedProperty<Color?> ColorProperty =
        AvaloniaProperty.RegisterAttached<WindowCaption, Window, Color?>("Color");

    static WindowCaption() => ColorProperty.Changed.AddClassHandler<Window>((window, _) =>
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ||
            window.TryGetPlatformHandle() is not { HandleDescriptor: "HWND" } handle) return;
        const int dwmwaCaptionColor = 35;
        var rgb = GetColor(window) is { } c ? c.R | c.G << 8 | c.B << 16 : -1; // COLORREF or DWMWA_COLOR_DEFAULT
        Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(handle.Handle, dwmwaCaptionColor, in rgb, sizeof(int)));
    });

    public static Color? GetColor(Window window) => window.GetValue(ColorProperty);
    public static void SetColor(Window window, Color? value) => window.SetValue(ColorProperty, value);

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, in int value, int size);
}
