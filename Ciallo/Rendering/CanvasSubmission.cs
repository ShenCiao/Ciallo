using Avalonia;

namespace Ciallo.Rendering;

// Windows follow the live presentation; a texture holds the publication current at Render().
internal sealed record CanvasSubmission(CanvasPresentation Scene, CanvasCamera Camera, PixelSize Size, float? Seconds = null)
{
    internal T OnDevice<T>(SharedGraphicsDevice gpu, Func<T> draw)
    {
        try
        {
            Scene.Retain(gpu, null);
            try { return draw(); }
            finally { Scene.Release(); }
        }
        catch (Exception error) { Scene.Origin.Failed(error, "Texture.Capture", Scene.Frames, Size); throw; }
    }
}
