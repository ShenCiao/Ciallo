using Ciallo.Geometry;
using System.Numerics;
using R3;
using Avalonia.Threading;
using Ciallo.GuiControl;
using Ciallo.Command;
using Ciallo.Data;
using Avalonia.Headless.XUnit;
using Ciallo.Rendering;
using Ciallo.Rendering.Vulkan;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class CanvasSceneTests
{
    [AvaloniaFact]
    public void VersionChangedSeesTheCommittedViewsWithoutPublishingAnIntermediateWindowFrame()
    {
        using var world = DataWorld.CreateEmpty(); var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc, "Layer").AddShapeLayer(out var layer, doc).Commit();
        using var document = new DocumentView(doc);
        using var editorScene = new CanvasScene(); editorScene.Add(document);
        using var editor = new CanvasViewport(editorScene) { Update = ViewportUpdate.Always };
        using var navScene = new CanvasScene(); navScene.Add(document);
        using var nav = new CanvasViewport(navScene);
        using var preview = new StrokeView(); preview.SetGeometry([new(-5, 0), new(5, 0)], 2);
        var placement = editorScene.Add(preview, layer);
        Dispatcher.UIThread.RunJobs();
        var live = editor.Submission.Scene;
        var committed = new List<CanvasSceneVersion>();
        int publications = 0;
        editor.Changed += () => publications++;
        using var sub = history.VersionChanged.Subscribe(_ => committed.Add(nav.Snapshot().Scene.Content));
        using (CanvasUpdates.DeferScenePublication())
        {
            placement.Dispose();
            Assert.Empty(editor.Snapshot().Scene.Content.Scene.LinePages.SelectMany(page => page));
            using (CanvasUpdates.DeferScenePublication())
                CommandBuffer.Begin(doc, "Paint").AddStroke(out var stroke, layer)
                    .SetSamples(stroke, [new(-5, 0), new(5, 0)], [2, 2]).Commit();
            Assert.NotEmpty(committed.Single().Scene.LinePages.SelectMany(page => page));
            Assert.NotEmpty(editor.Snapshot().Scene.Content.Scene.LinePages.SelectMany(page => page));
            Assert.Same(live, editor.Submission.Scene);
            Assert.Equal(0, publications);
        }
        Assert.Equal(1, publications);
        Assert.Same(committed[0], editor.Submission.Scene.Content);
        using (CanvasUpdates.DeferScenePublication()) { history.Undo(); history.Redo(); }
        Assert.Empty(committed[1].Scene.LinePages.SelectMany(page => page));
        Assert.NotEmpty(committed[2].Scene.LinePages.SelectMany(page => page));
    }

    [Fact(Skip = "Requires Vulkan", SkipType = typeof(CanvasViewportTests), SkipUnless = nameof(CanvasViewportTests.RunGpu))]
    public void MovingPaperKeepsDrawingVisibleOnBothSidesOfItsEdge()
    {
        using var gpu = VulkanGraphicsDevice.Create(); using var world = DataWorld.CreateEmpty();
        var doc = world.Document; doc.Get<DocumentSetting>().ArtboardBounds.Value = Bounds2D.Centered(new(32));
        using var view = new DocumentView(doc);
        using var mat = new CanvasBackgroundView { Bounds = Bounds2D.Centered(new(32)), PaperColor = new(1,0,0,1) };
        using var scene = new CanvasScene(); scene.Add(view); scene.Add(mat, ScenePosition.Bottom);
        using var blue = new ColorRectView { Min = new(-24), Max = new(24), Color = new(0,0,1,1) };
        scene.Add(blue, doc);
        using var eraser = new StrokeMaterial(new() { BlendMode = { Value = BlendMode.Erase }, RenderingType = { Value = BrushRenderingType.Airbrush }, AlphaDensity = { Value = 20 } });
        using var cut = new StrokeView(eraser); cut.SetGeometry([new(-10,0), new(10,0)], 4);
        scene.Add(cut, doc);
        using var guide = new ColorRectView { Min = new(18,-2), Max = new(26,2), Color = new(0,1,0,1) };
        scene.Add(guide);
        using var vp = new CanvasViewport(scene, gpu) { Size = new(64,64) };
        var frame = vp.Render();
        Assert.Equal([255,0,0,255], Pixel(frame,32,32)); // eraser reveals paper
        Assert.Equal([0,0,255,255], Pixel(frame,32,23));
        Assert.Equal([0,0,255,255], Pixel(frame,10,23)); // Blue drawing extends onto the workspace.
        Assert.Equal([0,255,0,255], Pixel(frame,54,32));
        mat.Bounds = new(new(4, -16), new(36, 16));
        var shifted = vp.Render();
        Assert.Equal(Pixel(frame,28,23), Pixel(shifted,28,23)); // Moving the left edge past the drawing leaves it visible.
        Assert.Equal(Pixel(frame,52,23), Pixel(shifted,52,23));
        mat.Bounds = Bounds2D.Centered(new(32));
        mat.PaperColor = default;
        var checker = vp.Render();
        Assert.NotEqual(Pixel(checker,32,32), Pixel(checker,38,32));
        vp.Camera = new(default, 2);
        var zoom = vp.Render();
        Assert.Equal(Pixel(checker,32,32), Pixel(zoom,32,32));
        Assert.Equal(Pixel(checker,38,32), Pixel(zoom,38,32));
    }

    [Fact(Skip = "Requires Vulkan", SkipType = typeof(CanvasViewportTests), SkipUnless = nameof(CanvasViewportTests.RunGpu))]
    public void PreviewingAnImageMoveDoesNotAffectExportAndCancelRestoresItsPosition()
    {
        using var gpu = VulkanGraphicsDevice.Create(); using var world = DataWorld.CreateEmpty();
        var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        var red = new ImageTexture(1, 1, [255,0,0,255]);
        CommandBuffer.Begin(doc, "Image").AddImageLayer(out var layer, doc, red).Commit();
        layer.Get<ImageLayerSetting>().ImageTransform.Value = Matrix3x2.CreateScale(6);
        layer.Get<CommonLayerSetting>().Opacity.Value = .75f; // A moving image also has a composite to update.
        using var document = new DocumentView(doc); using var editor = new CanvasScene(); editor.Add(document);
        using var export = new CanvasScene(); export.Add(document);
        using var viewport = new CanvasViewport(editor, gpu) { Size = new(32,32) };
        using var clean = new CanvasViewport(export, gpu) { Size = viewport.Size };
        var resident = viewport.Presentation.Content;
        var image = (ImageLayerView)layer.Get<LayerView>();
        using var deviceScene = new VulkanPaintScene(gpu, resident.Scene);
        using var target = new CanvasViewportTests.Target(gpu, deviceScene, 32);
        target.SetCamera(viewport.Camera);
        var normal = target.Draw(viewport.Presentation.Frames);
        using (var transform = image.Transform.In(editor))
        {
            transform.Value *= Matrix3x2.CreateTranslation(10,0);
            var next = viewport.Presentation.Frames;
            var moved = target.Draw(next);
            Assert.Equal(0, moved[(16*32+16)*4+3]); Assert.Equal(255, moved[(16*32+26)*4]);
            Assert.Equal(normal, clean.Render().Pixels.ToArray());
        }
        // Reuse the actual GPU pass: a stale instance buffer would leave the image in the moved position.
        Assert.Equal(normal, target.Draw(viewport.Presentation.Frames));
    }

    [AvaloniaFact(Skip = "Requires Vulkan", SkipType = typeof(CanvasViewportTests), SkipUnless = nameof(CanvasViewportTests.RunGpu))]
    public async Task SharedBrushRecolorsBothFillsButItsMarkerOnlyAppearsInTheEditor()
    {
        using var world = DataWorld.CreateEmpty(); var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc, "Two fills").AddFillBrush(out var brush)
            .AddShapeLayer(out var shapes, doc).AddFilledPolygon(out var polygon, shapes, brush, Vector4.One)
            .SetSamples(polygon, [new(-14,-6), new(-2,-6), new(-2,6), new(-14,6)])
            .AddShapeLayer(out var edges, doc).AddStroke(out var boundary, edges)
            .SetSamples(boundary, [new(2,-6), new(14,-6), new(14,6), new(2,6), new(2,-6)], [1,1,1,1,1], [1,1,1,1,1])
            .AddVectorFillLayer(out var fill, doc).AddVectorFillMarker(out var seed, fill, brush, Vector4.One)
            .SetSamples(seed, [new(8,0)], [2], [1]).Commit();
        edges.Get<CommonLayerSetting>().IsVisible.Value = false;
        fill.Get<VectorFillLayerSetting>().ReferenceLayers.Add(edges);
        await LayerStrokeTopologyTests.Settled(fill);
        using var gpu = VulkanGraphicsDevice.Create(); using var document = new DocumentView(doc);
        using var artwork = new CanvasScene(); artwork.Add(document);
        using var editing = new CanvasScene(); editing.Add(document); editing.Add(seed.Get<VectorFillMarkerView>());
        using var clean = new CanvasViewport(artwork, gpu) { Size = new(32,32) };
        using var editor = new CanvasViewport(editing, gpu) { Size = clean.Size };
        var before = clean.Render();
        Assert.Equal([255,255,255,255], Pixel(before,8,16));
        Assert.Equal([255,255,255,255], Pixel(before,24,16));
        var style = brush.Get<FillBrushSetting>();
        style.ActiveBrushFlags.Value = 0; style.FillColor.Value = new(1,0,0,1);
        style.MarkerTexture.Value = new ImageTexture(1,1,[255,255,255,255]); style.MarkerColor.Value = new(0,1,0,1);
        var after = clean.Render();
        Assert.Equal([255,0,0,255], Pixel(after,8,16));
        Assert.Equal([255,0,0,255], Pixel(after,24,16));
        Assert.Equal([0,255,0,255], Pixel(editor.Render(),24,16));
    }

    [Fact(Skip = "Requires Vulkan", SkipType = typeof(CanvasViewportTests), SkipUnless = nameof(CanvasViewportTests.RunGpu))]
    public void AddingAndUndoingArtworkKeepsUnrelatedLayerGeometryResident()
    {
        using var gpu = VulkanGraphicsDevice.Create();
        using var world = DataWorld.CreateEmpty(); var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc,"Layers").AddShapeLayer(out var a,doc).AddShapeLayer(out var b,doc)
            .AddStrokeBrush(out var brush).AddFillBrush(out var fill)
            .AddStroke(out var line,b,brush,Vector4.One).SetSamples(line,[new(9,7),new(18,7)],[2,2])
            .AddFilledPolygon(out var polygon,b,fill,Vector4.One).SetSamples(polygon,[new(8,-12),new(20,-12),new(14,-3)]).Commit();
        using var document = new DocumentView(doc);
        using var scene = new CanvasScene(); scene.Add(document);
        using var viewport = new CanvasViewport(scene,gpu) { Size = new(64,64) };
        var before = viewport.Render().Pixels.ToArray();
        var original = document.Scene;
        var linePage = original.LinePages.Single(p => p.Length != 0);
        var fillPage = original.FillPages.Single(p => p.Length != 0);
        (ulong,ulong) Buffers(PaintScene plan)
        {
            int lines = Array.IndexOf(plan.LinePages,linePage), fills = Array.IndexOf(plan.FillPages,fillPage);
            Assert.True(lines >= 0 && fills >= 0, "Unrelated geometry was repacked");
            using var deviceScene = new VulkanPaintScene(gpu,plan);
            return (deviceScene.Lines[lines].Buffer.Handle,deviceScene.Fills[fills].Buffer.Handle);
        }
        var originalBuffers = Buffers(original);
        CommandBuffer.Begin(doc,"Paint in A").AddStroke(out var added,a,brush,Vector4.One)
            .SetSamples(added,[new(-18,0),new(-10,0)],[2,2])
            .AddFilledPolygon(out var triangle,a,fill,Vector4.One).SetSamples(triangle,[new(-20,-12),new(-8,-12),new(-14,-3)]).Commit();
        var after = viewport.Render().Pixels.ToArray();
        Assert.NotEqual(before,after); Assert.Equal(originalBuffers,Buffers(document.Scene));
        for (int y=0; y<64; y++) Assert.True(before.AsSpan((y*64+32)*4,128).SequenceEqual(after.AsSpan((y*64+32)*4,128)));
        history.Undo(); Assert.Equal(before,viewport.Render().Pixels.ToArray()); Assert.Equal(originalBuffers,Buffers(document.Scene));
        history.Redo(); Assert.Equal(after,viewport.Render().Pixels.ToArray()); Assert.Equal(originalBuffers,Buffers(document.Scene));
    }

    private static int[] Pixel(ImageTexture image, int x, int y) => Array.ConvertAll(image.Pixels.Slice((y*image.Width+x)*4,4).ToArray(), c => (int)c);
}
