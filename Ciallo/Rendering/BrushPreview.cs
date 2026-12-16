using System.Numerics;
using Avalonia;
using Ciallo.Data;
using Frent.Components;
using R3;

namespace Ciallo.Rendering;

// One scene and one cached image per brush. SampleFrame is in scene coordinates;
// changing display density must not change the stroke's path, pressure or framing.
internal sealed class BrushPreview : IDestroyable
{
    private readonly CanvasViewport _viewport;
    private readonly PixelSize _aspect;
    private readonly Subject<Unit> _invalidated = new();
    private bool _dirty = true;

    public CanvasScene Scene => _viewport.Scene;
    public Size SampleFrame { get; }
    public Observable<Unit> Invalidated => _invalidated;

    public BrushPreview(CanvasScene scene, PixelSize frame)
    {
        _viewport = new(scene) { Purpose = "BrushThumbnail" };
        SampleFrame = new(frame.Width, frame.Height);
        // Whole multiples keep both edges on texel boundaries, including at fractional DPI.
        int divisor = (int)BigInteger.GreatestCommonDivisor(frame.Width, frame.Height);
        _aspect = new(frame.Width / divisor, frame.Height / divisor);
        scene.Changed += Invalidate;
    }

    private void Invalidate()
    {
        _dirty = true;
        _invalidated.OnNext(Unit.Default);
    }

    public ImageTexture ImageForWidth(double pixelWidth)
    {
        // A smaller consumer must not downsample the shared preview requested by another window.
        if (pixelWidth > _viewport.Size.Width)
        {
            int units = (int)Math.Ceiling(pixelWidth / _aspect.Width);
            _viewport.Size = new(_aspect.Width * units, _aspect.Height * units);
            _viewport.Camera = new(default, (float)(_viewport.Size.Width / SampleFrame.Width));
            _dirty = true;
        }
        if (!_dirty) return _viewport.Texture.CurrentValue!;
        _dirty = false;
        return _viewport.Render();
    }

    void IDestroyable.Destroy()
    {
        Scene.Changed -= Invalidate;
        _invalidated.Dispose();
        _viewport.Dispose();
    }
}
