using Avalonia;
using Ciallo.Rendering;
using Serilog;

namespace Ciallo.Diagnostics;

// Captured with the presentation; a GPU thread never inspects the live editor document.
internal readonly record struct RenderOrigin(int SceneId, int ViewportId, string Purpose)
{
    internal void Trace(string stage, CanvasFrames frames, int width, int height)
    {
        if (AppLog.TraceView(ViewportId)) Write(stage, frames, width, height);
    }
    internal void TraceOnce(string stage, CanvasFrames frames, int width, int height, ref long last)
    {
        if (last == frames.Publication || !AppLog.TraceView(ViewportId)) return;
        last = frames.Publication;
        Write(stage, frames, width, height);
    }
    private void Write(string stage, CanvasFrames frames, int width, int height) =>
        AppLog.Render.Information("RenderStage {Stage} {SceneId} {ViewportId} {Purpose} {Publication} {Exposure} {Width} {Height}",
            stage, SceneId, ViewportId, Purpose, frames.Publication, frames.Exposure, width, height);

    internal void Failed(Exception error, string stage, CanvasFrames frames, PixelSize size) =>
        AppLog.Failed(error, Log.ForContext("SceneId", SceneId).ForContext("ViewportId", ViewportId)
            .ForContext("Purpose", Purpose).ForContext("LatestPublication", frames.Publication)
            .ForContext("Width", size.Width).ForContext("Height", size.Height), stage);
}
