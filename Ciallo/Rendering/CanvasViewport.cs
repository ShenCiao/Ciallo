using Avalonia;
using Ciallo.Data;
using Frent.Components;
using R3;

namespace Ciallo.Rendering;

internal enum ViewportUpdate { Manual, Always }

// The scene and its views are borrowed. A viewport owns only its camera, playback and last image.
internal sealed class CanvasViewport : IDisposable, IDestroyable
{
    private static int _nextId;
    private readonly int _viewportId = Interlocked.Increment(ref _nextId);
    internal string Purpose { get; init; } = "Offscreen";
    internal Diagnostics.RenderOrigin Origin => new(Scene.SceneId, _viewportId, Purpose);
    internal void TraceCurrentPublication()
    {
        // Report the already visible baseline; do not flush pending scene changes to generate a diagnostic event.
        _live.Presentation?.Origin.Trace("CurrentPublication", _live.Presentation.Frames, Size.Width, Size.Height);
    }
    private long _published;
    public CanvasScene Scene { get; }
    private readonly SharedGraphicsDevice? _device;
    private readonly ReactiveProperty<ImageTexture?> _texture = new();
    // Only the live publication is shared with the window thread. A read can be newer or older
    // than it (including different geometry/onion plans) without replacing its GPU state.
    private struct ResolvedView
    {
        public CanvasPresentation? Presentation;
        public CanvasSceneVersion? Geometry, Content;
        public OnionSkin? Onion;
    }
    private ResolvedView _live, _explicitRead;
    internal event Action? Changed;
    public CanvasViewport(CanvasScene scene) : this(scene, null) { }
    internal CanvasViewport(CanvasScene scene, SharedGraphicsDevice? device)
    {
        Scene = scene; _device = device;
        scene.Changed += SceneChanged;
    }
    public ReadOnlyReactiveProperty<ImageTexture?> Texture => _texture;
    public PixelSize Size { get; set { if (field != value) { field = value; OnChange(); } } }
    public CanvasCamera Camera { get; set { if (field != value) { field = value; OnChange(); } } } = new(default, 1);
    public int? Frame { get; set { if (field != value) { field = value; OnChange(); } } }
    public float? Seconds { get; set { if (field != value) { field = value; OnChange(); } } }
    public OnionSkin? OnionSkin { get; set { if (field != value) { field = value; OnChange(); } } }
    public ViewportUpdate Update { get; set { if (field != value) { field = value; OnChange(); } } }
    private void SceneChanged()
    {
        if (Update == ViewportUpdate.Always) Resolve(Scene.Published, ref _live);
        OnChange();
    }
    private void OnChange() => Changed?.Invoke();

    internal CanvasPresentation Presentation => Resolve(Scene.Read(), ref _explicitRead);

    private CanvasPresentation Resolve(SceneSample scene, ref ResolvedView view)
    {
        int frame = Frame ?? scene.Frame;
        if (view.Geometry != scene.Content || view.Onion != OnionSkin ||
            (scene.Content.Inserts != null && view.Content!.Playback.Frame != frame))
        {
            view.Geometry = scene.Content; view.Onion = OnionSkin;
            view.Content = OnionSkin == null && (scene.Content.Inserts == null || scene.Content.Playback.Frame == frame)
                ? scene.Content : scene.Content.ForView(OnionSkin, frame);
        }
        ref var presentation = ref view.Presentation;
        if (presentation == null || presentation.Content != view.Content || presentation.Overlay != scene.Foreground || presentation.Underlay != scene.Underlay)
            presentation = new(view.Content!, scene.Foreground, scene.Underlay) { Origin = Origin };
        presentation.Publish(frame, scene.ContentFrame, scene.FrontFrame, scene.BackFrame, scene.Inserts);
        presentation.Origin.TraceOnce("Published", presentation.Frames, Size.Width, Size.Height, ref _published);
        return presentation;
    }
    internal CanvasSubmission Submission => new(Resolve(Scene.Published, ref _live), Camera, Size, Seconds);
    internal CanvasSubmission Snapshot(Dictionary<CanvasSceneVersion, CanvasSceneVersion>? copies = null) =>
        new(Presentation.Freeze(_device != null, copies), Camera, Size, Seconds ?? CanvasShaderSettings.Time);
    public ImageTexture Render()
    {
        var image = new ImageTexture(Snapshot(), _device);
        _texture.Value = image;
        return image;
    }
    public void Dispose() { Scene.Changed -= SceneChanged; Changed = null; _texture.Dispose(); }
    void IDestroyable.Destroy() => Dispose();
}
