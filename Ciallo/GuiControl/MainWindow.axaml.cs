using Ciallo.Data;
using Ciallo.Editor;
using Ciallo.Imaging;
using Ciallo.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using R3;
using System.Runtime.InteropServices;

namespace Ciallo.GuiControl;

public partial class MainWindow : Window
{
    internal Ciallo.Rendering.Vulkan.VulkanCanvasLoop? WindowPresenter { get; }
    internal Rendering.Dx11Editor? Dx11Presenter { get; }
    private enum CloseState { Idle, Pending, Approved }
    private CloseState _closeState;
    private readonly WorkspaceLayoutSession? _workspace;
    private readonly IDisposable _windowTitle;
    private readonly IDisposable _documentBinding;
    internal DefaultDockLayout DockHost => (DefaultDockLayout)DockSlot.Child!;

    internal void OpenDocument(string path, Window owner) => DockHost.Panels.OpenDocument(path, owner);

    internal async Task RequestOpenDocument(string path, Window owner)
    {
        var doc = Document;
        if (!doc.IsNull && string.Equals(doc.Get<DocumentSetting>().FilePath, Path.GetFullPath(path),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) return;
        if (await EditorShortcuts.CanReplace(owner, doc)) OpenDocument(path, owner);
    }

    private async Task NewFromImage(IStorageFile file)
    {
        ImportedImage image;
        try { image = await ImportedImage.Read(file, maxDimension: DocumentSetting.MaxReferenceDimension); }
        catch (InvalidDataException ex)
        {
            if (IsVisible) await ShortcutDialogs.Message(this, ex.Message);
            return;
        }
        if (!IsVisible || !Document.IsNull) return;
        AppDocumentManager.CreateFromImage(image);
        DockHost.Tool("Timeline").IsOpen = false;
    }

    internal void ResetLayout()
    {
        var panels = DockHost.Panels;
        DockHost.Unmount();
        var replacement = new DefaultDockLayout(panels);
        replacement.DockFactory.Editor = this;
        DockSlot.Child = replacement; // Detaching closes the old floating windows.
        BuildPanelMenu();
        _workspace?.Reset(replacement);
    }

    public MainWindow()
    {
        if (!Design.IsDesignMode && Rendering.GraphicsBackend.UseWindowsDx11)
            Dx11Presenter = Rendering.Dx11Editor.Attach(this, this.TryGetPlatformHandle()!.Handle);
        InitializeComponent();
        DockHost.DockFactory.Editor = this;
        _documentBinding = Design.IsDesignMode ? Disposable.Empty : AppDocumentManager.WorkingDocument.Subscribe(DockHost.Panels.ShowDocument);
        EditorShortcuts.Attach(this, this);
        BindEditorMenu();
        ExternalFileDrop.Attach(this, (files, _) =>
        {
            if (files.ProjectPath is { } path && EditorCommands[AppHotkeys.File.Open].CanExecute())
                return () => RequestOpenDocument(path, this);
            if (Document.IsNull && files.Images && files.Files is [var image]) return () => NewFromImage(image);
            return null;
        });
        _windowTitle = AppDocumentManager.WorkingDocument.Select(doc => doc.IsNull
            ? Observable.Return("Ciallo")
            : doc.Get<CommandManager>().DocumentModified.CombineLatest(doc.Get<DocumentSetting>().Name,
                (modified, name) => $"{(modified ? "(*)" : "")}{name} - Ciallo"))
            .Switch().Subscribe(title => Title = title);
    }

    internal MainWindow(Size? windowSize, bool noActivate, string? layoutPath) : this()
    {
        if (noActivate) DoNotActivate(this);
        if (layoutPath != null)
        {
            _workspace = new WorkspaceLayoutSession(layoutPath);
            Opened += (_, _) => { _workspace.Open(this); BuildPanelMenu(); };
        }
        MainWindowPlacement.Apply(this, AppPreference.MainWindow, windowSize);
    }

    internal static void DoNotActivate(Window window)
    {
        window.ShowActivated = false;
        if (!OperatingSystem.IsWindows()) return;
        Win32Properties.AddWndProcHookCallback(window, PlaceBehindOnShow);
        window.Opened += (_, _) => Win32Properties.RemoveWndProcHookCallback(window, PlaceBehindOnShow);
    }

    // Showing without activation can still raise a Win32 window over the one receiving input.
    private static unsafe nint PlaceBehindOnShow(nint hwnd, uint message, nint wParam, nint lParam, ref bool handled)
    {
        const uint wmWindowPosChanging = 0x0046, swpNoZOrder = 0x0004, swpNoActivate = 0x0010;
        if (message == wmWindowPosChanging)
        {
            var position = (WindowPos*)lParam;
            position->InsertAfter = 1; // HWND_BOTTOM
            position->Flags = (position->Flags & ~swpNoZOrder) | swpNoActivate;
        }
        return 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPos
    {
        public nint Window, InsertAfter;
        public int X, Y, Width, Height;
        public uint Flags;
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (_closeState != CloseState.Idle)
        {
            e.Cancel = _closeState == CloseState.Pending;
            return;
        }
        base.OnClosing(e);
        if (e.Cancel) return;

        _closeState = CloseState.Pending;
        var ready = PrepareToClose();
        if (ready.IsCompletedSuccessfully && ready.Result) return;
        e.Cancel = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
        {
            if (!await ready) { _closeState = CloseState.Idle; return; }
            _closeState = CloseState.Approved;
            Close();
        });
    }

    private async Task<bool> PrepareToClose()
    {
        if (!await EditorShortcuts.CanReplace(this, Document)) return false;
        _workspace?.Close();
        // Retire the main HWND swapchain only after the
        // user agrees to close, and keep pumping messages until teardown finishes.
        if (Dx11Presenter != null) await Dx11Presenter.Stop();
        if (WindowPresenter != null) await WindowPresenter.Stop();
        return true;
    }

    protected override void OnClosed(EventArgs e)
    {
        _windowTitle.Dispose();
        _documentBinding.Dispose();
        DockHost.Panels.Dispose();
        base.OnClosed(e);
    }
}
