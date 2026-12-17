using Vector2 = System.Numerics.Vector2;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ciallo.Data;
using Ciallo.Widget;
using Ciallo.Rendering;
using R3;

namespace Ciallo.GuiControl;

// Only this visual owns the manual viewport. Nothing on the camera/guide path invalidates it.
internal sealed class NavigatorThumbnail : Control, IDisposable
{
    private readonly CanvasScene _scene = new();
    private readonly ColorRectView _paper = new();
    private readonly CanvasViewport _viewport;
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly IDisposable _history;
    private readonly Action _layoutChanged;
    private TopLevel? _root;
    private bool _dirty = true, _inViewport;
    private PixelSize _wanted;
    private (Size Bounds, Vector Scale, Vector2 Paper)? _layout;
    internal Vector2 DocumentSize => _paper.Max - _paper.Min;
    internal Vector2 DocumentCenter => (_paper.Min + _paper.Max) / 2;
    internal ImageTexture? Image => _viewport.Texture.CurrentValue;
    internal Vector Scale { get; private set; } = new(1, 1);

    public NavigatorThumbnail(DocumentCanvas canvas, Action layoutChanged)
    {
        _layoutChanged = layoutChanged; IsHitTestVisible = false;
        var doc = canvas.Document;
        var settings = doc.Get<DocumentSetting>(); var playhead = doc.Get<SelectionManager>().CurrentFrame;
        _scene.Add(_paper); _scene.Add(doc.Get<DocumentView>());
        _viewport = new(_scene) { Purpose = "Navigator", Update = ViewportUpdate.Manual };
        _settle.Tick += (_, _) => { _settle.Stop(); if (CanCapture) Capture(); };
        LayoutUpdated += (_, _) => RefreshMetrics();
        EffectiveViewportChanged += (_, e) =>
        {
            _inViewport = e.EffectiveViewport.Intersects(new Rect(Bounds.Size));
            RefreshMetrics();
        };
        void ReadVersion()
        {
            var bounds = settings.ArtboardBounds.Value;
            bool resized = bounds.Min != _paper.Min || bounds.Max != _paper.Max;
            (_paper.Min, _paper.Max) = (bounds.Min, bounds.Max);
            _paper.Color = settings.BackgroundColor.Value;
            _viewport.Frame = playhead.Value;
            _dirty = true;
            if (resized || _layout == null) RefreshMetrics();
            else if (CanCapture) Capture();
        }
        ReadVersion();
        _history = doc.Get<CommandManager>().VersionChanged.Subscribe(_ => ReadVersion());
    }

    internal static PixelSize FitPixels(Vector2 document, Size available)
    {
        double scale = Math.Min(Math.Min(available.Width / document.X, available.Height / document.Y),
            4096d / Math.Max(document.X, document.Y));
        return new(Math.Max(1, (int)Math.Round(document.X * scale)), Math.Max(1, (int)Math.Round(document.Y * scale)));
    }

    private bool CanCapture => _root != null && _inViewport && IsEffectivelyVisible && Bounds.Width > 0 && Bounds.Height > 0;
    private void RefreshMetrics()
    {
        if (!CanCapture) { _layout = null; _settle.Stop(); return; }
        var transform = this.TransformToVisual(_root!)!.Value;
        Scale = new Vector(transform.M11, transform.M22) * _root!.RenderScaling;
        var layout = (Bounds.Size, Scale, DocumentSize);
        if (layout == _layout && !_dirty) return;
        _layout = layout;
        var wanted = FitPixels(DocumentSize, new Size(Bounds.Width * Scale.X, Bounds.Height * Scale.Y));
        bool changed = wanted != _wanted;
        _wanted = wanted;
        if (_dirty) Capture();
        else if (wanted == _viewport.Size) _settle.Stop();
        else if (changed || !_settle.IsEnabled) { _settle.Stop(); _settle.Start(); }
        _layoutChanged();
    }
    private void Capture()
    {
        _settle.Stop(); _viewport.Size = _wanted;
        _viewport.Camera = CanvasCamera.Fit(DocumentSize, new(_wanted.Width, _wanted.Height)) with { Center = DocumentCenter };
        _viewport.Render(); _dirty = false;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (Image is not { } image) return;
        var size = new Vector2((float)Bounds.Width, (float)Bounds.Height);
        var fit = CanvasCamera.Fit(DocumentSize, size).Zoom;
        var paper = new Rect(Bounds.Size).CenterRect(new Rect(0, 0, DocumentSize.X * fit, DocumentSize.Y * fit));
        if (_paper.Color.W < 1) TransparencyGrid.Fill(context, TransparencyGrid.Thumbnail, paper);
        var source = new Rect(image.Size).CenterRect(new Rect(0, 0, DocumentSize.X * _viewport.Camera.Zoom, DocumentSize.Y * _viewport.Camera.Zoom));
        context.DrawImage(image, source, paper);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _root = TopLevel.GetTopLevel(this)!;
        _root.ScalingChanged += ScalingChanged;
    }
    private void ScalingChanged(object? sender, EventArgs e) => RefreshMetrics();
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _root!.ScalingChanged -= ScalingChanged; _root = null; _layout = null; _inViewport = false; _settle.Stop();
        base.OnDetachedFromVisualTree(e);
    }
    public void Dispose()
    {
        _history.Dispose(); _settle.Stop();
        _viewport.Dispose(); _scene.Dispose(); _paper.Dispose();
    }
}
