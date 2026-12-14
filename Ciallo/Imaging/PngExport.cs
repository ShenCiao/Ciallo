using System.Diagnostics;
using System.Numerics;
using Ciallo.Data;
using Ciallo.Rendering;
using Frent;

namespace Ciallo.Imaging;

internal sealed record PngExport(string Output, int Width, int Height, int First, int Count, float FrameRate, bool Sequence)
{
    public Vector4? Background { get; init; }
    public string Prefix { get; init; } = "frame_";
    public string Suffix { get; init; } = "";
    public int StartNumber { get; init; }
    private string PathAt(int i) => Sequence ? Path.Combine(Output, $"{Prefix}{StartNumber + i:D4}{Suffix}.png") : Output;

    internal static PngExport For(Entity doc, string output, int width, int height, bool sequence, int? selected = null)
    {
        var timeline = doc.Get<TimelineSetting>();
        int first = sequence ? timeline.PlaybackStart.Value : selected ?? doc.Get<SelectionManager>().CurrentFrame.Value;
        return new(output, width, height, first, sequence ? timeline.PlaybackEnd.Value - first : 1, timeline.FrameRate.Value, sequence);
    }

    internal CanvasViewport SetUp(Entity doc, CanvasScene scene, SharedGraphicsDevice? device = null)
    {
        var bounds = doc.Get<DocumentSetting>().ArtboardBounds.Value;
        scene.Add(doc.Get<DocumentView>());
        if (Background is { } color)
            scene.Add(new ColorRectView { Min = bounds.Min, Max = bounds.Max, Color = color }, ScenePosition.Bottom);
        return new(scene, device) { Purpose = "Export", Size = new(Width, Height), Camera = CanvasCamera.Fit(bounds.Size, new(Width, Height)) with { Center = bounds.Center },
            Frame = First, Seconds = First / FrameRate };
    }
    internal IEnumerable<CanvasSubmission> Frames(CanvasViewport viewport)
    {
        var versions = new Dictionary<CanvasSceneVersion, CanvasSceneVersion>();
        for (int i = 0; i < Count; i++)
        {
            viewport.Frame = First + i; viewport.Seconds = (First + i) / FrameRate;
            yield return viewport.Snapshot(versions);
        }
    }
    // Freeze all exposures on the editor thread. The worker sees only frozen submissions, never the live world.
    internal async Task SaveAsync(Entity doc, IProgress<double> progress)
    {
        using var log = StartExport();
        try
        {
            await FreezeAndWrite(doc, progress);
            log.Complete();
        }
        catch (Exception error) { log.Fail(error); throw; }
    }
    private Task FreezeAndWrite(Entity doc, IProgress<double> progress)
    {
        using var scene = new CanvasScene(); using var viewport = SetUp(doc, scene);
        var plan = PngTilePlan.For(viewport.Size, viewport.Presentation);
        var frames = Frames(viewport).ToArray();
        return Task.Run(() => Write(frames, GraphicsBackend.Device.GetAwaiter().GetResult(), plan, progress));
    }
    internal Diagnostics.AppLog.OperationLog StartExport() => new(Sequence ? "Export.Sequence" : "Export.PNG",
        Serilog.Log.ForContext("Width", Width).ForContext("Height", Height).ForContext("FirstFrame", First).ForContext("FrameCount", Count));

    internal void Write(IEnumerable<CanvasSubmission> frames, SharedGraphicsDevice device, PngTilePlan plan, IProgress<double>? progress = null)
    {
        Serilog.Log.Information("ExportWriting {Backend} {TileSize}", device.Api, plan.Tile);
        if (Sequence) Directory.CreateDirectory(Output);
        for (int i = 0; i < Count; i++)
            if (File.Exists(PathAt(i))) throw new IOException($"Output already exists: {PathAt(i)}");
        int tw = plan.Tile.Width, th = plan.Tile.Height;
        using var output = device.CreateReadback(tw, th);
        var tile = new byte[tw * th * 4];
        var band = new byte[plan.BandBytes];
        var timer = Stopwatch.StartNew();
        int index = 0;
        foreach (var frame in frames)
        {
            using var exposure = Serilog.Context.LogContext.PushProperty("TimelineFrame", First + index);
            string path = PathAt(index), staging = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            long work = 0;
            // Count actual pixels rendered and fed to the encoder, not padded pixels in the last tile.
            void Advance(long pixels)
            {
                work += pixels;
                if (progress == null || timer.ElapsedMilliseconds < 80 || work == 2L * Width * Height) return;
                progress.Report((index + work / (2d * Width * Height)) / Count);
                timer.Restart();
            }
            try
            {
                using (var file = File.Open(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var png = new PngScanlineWriter(file, Width, Height))
                {
                    for (int y = 0; y < Height;)
                    {
                        int rows = Math.Min(th, Height - y);
                        for (int x = 0; x < Width;)
                        {
                            int cols = Math.Min(tw, Width - x);
                            // Always submit the full draw plan, even for a single export tile. We aim to render a typical
                            // 4K canvas in tens of milliseconds; CPU PNG encoding usually takes an order of magnitude longer.
                            // Do not cull draws per tile.
                            output.Read(plan.At(frame, x, y), tile);
                            Advance((long)rows * cols);
                            for (int r = 0; r < rows; r++)
                            {
                                var pixels = tile.AsSpan(r * tw * 4, cols * 4);
                                if (band.Length != 0) pixels.CopyTo(band.AsSpan((r * Width + x) * 4));
                                else { png.WritePixels(pixels, x == 0); Advance(cols); }
                            }
                            x += cols;
                        }
                        if (band.Length != 0)
                            for (int r = 0; r < rows; r++)
                            {
                                png.WritePixels(band.AsSpan(r * Width * 4, Width * 4), true);
                                Advance(Width);
                            }
                        y += rows;
                    }
                    png.Finish();
                }
                File.Move(staging, path); // Publish only a complete PNG; never overwrite an existing frame.
            }
            finally { File.Delete(staging); }
            index++;
        }
        progress?.Report(1);
    }
}
