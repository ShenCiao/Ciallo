using System.Runtime.Versioning;

namespace Ciallo.Rendering.Metal;

[SupportedOSPlatform("macos")]
internal sealed unsafe class MetalFrameReadback(MetalGraphicsDevice gpu, int width, int height) : FrameReadback(gpu)
{
    private readonly MetalCanvasTexture _renderer = new(gpu, width, height);
    private readonly nint _surface = MetalPaint.paintSurface(gpu.DeviceHandle, width, height) is var s && s != 0 ? s : throw new OutOfMemoryException("Metal export surface");
    protected override void Render(CanvasSubmission frame, Span<byte> rgba)
    {
        _renderer.RenderTo(_surface, frame, readback: true);
        fixed (byte* p = rgba) if (MetalPaint.paintCopyReadback(_surface, p, out var error) == 0) throw MetalPaint.Failure("Metal export readback", error);
    }
    protected override void ReleaseOutput() { _renderer.Dispose(); MetalPaint.paintRelease(_surface); }
}
