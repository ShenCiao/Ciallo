using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.KHR;

namespace Ciallo.Rendering.Vulkan;

internal sealed unsafe class VulkanPresentation : IDisposable
{
    private readonly KhrWin32Surface? _win32;
    private readonly KhrXlibSurface? _xlib;
    private readonly nint _display;
    private readonly nint _visualId;

    public VulkanPresentation(VulkanInstance instance)
    {
        if (OperatingSystem.IsWindows())
        {
            if (!instance.Api.TryGetInstanceExtension(instance.Native, out _win32))
                throw new NotSupportedException("Vulkan Win32 presentation is unavailable.");
        }
        else
        {
            if (!instance.Api.TryGetInstanceExtension(instance.Native, out _xlib))
                throw new NotSupportedException("Vulkan X11 presentation is unavailable.");
            _display = XOpenDisplay(0);
            if (_display == 0)
                throw new InvalidOperationException("Cannot open the X11 display for Vulkan GPU selection.");
            _visualId = XVisualIDFromVisual(XDefaultVisual(_display, XDefaultScreen(_display)));
        }
    }

    public bool Supports(PhysicalDevice device, uint family) => OperatingSystem.IsWindows()
        ? _win32!.GetPhysicalDeviceWin32PresentationSupport(device, family)
        : _xlib!.GetPhysicalDeviceXlibPresentationSupport(device, family, (nint*)_display, _visualId);

    public void Dispose()
    {
        _win32?.Dispose();
        _xlib?.Dispose();
        if (_display != 0)
            XCloseDisplay(_display);
    }

    [DllImport("libX11.so.6")]
    private static extern nint XOpenDisplay(nint name);
    [DllImport("libX11.so.6")]
    private static extern int XCloseDisplay(nint display);
    [DllImport("libX11.so.6")]
    private static extern int XDefaultScreen(nint display);
    [DllImport("libX11.so.6")]
    private static extern nint XDefaultVisual(nint display, int screen);
    [DllImport("libX11.so.6")]
    private static extern nint XVisualIDFromVisual(nint visual);
}
