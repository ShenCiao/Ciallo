using System.Buffers.Binary;
using System.Text.Json;
using Ciallo.Geometry;
using Ciallo.Data;
using Ciallo.Imaging;
using Ciallo.Prefab;
using Ciallo.Rendering;
using SkiaSharp;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class FrameExportTests
{
    [Fact]
    public void WebExportKeepsHiddenBaseCoverageOnlyForVisibleClips()
    {
        using var data = DataWorld.CreateEmpty();
        var doc = data.Document;
        var basis = data.World.Create();
        var clip = data.World.Create();
        new ShapeLayerPrefab().Instantiate(basis, doc);
        new ShapeLayerPrefab().Instantiate(clip, doc);
        doc.Node().AddChild(basis);
        doc.Node().AddChild(clip);
        basis.Get<CommonLayerSetting>().IsVisible.Value = false;
        basis.Get<CommonLayerSetting>().Opacity.Value = .5f;
        clip.Get<CommonLayerSetting>().ClippingMask.Value = true;
        var brush = data.World.Create(new FillBrushSetting(), new CommonBrushSetting());
        new FillBrushPrefab().CreateRuntime(brush, doc);
        foreach (var layer in new[] { basis, clip })
        {
            var shape = data.World.Create();
            new FilledPolygonPrefab(brush, new(1, 0, 0, 1)).Instantiate(shape, doc);
            shape.Get<SampledPolyline>().Positions.Value = [new(-5, -5), new(5, -5), new(0, 5)];
            layer.Node().AddChild(shape);
        }

        using var visible = Capture();
        Assert.Equal("ciallo-airbrush-3", visible.RootElement.GetProperty("profile").GetString());
        var stack = visible.RootElement.GetProperty("nodes")[0];
        Assert.False(stack.GetProperty("baseVisible").GetBoolean());
        Assert.Equal(.5f, stack.GetProperty("base").GetProperty("opacity").GetSingle());
        Assert.Single(stack.GetProperty("base").GetProperty("children").EnumerateArray());
        Assert.Single(stack.GetProperty("clips")[0].GetProperty("children").EnumerateArray());

        clip.Get<CommonLayerSetting>().IsVisible.Value = false;
        using var hidden = Capture();
        Assert.Empty(hidden.RootElement.GetProperty("nodes").EnumerateArray());
        Assert.Equal("ciallo-airbrush-2", hidden.RootElement.GetProperty("profile").GetString());

        JsonDocument Capture()
        {
            var bytes = RenderExchangeExporter.Capture(doc);
            return JsonDocument.Parse(bytes.AsMemory(20, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(16))));
        }
    }

    [Fact]
    public void WebExportUsesArtboardLocalPositionsWithoutMovingTheDrawing()
    {
        using var data = DataWorld.CreateEmpty();
        var doc = data.Document;
        doc.Get<DocumentSetting>().ArtboardBounds.Value = new(new(100, 50), new(140, 70));
        var brush = data.World.Create(new FillBrushSetting(), new CommonBrushSetting());
        new FillBrushPrefab().CreateRuntime(brush, doc);
        var shape = data.World.Create();
        new FilledPolygonPrefab(brush, new(1, 0, 0, 1)).Instantiate(shape, doc);
        var samples = shape.Get<SampledPolyline>().Positions;
        var original = samples.Value = [new(110, 55), new(130, 55), new(110, 65)];
        doc.Node().AddChild(shape);
        var bytes = RenderExchangeExporter.Capture(doc);
        int jsonLength = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(16));
        using var json = JsonDocument.Parse(bytes.AsMemory(20, jsonLength));
        var header = json.RootElement;
        Assert.Equal(40, header.GetProperty("width").GetSingle());
        Assert.Equal(20, header.GetProperty("height").GetSingle());
        var positions = header.GetProperty("nodes")[0].GetProperty("positions");
        int first = 20 + jsonLength + (jsonLength & 1) + 8 + positions.GetProperty("offset").GetInt32();
        var local = Enumerable.Range(0, positions.GetProperty("count").GetInt32() / 2)
            .Select(i => new System.Numerics.Vector2(BitConverter.ToSingle(bytes, first + 8*i), BitConverter.ToSingle(bytes, first + 8*i + 4)));
        Assert.True(original.Select(p => p - new System.Numerics.Vector2(120, 60)).ToHashSet().SetEquals(local));
        Assert.Equal(original, samples.Value);
        brush.Get<CommonBrushSetting>().IsVisible.Value = false;
        var hidden = RenderExchangeExporter.Capture(doc);
        using var filtered = JsonDocument.Parse(hidden.AsMemory(20, BinaryPrimitives.ReadInt32LittleEndian(hidden.AsSpan(16))));
        Assert.Empty(filtered.RootElement.GetProperty("nodes").EnumerateArray());
    }

    [Fact]
    public void StreamedRowsPreserveStraightRgbaAcrossPixelFragmentsAndIdatChunks()
    {
        const int width = 22001, height = 4;
        var expected = new byte[width * height * 4];
        new Random(42).NextBytes(expected);
        using var file = new MemoryStream();
        using (var writer = new PngScanlineWriter(file, width, height))
        {
            var pixels = (byte[])expected.Clone();
            for (int y = 0; y < height; y++)
            {
                var row = pixels.AsSpan(y * width * 4, width * 4);
                writer.WritePixels(row[..12], true);
                writer.WritePixels(row[12..], false);
            }
            writer.Finish();
        }
        file.Position = 0;
        Assert.Equal(expected, ImageTexture.Load(file).Pixels.ToArray());
    }

    [Theory(Skip = "Requires a desktop GPU", SkipType = typeof(CanvasViewportTests), SkipUnless = nameof(CanvasViewportTests.RunGpu))]
    [InlineData(11, 7)] // Both edges padded, several tiles per band.
    [InlineData(11, 1)] // One-row tiles feed the encoder without a full-width allocation.
    public void PaddedTilesMatchAFullViewport(int tileWidth, int tileHeight)
    {
        using var gpu = SharedGraphicsDevice.CreateStandalone();
        using var scene = new CanvasScene();
        using var shape = new ColorRectView { Min = new(-15,-9), Max = new(13,8), Color = new(.1f,.7f,.2f,.5f) };
        using var mark = new ColorRectView { Min = new(2,-12), Max = new(16,-2), Color = new(1,.1f,.4f,1) };
        scene.Add(shape); scene.Add(mark);
        using var viewport = new CanvasViewport(scene, gpu) { Size = new(37,29), Camera = new(new(1,-1), 1.25f), Seconds = 0 };
        var frame = viewport.Snapshot();
        var plan = PngTilePlan.For(frame.Size, frame.Scene);
        var folder = Directory.CreateTempSubdirectory("ciallo-tiles-");
        try
        {
            byte[] Render(string name, PngTilePlan layout)
            {
                string path = Path.Combine(folder.FullName, name);
                new PngExport(path, 37, 29, 0, 1, 24, false).Write([frame], gpu, layout);
                using var file = File.OpenRead(path);
                return ImageTexture.Load(file).Pixels.ToArray();
            }
            var full = Render("full.png", plan);
            var tiled = Render("tiles.png", plan with { Tile = new(tileWidth, tileHeight) });
            Assert.Contains((byte)255, full);
            Assert.Equal(full, tiled);
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact(Skip = "Requires a Vulkan desktop device", SkipType = typeof(CanvasViewportTests), SkipUnless = nameof(CanvasViewportTests.RunGpu))]
    public void PngExportUsesTheUnsavedDrawingAndNeverOverwritesExistingFrames()
    {
        using var data = DataWorld.CreateEmpty();
        var doc = data.Document;
        doc.Get<DocumentSetting>().ArtboardBounds.Value = new(new(84, -56), new(116, -24));
        var brush = data.World.Create(new FillBrushSetting(), new CommonBrushSetting());
        new FillBrushPrefab().CreateRuntime(brush, doc);
        var shape = data.World.Create();
        new FilledPolygonPrefab(brush, new(1,0,0,1)).Instantiate(shape, doc);
        shape.Get<SampledPolyline>().Positions.Value = [new(92,-48),new(108,-48),new(108,-32),new(92,-32)];
        doc.Node().AddChild(shape);
        doc.Get<TimelineSetting>().PlaybackStart.Value = 3;
        doc.Get<TimelineSetting>().PlaybackEnd.Value = 5;
        doc.Get<SelectionManager>().CurrentFrame.Value = 4;
        var folder = Directory.CreateTempSubdirectory("ciallo-export-");
        try
        {
            doc.Add(new DocumentView(doc));
            using var gpu = SharedGraphicsDevice.CreateStandalone();
            void Save(PngExport job)
            {
                using var scene = new CanvasScene(); using var viewport = job.SetUp(doc, scene, gpu);
                job.Write(job.Frames(viewport), gpu, PngTilePlan.For(viewport.Size, viewport.Presentation));
            }
            var still = PngExport.For(doc, Path.Combine(folder.FullName, "still.png"), 32, 32, false);
            Save(still);
            using var image = SKBitmap.Decode(still.Output);
            var ink = image.GetPixel(16,16);
            Assert.Equal(SKColors.Red.WithAlpha(ink.Alpha), ink);
            Assert.InRange(ink.Alpha, (byte)250, byte.MaxValue);
            Assert.Equal(0, image.GetPixel(0,0).Alpha);
            var sequence = PngExport.For(doc, folder.FullName, 16, 16, true) with { Background = new(0,1,0,1), StartNumber = 10 };
            // Freeze like a GUI export, then close the originating viewport before the worker draws.
            CanvasSubmission[] frozen;
            using (var scene = new CanvasScene())
            using (var viewport = sequence.SetUp(doc, scene, gpu))
            using (var frames = sequence.Frames(viewport).GetEnumerator())
            {
                Assert.True(frames.MoveNext()); var first = frames.Current;
                shape.Get<PolygonFillView>().Clear(); doc.Get<DocumentView>().FlushPending();
                Assert.True(frames.MoveNext()); frozen = [first, frames.Current];
            }
            sequence.Write(frozen, gpu, PngTilePlan.For(frozen[0].Size, frozen[0].Scene));
            using var firstFrame = SKBitmap.Decode(Path.Combine(folder.FullName, "frame_0010.png"));
            Assert.Equal(SKColors.Red, firstFrame.GetPixel(8,8));
            using var last = SKBitmap.Decode(Path.Combine(folder.FullName, "frame_0011.png"));
            Assert.Equal(SKColors.Lime, last.GetPixel(0,0));
            Assert.Equal(SKColors.Lime, last.GetPixel(8,8));
            Assert.Equal(3, folder.GetFiles().Length);
            Assert.Throws<IOException>(() => Save(sequence));
            Assert.Equal(4, doc.Get<SelectionManager>().CurrentFrame.Value);
        }
        finally { folder.Delete(recursive: true); }
    }
}
