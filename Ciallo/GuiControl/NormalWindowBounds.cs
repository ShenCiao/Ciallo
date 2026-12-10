using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using R3;

namespace Ciallo.GuiControl;

internal static class NormalWindowBounds
{
    internal static IDisposable Track(Window window, Action<PixelPoint, Size> remember)
    {
        bool tracking = true;
        void Capture()
        {
            if (tracking && window.IsVisible && window.WindowState == WindowState.Normal)
                remember(window.Position, window.ClientSize);
        }

        // Win32 sends move/resize before the corresponding maximize/minimize state change.
        bool scheduled = false;
        void AfterWindowChange()
        {
            if (scheduled) return;
            scheduled = true;
            Dispatcher.UIThread.Post(() => { scheduled = false; Capture(); }, DispatcherPriority.Background);
        }
        void OnCapture(object? sender, EventArgs e) => Capture();
        void OnChange(object? sender, EventArgs e) => AfterWindowChange();
        window.Opened += OnCapture;
        window.PositionChanged += OnChange;
        window.Resized += OnChange;
        window.Closing += OnCapture;
        return Disposable.Create(() =>
        {
            tracking = false;
            window.Opened -= OnCapture;
            window.PositionChanged -= OnChange;
            window.Resized -= OnChange;
            window.Closing -= OnCapture;
        });
    }
}
