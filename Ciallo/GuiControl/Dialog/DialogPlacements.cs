using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace Ciallo.GuiControl;

internal enum DialogKind
{
    BrushLibrary, BrushLibraryWithDocument, BrushEditor, Shortcuts, PenPressure, ExportImage, ExportSequence
}

internal readonly record struct DialogOrigin(Screen Screen, Point Offset)
{
    internal PixelPoint Fit(Size frame) => Fit(Offset, Screen.WorkingArea, Screen.Scaling, frame);

    internal static PixelPoint Fit(Point offset, PixelRect area, double scaling, Size frame)
    {
        var pixels = PixelSize.FromSize(frame, scaling);
        int x = (int)Math.Round(offset.X * scaling), y = (int)Math.Round(offset.Y * scaling);
        return new(area.X + Math.Clamp(x, 0, Math.Max(0, area.Width - pixels.Width)),
                   area.Y + Math.Clamp(y, 0, Math.Max(0, area.Height - pixels.Height)));
    }
}

internal sealed class DialogPlacements
{
    private readonly Dictionary<DialogKind, DialogOrigin> _origins = [];
    private readonly Dictionary<DialogKind, Size> _sizes = [];

    // Both library layouts share a location but have independent content sizes.
    private static DialogKind LocationKey(DialogKind kind) => kind == DialogKind.BrushLibraryWithDocument ? DialogKind.BrushLibrary : kind;

    internal (DialogOrigin? Origin, Size? Size) Recall(DialogKind kind, IReadOnlyList<Screen> screens)
    {
        var current = _origins.TryGetValue(LocationKey(kind), out var saved) ? screens.FirstOrDefault(s => s == saved.Screen) : null;
        return (current != null ? saved with { Screen = current } : null, _sizes.TryGetValue(kind, out var size) ? size : null);
    }

    internal IDisposable RestoreAndTrack(Window dialog, DialogKind kind, DialogOrigin? origin, double contentScale)
    {
        if (origin is { } saved)
        {
            // Manual startup uses Position to choose the DPI before Avalonia measures the contents.
            dialog.WindowStartupLocation = WindowStartupLocation.Manual;
            var chrome = (dialog.FrameSize ?? dialog.ClientSize) - dialog.ClientSize;
            var initial = new Size(double.IsNaN(dialog.Width) ? 1 : dialog.Width, double.IsNaN(dialog.Height) ? 1 : dialog.Height);
            dialog.Position = saved.Fit(initial + chrome);
            dialog.Opened += FitAfterLayout;
            void FitAfterLayout(object? sender, EventArgs e)
            {
                dialog.Opened -= FitAfterLayout;
                // Auto-sized content and native decorations now have their actual dimensions.
                var final = saved.Fit(dialog.FrameSize ?? dialog.ClientSize);
                if (dialog.Position != final) dialog.Position = final;
            }
        }
        return NormalWindowBounds.Track(dialog, (position, size) =>
        {
            if (dialog.Screens.ScreenFromWindow(dialog) is not { } screen) return;
            _origins[LocationKey(kind)] = new(screen, (position - screen.WorkingArea.Position).ToPoint(screen.Scaling));
            if (dialog.CanResize) _sizes[kind] = size / contentScale;
        });
    }
}
