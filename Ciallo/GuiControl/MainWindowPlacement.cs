using Avalonia;
using Avalonia.Controls;
using Ciallo.UserData;

namespace Ciallo.GuiControl;

internal static class MainWindowPlacement
{
    internal static void Apply(Window window, MainWindowSettings saved, Size? temporarySize)
    {
        PixelPoint? position = saved.NormalBounds is { } bounds ? new(bounds.X, bounds.Y) : null;
        var screen = position is { } point ? window.Screens.ScreenFromPoint(point) : null;
        screen ??= window.Screens.Primary;
        var size = temporarySize ?? (saved.NormalBounds is { } normal ? new Size(normal.Width, normal.Height) : new Size(window.Width, window.Height));
        if (screen != null)
        {
            var area = screen.WorkingArea;
            size = size.Constrain(area.Size.ToSize(screen.Scaling));
            if (position is { } origin)
            {
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.Position = new(Math.Clamp(origin.X, area.X, area.Right - 64), Math.Clamp(origin.Y, area.Y, area.Bottom - 64));
            }
        }
        window.Width = size.Width;
        window.Height = size.Height;
        if (temporarySize.HasValue) return; // --window-size must not update the saved window.

        window.WindowState = saved.State == WindowState.Minimized ? WindowState.Normal : saved.State;
        NormalWindowBounds.Track(window, (p, s) => saved.NormalBounds = new(p.X, p.Y, s.Width, s.Height));
        window.Closing += (_, _) => saved.State = window.WindowState == WindowState.Minimized ? WindowState.Normal : window.WindowState;
    }
}
