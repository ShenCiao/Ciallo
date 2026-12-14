using System.Text.Json;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Threading;
using Ciallo.UserData;
using Dock.Model.Controls;
using Dock.Model.Core;

namespace Ciallo.GuiControl;

internal sealed class WorkspaceLayoutSession(string path)
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(750) };
    private DefaultDockLayout _host = null!;
    private DateTime? _changed;

    internal void Open(MainWindow editor)
    {
        var host = editor.DockHost;
        IRootDock? root = null;
        WorkspaceLayoutSnapshot? saved = null;
        try
        {
            saved = WorkspaceLayoutFile.Load(path);
            root = saved?.Read(host.Panels);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException
                                      or NotSupportedException or ArgumentException or FormatException or OverflowException)
        {
            Serilog.Log.Warning(ex, "WorkspaceLayoutLoadFailed {Path}", path);
        }
        if (root != null)
        {
            var windows = root.Windows!;
            // InitLayout presents *all* registered windows. Attach the main tree first, then initialize
            // each retained window, creating a native host only for the visible ones.
            host.Unmount();
            host.Mount(root);
            root.Windows = new AvaloniaList<IDockWindow>();
            host.Layout = root;
            for (int i = 0; i < windows.Count; i++)
            {
                var w = windows[i];
                root.Windows.Add(w);
                FitToScreen(w, editor);
                if (saved!.OpenWindows[i])
                {
                    host.DockFactory.InitDockWindow(w, root);
                    if (!editor.ShowActivated) MainWindow.DoNotActivate((Window)w.Host!);
                    w.Present(false);
                }
                else host.DockFactory.InitDockWindow(w, root, null);
            }
        }
        Track(host);
        _timer.Tick += Tick;
    }

    private static void FitToScreen(IDockWindow w, Window owner)
    {
        var position = new PixelPoint((int)w.X, (int)w.Y);
        var screen = owner.Screens.ScreenFromPoint(position) ?? owner.Screens.ScreenFromWindow(owner) ?? owner.Screens.Primary;
        if (screen == null) return;
        var area = screen.WorkingArea;
        var size = new Size(w.Width, w.Height).Constrain(area.Size.ToSize(screen.Scaling));
        var fit = DialogOrigin.Fit((position - area.Position).ToPoint(screen.Scaling), area, screen.Scaling, size);
        w.X = fit.X; w.Y = fit.Y; w.Width = size.Width; w.Height = size.Height;
        if (w.WindowState == DockWindowState.Minimized) w.WindowState = DockWindowState.Normal;
    }

    private void Track(DefaultDockLayout host)
    {
        _host = host;
        host.DockFactory.LayoutChanged = Changed;
    }

    internal void Reset(DefaultDockLayout host)
    {
        _host.DockFactory.LayoutChanged = null;
        Track(host);
        Changed();
        Flush();
    }

    private void Changed()
    {
        _changed = DateTime.UtcNow;
        _timer.Stop();
        _timer.Start();
    }

    private void Tick(object? sender, EventArgs e) => Flush();

    private void Flush()
    {
        _timer.Stop();
        if (_changed is not { } changed) return;
        var snapshot = WorkspaceLayout.Capture(_host.Root);
        _timer.Stop(); // Sampling native window bounds may have raised a change notification.
        try
        {
            WorkspaceLayoutFile.Save(path, snapshot, changed);
            _changed = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Serilog.Log.Warning(ex, "WorkspaceLayoutSaveFailed {Path}", path);
        }
    }

    internal void Close()
    {
        _host.DockFactory.LayoutChanged = null;
        Flush();
        _timer.Tick -= Tick;
    }
}
