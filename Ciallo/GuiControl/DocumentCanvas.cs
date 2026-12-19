using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.Rendering;
using Ciallo.Tool;
using Frent;
using R3;

namespace Ciallo.GuiControl;

internal sealed partial class DocumentCanvas : CanvasHost, IDisposable
{
    internal CanvasScene Scene { get; } = new();
    internal CanvasBackgroundView BackgroundView { get; } = new();
    internal Entity Document { get; }
    internal ViewportPicking Picking { get; }
    private readonly CompositeDisposable _lifetime = new();
    private IDisposable? _inputBinding;
    private NaturalCubicSpline _pressure = null!;
    private Window? _inputWindow;
    private IPointer? _panPointer, _toolPointer;
    private Vector2 _dragPoint;
    private bool _userCamera;
    internal CanvasCamera Camera => Viewport!.Camera;
    internal event Action? ViewChanged;
    internal Vector2 ViewSize => new(Viewport!.Size.Width, Viewport.Size.Height);

    public DocumentCanvas(Entity document)
    {
        Document = document;
        var settings = document.Get<DocumentSetting>();
        Scene.Add(BackgroundView.AddTo(_lifetime)); Scene.Add(document.Get<DocumentView>());
        Viewport = new(Scene) { Purpose = "Editor", Update = ViewportUpdate.Always };
        settings.ArtboardBounds.Subscribe(bounds => BackgroundView.Bounds = bounds).AddTo(_lifetime);
        settings.BackgroundColor.Subscribe(color => BackgroundView.PaperColor = color).AddTo(_lifetime);
        var timeline = document.Get<TimelineSetting>();
        void UpdateOnion() => Viewport.OnionSkin = ReadOnionSkin(document);
        timeline.OnionSkinEnabled.Subscribe(_ => UpdateOnion()).AddTo(_lifetime);
        timeline.OnionSkinOffsets.Skip(1).Subscribe(_ => UpdateOnion()).AddTo(_lifetime);
        var selection = document.Get<SelectionManager>();
        void UpdateContent()
        {
            Scene.ContentRoot = selection.Solo.Value && !selection.IsPlayingOrScrubbing.Value
                ? selection.PrimaryLayer : Entity.Null;
            UpdateOnion();
        }
        selection.LayerScopeChanged += UpdateContent;
        Disposable.Create(() => selection.LayerScopeChanged -= UpdateContent).AddTo(_lifetime);
        selection.Solo.Subscribe(_ => UpdateContent()).AddTo(_lifetime);
        // Reparenting can change the active track without changing the selected entity.
        document.Get<CommandManager>().VersionChanged.Subscribe(_ =>
        {
            if (timeline.OnionSkinEnabled.Value && selection.PrimaryLayer.Track() != (Viewport.OnionSkin?.Track ?? Entity.Null))
                UpdateOnion();
        }).AddTo(_lifetime);
        Picking = new(() => Camera.Zoom);
        AppPreference.PenPressureRemapCurve.Subscribe(points => _pressure = new(points)).AddTo(_lifetime);
        var layers = new LayerActions(document);
        ExternalFileDrop.Attach(this, (files, e) =>
        {
            if (!files.Images || layers.SelectedImageSlot() is not { } slot) return null;
            var center = Camera.ToDocument(ViewportPixel(e.GetPosition(this)), ViewSize);
            return () => layers.ImportImages((Window)TopLevel.GetTopLevel(this)!, files.Files, slot, center);
        });
        Focusable = true; ClipToBounds = true;
    }
    internal static OnionSkin? ReadOnionSkin(Entity document)
    {
        var timeline = document.Get<TimelineSetting>();
        if (!timeline.OnionSkinEnabled.Value) return null;
        var track = document.Get<SelectionManager>().PrimaryLayer.Track();
        return track.IsNull ? null : new(track, timeline.OnionSkinOffsets.Value,
            LayerAppearance.Silhouette(0, 0, 255, .4f), LayerAppearance.Silhouette(255, 0, 0, .4f));
    }

    protected override void OnViewportResized()
    {
        StopCameraTransition();
        var size = ViewSize;
        if (!_userCamera && size.X > 0 && size.Y > 0)
        {
            var camera = Camera;
            var (right, down) = camera.Basis;
            var bounds = Document.Get<DocumentSetting>().ArtboardBounds.Value;
            var paper = bounds.Size;
            var extent = new Vector2(Vector2.Dot(Vector2.Abs(right), paper), Vector2.Dot(Vector2.Abs(down), paper));
            Viewport!.Camera = camera with { Center = bounds.Center, Zoom = CanvasCamera.Fit(extent, size).Zoom };
        }
        ViewChanged?.Invoke();
        RefreshPointer();
    }
    private void RefreshPointer()
    {
        if (ToolRouter.CurrentCanvas == this && ViewSize.X > 0 && ViewSize.Y > 0)
        {
            var pixel = _panPointer != null ? _dragPoint : InteractionManager.LatestCursor.Pixel;
            InteractionManager.RefreshViewport(pixel, Camera.ToDocument(pixel, ViewSize));
        }
    }
    internal void SetCamera(CanvasCamera? camera)
    {
        StopCameraTransition();
        if (camera is { } value) ApplyCamera(value);
        else { _userCamera = false; OnViewportResized(); }
    }
    private void ApplyCamera(CanvasCamera camera)
    {
        _userCamera = true;
        Viewport!.Camera = camera;
        ViewChanged?.Invoke();
        RefreshPointer();
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _inputBinding = ToolRouter.Attach(this);
        InteractionManager.StateChanged += ToolChanged;
        ToolChanged();
        _inputWindow = TopLevel.GetTopLevel(this) as Window;
        if (_inputWindow != null)
        {
            _inputWindow.Deactivated += Deactivated;
            _inputWindow.AddHandler(KeyDownEvent, PanKeyChanged, RoutingStrategies.Tunnel, true);
            _inputWindow.AddHandler(KeyUpEvent, PanKeyChanged, RoutingStrategies.Tunnel, true);
        }
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    { DisconnectInput(); base.OnDetachedFromVisualTree(e); }
    private void DisconnectInput()
    {
        StopCameraTransition();
        _panPointer?.Capture(null);
        if (_inputWindow != null)
        {
            _inputWindow.Deactivated -= Deactivated;
            _inputWindow.RemoveHandler(KeyDownEvent, PanKeyChanged);
            _inputWindow.RemoveHandler(KeyUpEvent, PanKeyChanged);
        }
        _inputWindow = null;
        _inputBinding?.Dispose(); _inputBinding = null;
        InteractionManager.StateChanged -= ToolChanged;
        if (_toolPointer != null) ReleaseToolCapture();
    }
    public void Dispose()
    {
        DisconnectInput();
        var viewport = Viewport!; Viewport = null;
        _lifetime.Dispose(); viewport.Dispose(); Scene.Dispose();
    }
}
