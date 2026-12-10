using Ciallo.Localization;
using System.ComponentModel;
using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Ciallo.Widget;

internal static class ScreenColorSampler
{
    internal static Task<Vector4?> Pick(Control picker, Action<Vector4> preview)
    {
        if (OperatingSystem.IsMacOS())
            return MacPick();
        if (OperatingSystem.IsWindows())
            return WindowsPick(preview);
        var handle = TopLevel.GetTopLevel(picker)!.TryGetPlatformHandle();
        return PortalColorSampler.Pick(
            handle?.HandleDescriptor == "XID" ? $"x11:{handle.Handle:x}" : ""
        );
    }

    private delegate void SampleCallback(int selected, float r, float g, float b);

    [DllImport("CialloPaint")]
    private static extern void cialloSampleScreenColor(SampleCallback callback);

    private static async Task<Vector4?> MacPick()
    {
        var result = new TaskCompletionSource<Vector4?>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        SampleCallback callback = (selected, r, g, b) =>
            result.SetResult(selected != 0 ? new(r, g, b, 1) : null);
        cialloSampleScreenColor(callback);
        var value = await result.Task;
        GC.KeepAlive(callback);
        return value;
    }

    private static async Task<Vector4?> WindowsPick(Action<Vector4> preview)
    {
        // The opening button releases native mouse capture after its Click handler returns.
        await Dispatcher.Yield();
        const int side = 17, zoomSide = side * 3, chipHeight = 15, inset = 2, cursorGap = 12;
        const int width = zoomSide + 2 * inset, height = zoomSide + chipHeight + 2 * inset;
        using var capture = new CaptureTile(side);
        using var zoom = new WriteableBitmap(
            new(side, side),
            new(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Opaque
        );
        var image = new Image
        {
            Source = zoom,
            Stretch = Stretch.Fill,
        };
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
        var chip = new ColorSample();
        var border = new Border
        {
            Child = new StackPanel { Children = { image, chip } },
        };
        var window = new Window
        {
            Title = Localizer.Current["Pick screen color"],
            WindowDecorations = WindowDecorations.None,
            CanResize = false,
            ShowInTaskbar = false,
            Topmost = true,
            Cursor = new(StandardCursorType.Cross),
            Content = border,
        };
        var result = new TaskCompletionSource<System.Drawing.Point?>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        void Preview()
        {
            GetPhysicalCursorPos(out var point);
            var color = capture.Read(point.X, point.Y, zoom);
            Place(point);
            image.InvalidateVisual();
            chip.Show(color);
            preview(color);
        }
        void Place(System.Drawing.Point point)
        {
            var screen = window.Screens.ScreenFromPoint(new(point.X, point.Y))!;
            var scale = screen.Scaling;
            window.Width = width / scale;
            window.Height = height / scale;
            image.Height = zoomSide / scale;
            chip.Height = chipHeight / scale;
            border.Padding = new(inset / scale);
            var area = screen.WorkingArea;
            static int Beside(int cursor, int length, int start, int end) => Math.Clamp(
                cursor + cursorGap + length <= end ? cursor + cursorGap : cursor - cursorGap - length,
                start, Math.Max(start, end - length));
            window.Position = new(Beside(point.X, width, area.X, area.Right), Beside(point.Y, height, area.Y, area.Bottom));
        }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(32) };
        timer.Tick += (_, _) =>
        {
            try
            {
                Preview();
            }
            catch (Win32Exception error)
            {
                result.TrySetException(error);
            }
        };
        // The magnifier stays beside the cursor: captured clicks are outside Avalonia's hit-test area.
        nint OnMessage(nint hwnd, uint message, nint wParam, nint lParam, ref bool handled)
        {
            const uint leftDown = 0x0201, rightDown = 0x0204, captureChanged = 0x0215;
            if (message == leftDown)
            {
                var point = new System.Drawing.Point((short)lParam, (short)(lParam >> 16));
                if (ClientToScreen(hwnd, ref point))
                    result.TrySetResult(point);
                else
                    result.TrySetException(new Win32Exception());
                handled = true;
            }
            else if (message == rightDown || message == captureChanged)
            {
                result.TrySetResult(null);
                handled = message == rightDown;
            }
            return 0;
        }
        Win32Properties.AddWndProcHookCallback(window, OnMessage);
        window.Closed += (_, _) => result.TrySetResult(null);
        window.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                result.TrySetResult(null);
                e.Handled = true;
            }
        };
        window.Deactivated += (_, _) => result.TrySetResult(null);
        GetPhysicalCursorPos(out var cursor);
        Place(cursor);
        window.Show();
        var handle = window.TryGetPlatformHandle()!.Handle;
        SetCapture(handle);
        try
        {
            Preview();
            timer.Start();
            return await result.Task is { } point ? capture.Read(point.X, point.Y, zoom) : null;
        }
        finally
        {
            timer.Stop();
            if (GetCapture() == handle)
                ReleaseCapture();
            if (window.IsVisible)
                window.Close();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public int Size,
            Width,
            Height;
        public ushort Planes,
            Bits;
        public uint Compression,
            ImageSize;
        public int XRes,
            YRes;
        public uint Used,
            Important;
    }

    private sealed class CaptureTile : IDisposable
    {
        private readonly nint _desktop,
            _memory,
            _bitmap,
            _previous,
            _bits;
        private readonly int _size;

        public CaptureTile(int size)
        {
            _size = size;
            _desktop = GetDC(0);
            _memory = CreateCompatibleDC(_desktop);
            var info = new BitmapHeader
            {
                Size = 40,
                Width = size,
                Height = -size,
                Planes = 1,
                Bits = 32,
            };
            _bitmap = CreateDIBSection(_desktop, ref info, 0, out _bits, 0, 0);
            if (_bitmap == 0)
            {
                DeleteDC(_memory);
                ReleaseDC(0, _desktop);
                throw new Win32Exception();
            }
            _previous = SelectObject(_memory, _bitmap);
        }

        public unsafe Vector4 Read(int x, int y, WriteableBitmap zoom)
        {
            if (
                !BitBlt(
                    _memory,
                    0,
                    0,
                    _size,
                    _size,
                    _desktop,
                    x - _size / 2,
                    y - _size / 2,
                    0x40CC0020
                )
            )
                throw new Win32Exception();
            GdiFlush();
            using var fb = zoom.Lock();
            for (int i = 0; i < _size; i++)
                Buffer.MemoryCopy(
                    (byte*)_bits + i * _size * 4,
                    (byte*)fb.Address + i * fb.RowBytes,
                    fb.RowBytes,
                    _size * 4
                );
            uint rgb = ((uint*)_bits)[_size * _size / 2];
            return new Vector4((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255, 255) / 255;
        }

        public void Dispose()
        {
            SelectObject(_memory, _previous);
            DeleteObject(_bitmap);
            DeleteDC(_memory);
            ReleaseDC(0, _desktop);
        }
    }

    [DllImport("user32")]
    private static extern bool GetPhysicalCursorPos(out System.Drawing.Point point);

    [DllImport("user32", SetLastError = true)]
    private static extern bool ClientToScreen(nint window, ref System.Drawing.Point point);

    [DllImport("user32")]
    private static extern nint SetCapture(nint window);

    [DllImport("user32")]
    private static extern nint GetCapture();

    [DllImport("user32")]
    private static extern bool ReleaseCapture();

    [DllImport("user32")]
    private static extern nint GetDC(nint window);

    [DllImport("user32")]
    private static extern int ReleaseDC(nint window, nint dc);

    [DllImport("gdi32")]
    private static extern nint CreateCompatibleDC(nint dc);

    [DllImport("gdi32", SetLastError = true)]
    private static extern nint CreateDIBSection(
        nint dc,
        ref BitmapHeader header,
        uint usage,
        out nint bits,
        nint section,
        uint offset
    );

    [DllImport("gdi32")]
    private static extern nint SelectObject(nint dc, nint obj);

    [DllImport("gdi32", SetLastError = true)]
    private static extern bool BitBlt(
        nint dest,
        int x,
        int y,
        int w,
        int h,
        nint source,
        int sx,
        int sy,
        uint op
    );

    [DllImport("gdi32")]
    private static extern bool GdiFlush();

    [DllImport("gdi32")]
    private static extern bool DeleteDC(nint dc);

    [DllImport("gdi32")]
    private static extern bool DeleteObject(nint obj);
}
