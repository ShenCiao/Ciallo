using Ciallo.Rendering;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Ciallo.GuiControl;

internal static class CanvasPointerRouting
{
    // The frame callback captures only the native handle and the physical-pixel anchor belonging
    // to this submission. It must never read Avalonia controls or write the editor's camera.
    internal static Func<CanvasCamera, CanvasCamera> SamplePanAtDraw(nint surface, Vector2 anchor) => camera =>
        GetCursorPos(out var p) && ScreenToClient(surface, ref p) ? camera.Pan(new Vector2(p.X, p.Y) - anchor) : camera;

    [DllImport("user32")] private static extern bool GetCursorPos(out System.Drawing.Point point);
    [DllImport("user32")] private static extern bool ScreenToClient(nint window, ref System.Drawing.Point point);

}
