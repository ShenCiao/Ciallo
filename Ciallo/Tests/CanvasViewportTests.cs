using Ciallo.Geometry;
using System.Numerics;
using System.Collections.Immutable;
using Ciallo.Command;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using R3;
using CommandBuffer = Ciallo.Command.CommandBuffer;
using Ciallo.Data;
using Ciallo.Prefab;
using Ciallo.GuiControl;
using Ciallo.Rendering;
using Ciallo.Rendering.Vulkan;
using Silk.NET.Vulkan;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class CanvasViewportTests
{
    public static bool RunGpu => Environment.GetEnvironmentVariable("CIALLO_TEST_VULKAN") == "1";

    private static Frent.Entity Brush(DataWorld data, StrokeBrushSetting settings)
    {
        var e = data.World.Create(settings, new CommonBrushSetting()); new StrokeBrushPrefab().CreateRuntime(e, data.Document); return e;
    }
    private static Frent.Entity Brush(DataWorld data, FillBrushSetting settings)
    {
        var e = data.World.Create(settings, new CommonBrushSetting()); new FillBrushPrefab().CreateRuntime(e, data.Document); return e;
    }

    [AvaloniaFact]
    public void RetimingAndSoloKeepDrawingResourcesAndPublishedPlansIndependent()
    {
        using var data = DataWorld.CreateEmpty(); var doc = data.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        var track = data.World.Create(); new FolderLayerPrefab(true).Instantiate(track, doc); doc.Node().AddChild(track);
        CommandBuffer.Begin(doc, "Cel").AddShapeLayer(out var cel, track).AddLayerMask(out var mask, cel).Commit();
        var keys = track.Get<FolderLayerSetting>().Exposures!;
        keys.Add(1, cel); keys.Add(8, track);
        using var document = new DocumentView(doc);
        using var scene = new CanvasScene(); scene.Add(document);
        var published = scene.Read().Content;
        scene.ContentRoot = mask;
        var solo = scene.Read().Content;
        Assert.Single(solo.Playback.Plans);
        Assert.Same(published.Resources, solo.Resources);
        keys.Remove(8); keys.Add(4, track);
        scene.ContentRoot = Frent.Entity.Null;
        var updated = scene.Read().Content;
        Assert.Same(published.Resources, updated.Resources);
        Assert.Equal(published.Playback.ExposureAt(1), published.Playback.ExposureAt(5));
        Assert.NotEqual(updated.Playback.ExposureAt(1), updated.Playback.ExposureAt(5));
        doc.Get<SelectionManager>().CurrentFrame.Value = 5;
        Assert.Same(updated, scene.Read().Content);
    }

    [AvaloniaFact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void MovingAndCompositingTogetherPreservesEditedBuffersAcrossPlanChanges()
    {
        using var data = DataWorld.CreateEmpty(); var doc = data.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc, "Image").AddImageLayer(out var layer, doc, new ImageTexture(1,1,[255,0,0,255])).Commit();
        var image = layer.Get<ImageLayerSetting>(); var props = layer.Get<CommonLayerSetting>();
        image.ImageTransform.Value = Matrix3x2.CreateScale(6);
        using var document = new DocumentView(doc);
        using var canvas = new CanvasScene(); canvas.Add(document);
        using var viewport = new CanvasViewport(canvas) { Size = new(32,32), Camera = new(Vector2.Zero,1) };
        var original = viewport.Snapshot().Scene;
        using var gpu = VulkanGraphicsDevice.Create();
        using var geometry = new VulkanPaintScene(gpu, original.Content.Scene);
        using var target = new Target(gpu, geometry, 32, original.Content.Playback);
        target.SetCamera(viewport.Camera);
        byte[] Draw()
        {
            var view = viewport.Presentation;
            Assert.Same(original.Content.Resources, view.Content.Resources);
            target.SetDrawing(new(geometry, view.Content.Playback));
            return target.Draw(view.Frames);
        }
        var initial = Draw();
        const int center = (16 * 32 + 16) * 4 + 3, right = center + 40;
        Assert.Equal(255, initial[center]);
        CommandBuffer.Begin(doc, "Move and fade")
            .Set(image.ImageTransform, image.ImageTransform.Value * Matrix3x2.CreateTranslation(10,0))
            .Set(props.Opacity, .5f).Commit();
        var moved = Draw();
        Assert.Equal(0, moved[center]); Assert.InRange((int)moved[right], 126, 129);
        CommandBuffer.Begin(doc, "Opaque").Set(props.Opacity, 1f).Commit();
        Assert.Equal(255, Draw()[right]);
        history.Undo(); Assert.Equal(moved, Draw());
        history.Undo(); Assert.Equal(initial, Draw());
        history.Redo(); Assert.Equal(moved, Draw());
        Assert.Equal(1, document.SceneCompilations);
        Assert.Equal(1, target.ResourceBindings);
        target.SetDrawing(new(geometry, original.Content.Playback));
        Assert.Equal(initial, target.Draw(original.Frames));
    }

    [AvaloniaFact]
    public void SharedBrushTogglesPreserveMixedDrawsGeometryAndPreviousFrames()
    {
        using var data = DataWorld.CreateEmpty();
        var doc = data.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc, "Mixed brushes").AddShapeLayer(out var layer, doc)
            .AddStrokeBrush(out var a).AddStrokeBrush(out var b).AddFillBrush(out var c).AddFillBrush(out var d)
            .AddStroke(out var x, layer, a).SetSamples(x, [new(-15,-8),new(-15,2)], [2,2])
            .AddStroke(out var y, layer, b).SetSamples(y, [new(0,-8),new(0,2)], [2,2])
            .AddStroke(out var z, layer, a).SetSamples(z, [new(15,-8),new(15,2)], [2,2])
            .AddFilledPolygon(out var p, layer, c).SetSamples(p, [new(-20,9),new(-10,9),new(-15,21)])
            .AddFilledPolygon(out var q, layer, d).SetSamples(q, [new(-5,9),new(5,9),new(0,21)])
            .AddFilledPolygon(out var t, layer, c).SetSamples(t, [new(10,9),new(20,9),new(15,21)]).Commit();
        using var document = new DocumentView(doc);
        var version = document.Version;
        var scene = version.Scene;
        var before = scene.Edits.Current;
        Assert.Equal(2, scene.Draws.Length);
        using var canvas = new CanvasScene(); canvas.Add(document);
        using var temporary = x.Get<StrokeView>().Geometry.In(canvas);
        temporary.Value = default;
        var preview = canvas.Read().ContentFrame;
        Assert.NotSame(before.Lines, preview.Lines);
        BrushEdits.ToggleVisibility(doc, b);
        BrushEdits.ToggleVisibility(doc, d);
        document.FlushPending();
        var after = scene.Edits.Current;
        Assert.Same(version, document.Version);
        var updatedPreview = canvas.Read().ContentFrame;
        Assert.Same(preview.Lines, updatedPreview.Lines);
        Assert.Same(after.Materials, updatedPreview.Materials);
        Assert.Same(before.Steps, after.Steps);
        Assert.Same(before.DrawBounds, after.DrawBounds);
        Assert.Same(before.Lines, after.Lines);
        Assert.Same(before.Fills, after.Fills);
        Assert.Same(before.Styles, after.Styles);
        Assert.All(before.Materials, m => Assert.Equal(1u, m.Visible));
        var lines = scene.LinePages.SelectMany(v => v).Select(s => after.Materials[scene.Brushes[s.Brush].MaterialIndex].Visible);
        var fills = scene.FillPages.SelectMany(v => v).Select(f => after.Materials[f.MaterialIndex].Visible);
        Assert.Equal(new uint[] { 1, 0, 1 }, lines);
        var coverage = fills.ToArray();
        Assert.Equal(1u, coverage.First());
        Assert.Equal(0u, coverage[coverage.Length / 2]);
        Assert.Equal(1u, coverage.Last());
        history.Undo();
        document.FlushPending();
        Assert.Equal(before.Materials, scene.Edits.Current.Materials);
        Assert.Same(version, document.Version);
    }

    [AvaloniaFact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void HiddenMaterialsKeepRecordedCommandsAndOnlyRemoveTheirOwnPixels()
    {
        using var data = DataWorld.CreateEmpty(); var doc = data.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc,"ink").AddShapeLayer(out var layer, doc).AddStrokeBrush(out var line).AddFillBrush(out var fill)
            .AddStroke(out var s, layer, line, new(1,0,0,1)).SetSamples(s, [new(-12,-12),new(12,-12)], [5,5], [1,1])
            .AddFilledPolygon(out var p, layer, fill, new(0,1,0,1)).SetSamples(p, [new(-12,4),new(12,4),new(0,24)]).Commit();
        using var document = new DocumentView(doc);
        using var gpu = VulkanGraphicsDevice.Create();
        using var geometry = new VulkanPaintScene(gpu, document.Version.Scene);
        using var viewport = new Target(gpu, geometry, 64);
        viewport.SetCamera(new(Vector2.Zero, 1));
        var initial = viewport.Draw();
        var recorded = viewport.EditStats.Recorded;
        Assert.True(viewport.Alpha(32,20) > 0 && viewport.Alpha(32,44) > 0);
        for (int i = 0; i < 8; ++i)
        {
            BrushEdits.ToggleVisibility(doc, i % 2 == 0 ? line : fill);
            document.FlushPending();
            var pixels = viewport.Draw();
            Assert.Equal(i % 4 >= 2, viewport.Alpha(32,20) > 0);
            Assert.Equal(i % 4 is 0 or 3, viewport.Alpha(32,44) > 0);
            if (i % 4 == 3) Assert.Equal(initial, pixels);
            Assert.Equal(recorded, viewport.EditStats.Recorded);
        }
    }

    [AvaloniaFact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void SelectionHighlightDoesNotJoinSeparatePaths()
    {
        using var data = DataWorld.CreateEmpty();
        using var document = new DocumentView(data.Document);
        using var editorScene = new CanvasScene(); editorScene.Add(document);
        using var editor = new CanvasViewport(editorScene) { Update = ViewportUpdate.Always };
        using var guides = new Ciallo.Tool.SelectionGuides(editor.Scene);
        Dispatcher.UIThread.RunJobs();
        var scene = editor.Presentation.Content.Scene;
        var overlay = editor.Presentation.Overlay!.Scene;
        using var gpu = VulkanGraphicsDevice.Create();
        using var geometry = new VulkanPaintScene(gpu, scene);
        using var front = new VulkanPaintScene(gpu, overlay);
        using var target = new Target(gpu, geometry, 64, overlay: front);
        target.SetCamera(new(Vector2.Zero, 1));
        using (CanvasUpdates.DeferScenePublication()) guides.Paths([[new(-20, 0)], [new(20, -15), new(20, 15)]]);
        var pixels = target.Draw();
        int Alpha(int x, int y) => pixels[(y * 64 + x) * 4 + 3];
        Assert.InRange(Alpha(12, 32), 245, 255); // isolated sample has an actual visible dot
        Assert.InRange(Alpha(52, 32), 210, 255); // midway between the two handles on the line
        Assert.Equal(0, Alpha(32, 32)); // there is no edge from one shape to the next
        using (CanvasUpdates.DeferScenePublication()) guides.Clear();
        pixels = target.Draw();
        Assert.Equal(0, Alpha(12, 32)); Assert.Equal(0, Alpha(52, 32));
    }

    [Fact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void ATranslucentSolidStrokeKeepsItsOpacityAcrossSegmentJoins()
    {
        using var data = DataWorld.CreateEmpty();
        var style = new StrokeBrushSetting { RenderingType = { Value = BrushRenderingType.Vanilla }, Color = { Value = new(1,0,0,.5f) } };
        var brush = Brush(data,style);
        var shape = data.World.Create(); new StrokePrefab(brush,Vector4.One).Instantiate(shape, data.Document);
        data.Document.Node().AddChild(shape);
        var samples = shape.Get<SampledPolyline>();
        samples.Positions.Value = [new(-22,0),new(0,0),new(22,0)]; samples.Radii.Value = [4,4,4]; samples.Pressures.Value = [1,1,1];
        using var gpu = VulkanGraphicsDevice.Create();
        using var geometry = new VulkanPaintScene(gpu, DocumentView.CompileScene(data.Document));
        using var target = new Target(gpu,geometry,64); target.SetCamera(new(Vector2.Zero,1));
        var rgba = target.Draw();
        // Godot evaluateVanilla: the joint center has alpha .5 after both disks blend.
        // At x=3.5 and 4.5 the disk fringe also intersects the longitudinal end filter.
        foreach (var (x, expected) in new[] { (18,128), (27,122), (28,120), (31,128), (32,128), (35,120), (36,122), (45,128) })
            Assert.InRange((int)rgba[(32*64+x)*4+3], expected-1, expected+1);
        Assert.Equal(0, rgba[(40*64+32)*4+3]);
    }

    [Fact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void StampPhaseSurvivesSubdivisionAndMaskIsLinearBrushData()
    {
        using var data = DataWorld.CreateEmpty(); var doc = data.Document;
        var style = new StrokeBrushSetting { RenderingType = { Value = BrushRenderingType.Stamp }, StampInterval = { Value = 4 },
            ActiveStampFlags = { Value = StampFlags.MaskTexture | StampFlags.StampTexture },
            StampTexture = { Value = new ImageTexture(1,1,[192,0,0,255]) }, MaskTexture = { Value = new ImageTexture(1,1,[128,0,0,255]) } };
        var brush = Brush(data,style); var shape = data.World.Create(); new StrokePrefab(brush,Vector4.One).Instantiate(shape, data.Document);
        doc.Node().AddChild(shape); var samples = shape.Get<SampledPolyline>();
        using var gpu = VulkanGraphicsDevice.Create();
        var whole = Render([new(-24,0),new(24,0)]);
        var split = Render([new(-24,0),new(-4,0),new(24,0)]);
        // Stamps at -24, -8, +8; the split at -4 must not restart the pattern.
        foreach(int x in new[]{24,40}) Assert.InRange((int)split[(32*64+x)*4+3],94,98);
        Assert.Equal(0,split[(32*64+32)*4+3]); Assert.Equal(whole,split);
        style.ActiveBrushFlags.Value = BrushFlags.Dash; style.DashLength.Value = 2; style.GapLength.Value = 4;
        var dashed = Render([new(-24,0),new(-4,0),new(24,0)]);
        Assert.Equal(0,dashed[(32*64+24)*4+3]); Assert.InRange((int)dashed[(32*64+39)*4+3],94,98);
        // A 64-texel half-white, half-striped brush minified into an 8-pixel stamp.
        // Its dark half must average the stripes in *linear* red, including after rotation.
        var stripes = new byte[64*64*4];
        for (int y=0; y<64; y++) for (int x=0; x<64; x++)
        { stripes[(y*64+x)*4] = (byte)(x<32 || x%2==0 ? 255 : 0); stripes[(y*64+x)*4+3]=255; }
        style.ActiveBrushFlags.Value = 0; style.ActiveStampFlags.Value = StampFlags.StampTexture;
        style.StampTexture.Value = new ImageTexture(64,64,stripes);
        var textured = Render([new(-24,0),new(24,0)]);
        Assert.InRange((int)textured[(32*64+22)*4+3],247,255); Assert.InRange((int)textured[(32*64+26)*4+3],123,131);
        style.StampRotation.Value = MathF.PI/2;
        var rotated = Render([new(-24,0),new(24,0)]);
        Assert.InRange((int)rotated[(30*64+24)*4+3],247,255); Assert.InRange((int)rotated[(34*64+24)*4+3],123,131);
        byte[] Render(ImmutableArray<Vector2> p)
        {
            samples.Radii.Value = [.. Enumerable.Repeat(4f,p.Length)]; samples.Pressures.Value = [.. Enumerable.Repeat(1f,p.Length)];
            samples.Positions.Value = p;
            using var geometry = new VulkanPaintScene(gpu,DocumentView.CompileScene(doc)); using var target = new Target(gpu,geometry,64);
            target.SetCamera(new(Vector2.Zero,1)); return target.Draw();
        }
    }

    [Fact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void TwoViewportsCanSubmitDifferentCamerasAgainstOneScene()
    {
        using var data = DataWorld.CreateEmpty();
        var brush = Brush(data,new FillBrushSetting());
        var shape = data.World.Create();
        new FilledPolygonPrefab(brush, new Vector4(1, 0, 0, 1)).Instantiate(shape, data.Document);
        shape.Get<SampledPolyline>().Positions.Value = [new(-7,-7),new(7,-7),new(7,7),new(-7,7)];
        data.Document.Node().AddChild(shape);
        using var gpu = VulkanGraphicsDevice.Create();
        using var geometry = new VulkanPaintScene(gpu, DocumentView.CompileScene(data.Document));
        using var main = new Target(gpu, geometry, 96);
        using var navigator = new Target(gpu, geometry, 48);
        var original = new CanvasCamera(Vector2.Zero, 1);
        navigator.SetCamera(original);
        main.SetCamera(original.Pan(new(20,0)));
        main.Submit(); navigator.Submit();
        main.Frame.Wait(); navigator.Frame.Wait();
        Assert.True(main.Alpha(68,48) > 240);
        Assert.Equal(0, main.Alpha(48,48));
        Assert.True(navigator.Alpha(24,24) > 240);
        var anchor = new Vector2(68,48);
        var moved = original.Pan(new(20,0));
        var rotated = moved.WithViewAt(anchor, new(96), 2, 1);
        Assert.True(Vector2.Distance(rotated.ToDocument(anchor,new(96)), moved.ToDocument(anchor,new(96))) < .001f);
        main.SetCamera(rotated);
        main.Submit(); navigator.Submit(); main.Frame.Wait(); navigator.Frame.Wait();
        Assert.True(main.Alpha(68,48) > 240);
        Assert.True(navigator.Alpha(24,24) > 240);
        Assert.Equal(0,navigator.Alpha(44,24));
    }

    [Fact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void ThinTranslucentPolygonHasNoSeamAcrossItsInternalDiagonal()
    {
        using var data = DataWorld.CreateEmpty();
        var brush = Brush(data,new FillBrushSetting { FillColor = { Value = new(1, 1, 1, .5f) } });
        var shape = data.World.Create();
        new FilledPolygonPrefab(brush).Instantiate(shape, data.Document);
        const float halfWidth = .4375f;
        shape.Get<SampledPolyline>().Positions.Value =
            [new(-halfWidth, -30), new(halfWidth, -30), new(halfWidth, 30), new(-halfWidth, 30)];
        data.Document.Node().AddChild(shape);

        const int size = 64;
        using var gpu = VulkanGraphicsDevice.Create();
        using var geometry = new VulkanPaintScene(gpu, DocumentView.CompileScene(data.Document));
        using var target = new Target(gpu, geometry, size);
        foreach (var rotation in new[] { 0f, .53f })
        {
            var camera = new CanvasCamera(Vector2.Zero, 8, rotation);
            target.SetCamera(camera);
            target.Submit();
            target.Frame.Wait();
            var pixels = target.ReadPixels();
            var fringeHalfWidth = 1.5f / camera.Zoom;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var point = camera.ToDocument(new(x + .5f, y + .5f), new(size));
                byte alpha = pixels[(y * size + x) * 4 + 3];
                if (MathF.Abs(point.X) < halfWidth - fringeHalfWidth) Assert.InRange((int)alpha, 127, 129);
                if (MathF.Abs(point.X) > halfWidth + fringeHalfWidth) Assert.Equal(0, (int)alpha);
            }
            // The outer columns should have partial coverage, not a hard edge.
            if (rotation == 0)
            {
                Assert.InRange((int)pixels[(32 * size + 28) * 4 + 3], 1, 126);
                Assert.InRange((int)pixels[(32 * size + 35) * 4 + 3], 1, 126);
            }
        }
    }

    [Fact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void AdjacentFillsReduceTheSeamWithoutDarkeningTranslucentPaint()
    {
        using var data = DataWorld.CreateEmpty();
        var brush = Brush(data,new FillBrushSetting { ActiveBrushFlags = { Value = FillBrushFlags.UseShapeRgb | FillBrushFlags.UseShapeAlpha } });
        void AddPair(float y, float opacity)
        {
            // The shared edge passes through pixel centers; the outer edges align to pixel boundaries.
            foreach (var (left,right) in new[] { (-12f,.5f), (.5f,12f) })
            {
                var shape = data.World.Create();
                new FilledPolygonPrefab(brush,new Vector4(.2f,.2f,.2f,opacity)).Instantiate(shape,data.Document);
                shape.Get<SampledPolyline>().Positions.Value = [new(left,y-5),new(right,y-5),new(right,y+5),new(left,y+5)];
                data.Document.Node().AddChild(shape);
            }
        }
        AddPair(-8,1); AddPair(8,.5f);
        using var gpu = VulkanGraphicsDevice.Create();
        using var geometry = new VulkanPaintScene(gpu,DocumentView.CompileScene(data.Document));
        using var target = new Target(gpu,geometry,64);
        target.SetCamera(new(Vector2.Zero,1)); target.Submit(); target.Frame.Wait();
        var pixels = target.ReadPixels();
        int Alpha(int x, int y) => pixels[(y*64+x)*4+3];
        Assert.InRange(Alpha(32,24), 235, 255); // A seamless opaque join is also valid.
        Assert.InRange(Alpha(32,40), 120, 130); // Close to the 50% interior, without a dark overlap.
        Assert.Equal(0,Alpha(18,24)); Assert.Equal(255,Alpha(21,24));
        Assert.InRange(Alpha(21,40),127,129);
    }

    [Fact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void HoleFringeUsesFramebufferPixelsAtDifferentZooms()
    {
        using var data = DataWorld.CreateEmpty();
        var brush = Brush(data,new FillBrushSetting());
        var shape = data.World.Create();
        new FilledPolygonPrefab(brush,Vector4.One).Instantiate(shape,data.Document);
        // The retraced bridge from outer corner to hole is not a visible boundary.
        shape.Get<SampledPolyline>().Positions.Value = [new(-20,-20),new(20,-20),new(20,20),new(-20,20),
            new(-20,-20),new(-8,-8),new(-8,8),new(8,8),new(8,-8),new(-8,-8),new(-20,-20)];
        data.Document.Node().AddChild(shape);
        using var gpu = VulkanGraphicsDevice.Create();
        using var geometry = new VulkanPaintScene(gpu,DocumentView.CompileScene(data.Document));
        using var target = new Target(gpu,geometry,64);
        foreach (float zoom in new[] { 1f, 4f, 16f })
        {
            target.SetCamera(new(new(-8-.25f/zoom,0),zoom));
            target.Submit(); target.Frame.Wait();
            Assert.Equal(255,(int)target.Alpha(30,32));
            Assert.InRange((int)target.Alpha(32,32),1,254);
            Assert.Equal(0,(int)target.Alpha(34,32));
        }
    }

    [AvaloniaFact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void MaskCoverageIsIsolatedAndSoloReadsLiveColorEvenWhenDisabled()
    {
        using var data = DataWorld.CreateEmpty();
        var doc = data.Document;
        using var history = new CommandManager(doc);
        doc.Add(history);
        CommandBuffer.Begin(doc, "Masked folder").AddFolderLayer(out var folder, doc)
            .AddShapeLayer(out var paint, folder).AddFillBrush(out var brush)
            .Set(brush.Get<FillBrushSetting>().ActiveBrushFlags, FillBrushFlags.UseShapeRgb | FillBrushFlags.UseShapeAlpha)
            .AddFilledPolygon(out var background, paint, brush, new(1,0,0,1))
            .SetSamples(background, [new(-12,-12),new(12,-12),new(12,12),new(-12,12)])
            .AddLayerMask(out var mask, folder).Commit();
        using var view = new DocumentView(doc);
        using var gpu = VulkanGraphicsDevice.Create();
        using var scene = new CanvasScene();
        scene.Add(view);
        using var viewport = new CanvasViewport(scene, gpu) { Size = new(32,32), Camera = new(Vector2.Zero, 1) };
        const int inside = (16 * 32 + 16) * 4, outside = (16 * 32 + 25) * 4;
        byte[] Pixels() => viewport.Render().Pixels.ToArray();
        Assert.Equal(0, Pixels()[inside + 3]);
        CommandBuffer.Begin(doc, "Paint mask").AddFilledPolygon(out var shape, mask, brush, new(0,1,0,.5f))
            .SetSamples(shape, [new(-5,-5),new(5,-5),new(5,5),new(-5,5)]).Commit();
        var masked = Pixels();
        Assert.InRange((int)masked[inside + 3], 126, 129);
        Assert.Equal(0, masked[outside + 3]);
        history.Undo();
        Assert.Equal(0, Pixels()[inside + 3]);
        history.Redo();
        Assert.Equal(masked, Pixels());
        var settings = mask.Get<LayerMaskSetting>();
        CommandBuffer.Begin(doc, "Invert").Set(settings.Invert, true).Commit();
        Assert.Equal(255, Pixels()[outside + 3]);
        Assert.InRange((int)Pixels()[inside + 3], 126, 129);
        CommandBuffer.Begin(doc, "Disable").Set(settings.Enabled, false).Commit();
        Assert.Equal(255, Pixels()[inside + 3]);
        scene.ContentRoot = mask;
        Assert.Equal(255, Pixels()[inside + 1]);
        Assert.Equal(0, Pixels()[outside + 3]);

        CommandBuffer.Begin(doc, "Eraser").AddStrokeBrush(out var eraser).Commit();
        var pen = eraser.Get<StrokeBrushSetting>();
        pen.RenderingType.Value = BrushRenderingType.Airbrush;
        pen.BlendMode.Value = BlendMode.Erase;
        pen.AlphaDensity.Value = 10;
        using var preview = new StrokeView(eraser.Get<StrokeMaterial>());
        ImmutableArray<Vector2> points = [new(-8, 0), new(8, 0)];
        ImmutableArray<float> radii = [4, 4], pressure = [1, 1];
        preview.SetGeometry(points, radii, pressure);
        var before = Pixels();
        scene.ContentRoot = Frent.Entity.Null;
        CommandBuffer.Begin(doc, "Enable").Set(settings.Enabled, true).Set(settings.Invert, false).Commit();
        using var export = new CanvasScene();
        export.Add(view);
        using var separate = new CanvasViewport(export, gpu) { Size = viewport.Size, Camera = viewport.Camera };
        using (scene.Add(preview, mask, ScenePosition.Top))
        {
            Assert.InRange((int)Pixels()[inside + 3], 0, 10);
            Assert.Equal(masked, separate.Render().Pixels.ToArray());
            var resources = scene.Read().Content.Resources;
            settings.Invert.Value = true;
            Assert.Equal(255, Pixels()[inside + 3]);
            settings.Invert.Value = false;
            Assert.InRange((int)Pixels()[inside + 3], 0, 10);
            Assert.Same(resources, scene.Read().Content.Resources);
        }
        history.Undo();
        scene.ContentRoot = mask;
        byte[] erased;
        using (scene.Add(preview, mask, ScenePosition.Top))
        {
            erased = Pixels();
            Assert.InRange((int)erased[inside + 3], 0, 10);
            Assert.Single(mask.Node().Children);
        }
        CommandBuffer.Begin(doc, "Erase").AddStroke(out var stroke, mask, eraser)
            .SetSamples(stroke, points, radii, pressure).Commit();
        Assert.Equal(erased, Pixels());
        history.Undo();
        Assert.Equal(before, Pixels());
        history.Redo();
        Assert.Equal(erased, Pixels());
        scene.ContentRoot = Frent.Entity.Null;
        Assert.Equal(255, Pixels()[inside + 3]);
    }

    [Fact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void ClippedPaintUsesOnlyItsBaseLayerAlphaOverAnEmptyBackdrop()
    {
        using var data = DataWorld.CreateEmpty();
        var brush = Brush(data,new FillBrushSetting());
        var layer = data.World.Create();
        var clipped = data.World.Create();
        new ShapeLayerPrefab().Instantiate(layer, data.Document);
        new ShapeLayerPrefab().Instantiate(clipped, data.Document);
        data.Document.Node().AddChild(layer);
        data.Document.Node().AddChild(clipped);
        layer.Get<CommonLayerSetting>().Opacity.Value = .5f;
        clipped.Get<CommonLayerSetting>().ClippingMask.Value = true;
        AddSquare(clipped, 12, new(0, 0, 1, 1));
        using var gpu = VulkanGraphicsDevice.Create();
        Assert.All(Render(), channel => Assert.Equal((byte)0, channel));

        AddSquare(layer, 5, new(1, 0, 0, 1));
        var rgba = Render();
        int inside = (16 * 32 + 16) * 4;
        Assert.InRange((int)rgba[inside + 2], 250, 255);
        Assert.InRange((int)rgba[inside + 3], 125, 128);
        Assert.Equal(0, rgba[(16 * 32 + 24) * 4 + 3]);

        layer.Get<CommonLayerSetting>().IsVisible.Value = false;
        clipped.Get<CommonLayerSetting>().Opacity.Value = .5f;
        rgba = Render();
        Assert.Equal(0, rgba[inside]); // No base red, even under translucent paint.
        Assert.InRange((int)rgba[inside + 2], 250, 255);
        Assert.InRange((int)rgba[inside + 3], 63, 65);
        Assert.Equal(0, rgba[(16 * 32 + 25) * 4 + 3]);

        var second = data.World.Create();
        new ShapeLayerPrefab().Instantiate(second, data.Document);
        data.Document.Node().AddChild(second);
        second.Get<CommonLayerSetting>().ClippingMask.Value = true;
        second.Get<CommonLayerSetting>().Opacity.Value = .5f;
        AddSquare(second, 12, new(0, 1, 0, 1));
        rgba = Render();
        Assert.Equal(0, rgba[inside]);
        Assert.InRange((int)rgba[inside + 3], 95, 97); // (.5 + .5 * .5) * .5
        clipped.Get<CommonLayerSetting>().IsVisible.Value = false;
        second.Get<CommonLayerSetting>().IsVisible.Value = false;
        Assert.All(Render(), channel => Assert.Equal((byte)0, channel));

        void AddSquare(Frent.Entity parent, int r, Vector4 color)
        {
            var shape = data.World.Create();
            new FilledPolygonPrefab(brush, color).Instantiate(shape, data.Document);
            shape.Get<SampledPolyline>().Positions.Value = [new(-r,-r), new(r,-r), new(r,r), new(-r,r)];
            parent.Node().AddChild(shape);
        }
        byte[] Render()
        {
            using var scene = new VulkanPaintScene(gpu, DocumentView.CompileScene(data.Document));
            using var target = new Target(gpu, scene, 32);
            target.SetCamera(new(Vector2.Zero, 1));
            target.Submit();
            target.Frame.Wait();
            return target.ReadPixels();
        }
    }

    [AvaloniaFact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void PreviewReusesUnrelatedLayerCommandsAcrossInsertionAndCancellation()
    {
        using var data = DataWorld.CreateEmpty();
        var doc = data.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        var cmd = CommandBuffer.Begin(doc, "Layer with many batches").AddShapeLayer(out var other, doc)
            .AddShapeLayer(out var layer, doc).AddStrokeBrush(out var pen).AddStrokeBrush(out var eraser);
        for (int i = 0; i < 128; i++)
        {
            int x = i % 2 == 0 ? -8 : -14;
            cmd.AddStroke(out var stroke, other, i % 2 == 0 ? pen : eraser)
                .SetSamples(stroke, [new(x,-6), new(x,6)], [3,3]);
        }
        cmd.Commit();
        eraser.Get<StrokeBrushSetting>().BlendMode.Value = BlendMode.Erase;
        using var document = new DocumentView(doc);
        using var canvas = new CanvasScene(); canvas.Add(document);
        using var editor = new CanvasViewport(canvas);
        using var gpu = VulkanGraphicsDevice.Create();
        var original = editor.Presentation;
        using var resident = new VulkanPaintScene(gpu, original.Content.Scene);
        using var target = new Target(gpu, resident, 32, original.Content.Playback);
        target.SetCamera(new(default, 1));
        var before = target.Draw(original.Frames);
        const int left = (16 * 32 + 8) * 4 + 3, right = (16 * 32 + 24) * 4 + 3;
        Assert.NotEqual(0, before[left]);
        Assert.Equal(0, before[right]);
        int recordings = target.RecordedRanges;
        Assert.True(recordings > 0);
        using var preview = new StrokeView(pen.Get<StrokeMaterial>());
        preview.SetGeometry([new(8,-6), new(8,6)], [3,3], [1,1]);
        foreach (var at in new[] { ScenePosition.Bottom, ScenePosition.Top })
        {
            using (canvas.Add(preview, layer, at))
            {
                var live = editor.Presentation;
                Assert.Same(original.Content.Resources, live.Content.Resources);
                using var local = new VulkanPaintScene(gpu, live.Content.Inserts!.Scene);
                target.SetDrawing(new(resident, live.Content.Playback, local));
                var painted = target.Draw(live.Frames);
                Assert.Equal(before[left], painted[left]);
                Assert.NotEqual(0, painted[right]);
            }
            var restored = editor.Presentation;
            target.SetDrawing(new(resident, restored.Content.Playback));
            Assert.Equal(before, target.Draw(restored.Frames));
            Assert.Equal(recordings, target.RecordedRanges);
        }
    }

    [AvaloniaFact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void LiveStrokeAtLayerBottomMatchesCommitUndoAndRedo()
    {
        using var data = DataWorld.CreateEmpty();
        var doc = data.Document;
        using var history = new CommandManager(doc);
        doc.Add(history);
        CommandBuffer.Begin(doc, "layers").AddShapeLayer(out var layer, doc).AddFillBrush(out var fill)
            .AddStrokeBrush(out var brush).Commit();
        brush.Get<StrokeBrushSetting>().RenderingType.Value = BrushRenderingType.Airbrush;
        layer.Get<CommonLayerSetting>().Opacity.Value = .6f;
        using var square = CommandBuffer.Begin(doc, "square");
        square.AddFilledPolygon(out var polygon, layer, fill, new(0, 1, 0, 1))
            .SetSamples(polygon, positions: [new(-3,-3),new(3,-3),new(3,3),new(-3,3)]).Commit();
        using var gpu = VulkanGraphicsDevice.Create();
        var original = Render(DocumentView.CompileScene(doc));
        var material = brush.Get<StrokeMaterial>();
        using var preview = new StrokeView(material) { ShapeColor = new(1, 0, 0, 1) };
        using var document = new DocumentView(doc); using var editorScene = new CanvasScene(); editorScene.Add(document);
        using var editor = new CanvasViewport(editorScene) { Update = ViewportUpdate.Always };
        var canvas = editor.Scene;
        var resident = editor.Presentation.Content;
        using var scene = new VulkanPaintScene(gpu, resident.Scene);
        using var viewport = new Target(gpu, scene, 64, resident.Playback);
        viewport.SetCamera(new(Vector2.Zero, 1));
        Assert.Equal(original, viewport.Draw());
        using var placement = canvas.Add(preview, layer, ScenePosition.Bottom);
        var live = editor.Presentation;
        Assert.Same(resident.Resources, live.Content.Resources);
        using var inserts = new VulkanPaintScene(gpu, live.Content.Inserts!.Scene);
        viewport.SetDrawing(new(scene, live.Content.Playback, inserts));
        Assert.Equal(original, viewport.Draw(live.Frames));
        ImmutableArray<Vector2> positions = [new(-16, 0), new(16, 0)];
        ImmutableArray<float> radii = [5, 5], pressures = [1, 1];
        using (CanvasUpdates.DeferScenePublication()) preview.SetGeometry(positions, radii, pressures);
        byte[] painted = viewport.Draw(editor.Presentation.Frames);
        viewport.SetDrawing(new(scene, resident.Playback));
        Assert.Equal(original, viewport.Draw());
        Assert.Equal(1, viewport.ResourceBindings);
        viewport.SetDrawing(new(scene, live.Content.Playback, inserts));
        Assert.Equal(painted, viewport.Draw(editor.Presentation.Frames));
        Assert.True(painted[(32 * 64 + 20) * 4] > 200);
        Assert.True(painted[(32 * 64 + 32) * 4 + 1] > 240);
        Assert.Equal(original, Render(DocumentView.CompileScene(doc)));
        Assert.Single(layer.Node().Children);
        using var paint = CommandBuffer.Begin(doc, "paint");
        paint.AddStroke(out var shape, layer, brush, preview.ShapeColor, at: 0).SetSamples(shape, positions, radii, pressures).Commit();
        placement.Dispose();
        Assert.Equal(painted, Render(DocumentView.CompileScene(doc)));
        history.Undo();
        Assert.Equal(original, Render(DocumentView.CompileScene(doc)));
        history.Redo();
        Assert.Equal(painted, Render(DocumentView.CompileScene(doc)));
        using var edited = new CanvasViewport(canvas, gpu) { Size = new(64,64) };
        using (var geometry = shape.Get<StrokeView>().Geometry.In(canvas))
        {
            geometry.Value = default;
            Assert.Equal(original, edited.Render().Pixels.ToArray());
        }
        Assert.Equal(painted, edited.Render().Pixels.ToArray());

        byte[] Render(PaintScene plan)
        {
            using var geometry = new VulkanPaintScene(gpu, plan);
            using var target = new Target(gpu, geometry, 64);
            target.SetCamera(new(Vector2.Zero, 1));
            return target.Draw();
        }
    }

    [Fact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void AnImageViewSamplesStraightAlphaThroughItsLayerTransform()
    {
        using var data = DataWorld.CreateEmpty();
        var layer = data.World.Create();
        var image = new ImageTexture(2, 1, [255,0,0,128, 0,0,255,255]);
        new ImageLayerPrefab(image).Instantiate(layer, data.Document);
        data.Document.Node().AddChild(layer);
        layer.Get<ImageLayerSetting>().ImageTransform.Value = Matrix3x2.CreateScale(8) * Matrix3x2.CreateTranslation(4, 0);
        layer.Get<CommonLayerSetting>().Opacity.Value = .5f;
        using var gpu = VulkanGraphicsDevice.Create();
        using var geometry = new VulkanPaintScene(gpu, DocumentView.CompileScene(data.Document));
        using var target = new Target(gpu, geometry, 32);
        target.SetCamera(new(Vector2.Zero, 1));
        byte[] pixels = target.Draw();
        int left = (16*32+14)*4, right = (16*32+25)*4;
        Assert.InRange((int)pixels[left], 253, 255);
        Assert.InRange((int)pixels[left+3], 63, 65);
        Assert.InRange((int)pixels[right+2], 253, 255);
        Assert.InRange((int)pixels[right+3], 127, 129);
        Assert.Equal(0, pixels[(16*32+10)*4+3]);
    }

    [Fact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void ATemporaryEraserCanOnlyEraseEarlierPaintInItsOwnLayer()
    {
        using var data = DataWorld.CreateEmpty();
        var doc = data.Document;
        using var history = new CommandManager(doc);
        doc.Add(history);
        using var setup = CommandBuffer.Begin(doc, "scene");
        setup.AddShapeLayer(out var lower, doc).AddShapeLayer(out var upper, doc).AddFillBrush(out var fill)
            .AddStrokeBrush(out var brush)
            .AddFilledPolygon(out var blue, lower, fill, new(0,0,1,1)).SetSamples(blue, [new(-15,-15),new(15,-15),new(15,15),new(-15,15)])
            .AddFilledPolygon(out var red, upper, fill, new(1,0,0,1)).SetSamples(red, [new(-5,-5),new(5,-5),new(5,5),new(-5,5)]).Commit();
        var settings = brush.Get<StrokeBrushSetting>();
        settings.RenderingType.Value = BrushRenderingType.Airbrush;
        settings.BlendMode.Value = BlendMode.Erase;
        settings.AlphaDensity.Value = 10;
        using var eraser = new StrokeView(brush.Get<StrokeMaterial>());
        eraser.SetGeometry([new Vector2(-12,0), new Vector2(12,0)], [4f,4f], [1f,1f]);
        using var gpu = VulkanGraphicsDevice.Create();
        using var docView = new DocumentView(doc); using var placements = new CanvasScene(); placements.Add(docView);
        using var editor = new CanvasViewport(placements, gpu) { Size = new(32,32) };
        var original = Render();
        using (placements.Add(eraser, upper, ScenePosition.Bottom)) Assert.Equal(original, Render());
        using (placements.Add(eraser, upper, ScenePosition.Top))
        {
            var erased = Render();
            int center = (16*32+16)*4;
            Assert.True(erased[center] < 40);
            Assert.True(erased[center+2] > 240);
            Assert.True(erased[center+3] > 240);
        }
        using var commit = CommandBuffer.Begin(doc, "erase at bottom");
        commit.AddStroke(out var stroke, upper, brush, eraser.ShapeColor, at: 0)
            .SetSamples(stroke, [new(-12,0),new(12,0)], [4,4], [1,1]).Commit();
        Assert.Equal(original, Render());
        // Paint inserted underneath a previously inert resident leading eraser must wake it up.
        using var green = new ColorRectView { Min = new(-12), Max = new(12), Color = new(0,1,0,1) };
        using (placements.Add(green, upper, ScenePosition.Bottom))
        {
            var revealed = Render();
            Assert.True(revealed[(16*32+24)*4+2] > 240); // below the cut is the lower blue layer
            Assert.True(revealed[(24*32+24)*4+1] > 240); // green outside the cut
        }
        history.Undo();
        Assert.Equal(original, Render());
        byte[] Render() => editor.Render().Pixels.ToArray();
    }

    [AvaloniaFact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void CommittingAPreviewNeverPublishesABlankOrDoublePaintedFrame()
    {
        using var data = DataWorld.CreateEmpty();
        var doc = data.Document;
        using var history = new CommandManager(doc);
        doc.Add(history);
        CommandBuffer.Begin(doc, "setup").AddShapeLayer(out var layer, doc).AddStrokeBrush(out var brush).Commit();
        brush.Get<StrokeBrushSetting>().RenderingType.Value = BrushRenderingType.Airbrush;
        using var gpu = VulkanGraphicsDevice.Create();
        using var shared = new DocumentView(doc);
        using var mainScene = new CanvasScene(); mainScene.Add(shared);
        using var main = new CanvasViewport(mainScene, gpu) { Size = new(32,32), Update = ViewportUpdate.Always };
        using var navigatorScene = new CanvasScene(); navigatorScene.Add(shared);
        using var navigator = new CanvasViewport(navigatorScene, gpu) { Size = main.Size };
        brush.Get<StrokeBrushSetting>().ActiveBrushFlags.Value = BrushFlags.UseShapeRgb | BrushFlags.UseShapeAlpha;
        using var preview = new StrokeView(brush.Get<StrokeMaterial>()) { ShapeColor = new(1, 0, 0, .5f) };
        var handle = main.Scene.Add(preview, layer, ScenePosition.Bottom);
        Dispatcher.UIThread.RunJobs();
        byte[] Pixels(CanvasViewport viewport) => viewport.Render().Pixels.ToArray();
        var blank = Pixels(main);
        preview.SetGeometry([new Vector2(1,1), new Vector2(5,1)], [2f, 2f], [1f, 1f]);
        Dispatcher.UIThread.RunJobs();
        var painted = Pixels(main);
        Assert.InRange(painted.Where((_, i) => i % 4 == 3).Max(), (byte)1, (byte)254);
        Assert.Equal(blank, Pixels(navigator));
        var published = new List<byte[]>();
        void OnChanged() => published.Add(Pixels(main));
        main.Scene.Changed += OnChanged;
        var captured = new List<ImageTexture>();
        using var subscription = history.VersionChanged.Subscribe(_ => captured.Add(navigator.Render()));
        using (CanvasUpdates.DeferScenePublication())
        {
            handle.Dispose();
            Assert.Equal(blank, Pixels(main));
            CommandBuffer.Begin(doc, "commit").AddStroke(out var stroke, layer, brush, preview.ShapeColor, at: 0)
                .SetSamples(stroke, [new(1,1), new(5,1)], [2,2], [1,1]).Commit();
            Assert.Equal(painted, captured.Single().Pixels.ToArray());
            Assert.Empty(published);
        }
        main.Scene.Changed -= OnChanged;
        Assert.NotEmpty(published);
        Assert.All(published, frame => Assert.Equal(painted, frame));
        Assert.Equal(painted, Pixels(navigator));
    }

    [Fact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void BlankExposureHidesTheCelWhileOnionSkinsAndGuidesAreViewportLocal()
    {
        using var data = DataWorld.CreateEmpty();
        var doc = data.Document;
        doc.Get<DocumentSetting>().ArtboardBounds.Value = Bounds2D.Centered(new(16, 16));
        var brush = Brush(data,new FillBrushSetting());
        var track = data.World.Create();
        new FolderLayerPrefab(isCelFolder: true).Instantiate(track, data.Document);
        doc.Node().AddChild(track);
        var cel = data.World.Create();
        new ShapeLayerPrefab().Instantiate(cel, data.Document);
        track.Node().AddChild(cel);
        var shape = data.World.Create();
        new FilledPolygonPrefab(brush, Vector4.One).Instantiate(shape, data.Document);
        shape.Get<SampledPolyline>().Positions.Value = [new(-4,-4),new(4,-4),new(4,4),new(-4,4)];
        cel.Node().AddChild(shape);
        var exposures = track.Get<FolderLayerSetting>().Exposures!;
        exposures.Add(3, cel); exposures.Add(8, track);
        var selection = doc.Get<SelectionManager>();
        selection.SelectedLayers.Value = [track];
        doc.Get<TimelineSetting>().OnionSkinEnabled.Value = true;
        using var gpu = VulkanGraphicsDevice.Create();
        selection.CurrentFrame.Value = 7;
        Assert.NotEqual(0, Render(DocumentView.CompileScene(doc))[(16*32+16)*4+3]);
        selection.CurrentFrame.Value = 8;
        var blank = DocumentView.CompileScene(doc);
        using var local = new CanvasScene();
        using var guide = new Ciallo.Tool.SelectionGuides(local);
        guide.SetGuide([], [new(12,0)], 0, 4);
        var pixels = Render(blank, DocumentCanvas.ReadOnionSkin(doc), PaintScene.FromViews(local.ForegroundViews, _ => { }));
        int center = (16*32+16)*4, outsidePaper = (16*32+28)*4;
        Assert.InRange((int)pixels[center+3], 1, 254); // Ghost of the previous exposure.
        Assert.Equal(0, Render(blank)[center+3]);
        Assert.InRange((int)pixels[outsidePaper+3], 245, 255);
        Assert.Equal(0, Render(DocumentView.CompileScene(doc))[outsidePaper+3]);
        byte[] Render(PaintScene plan, OnionSkin? onion = null, PaintScene? overlay = null)
        {
            using var geometry = new VulkanPaintScene(gpu, plan);
            using var front = overlay == null ? null : new VulkanPaintScene(gpu, overlay);
            using var target = new Target(gpu, geometry, 32, new(plan, onion, selection.CurrentFrame.Value), front);
            target.SetCamera(new(Vector2.Zero, 1));
            return target.Draw();
        }
    }

    [AvaloniaFact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public async Task FillMarkerUsesTheFaceBetweenReferencedStrokesIncludingItsHole()
    {
        using var data = DataWorld.CreateEmpty();
        var doc = data.Document;
        using var history = new CommandManager(doc);
        doc.Add(history);
        using var setup = CommandBuffer.Begin(doc, "fill");
        setup.AddShapeLayer(out var edges, doc).AddVectorFillLayer(out var fill, doc).AddFillBrush(out var brush)
            .AddVectorFillMarker(out var seed, fill, brush, Vector4.One).SetSamples(seed, [new(-8,0)], [2], [1]);
        foreach (int r in new[] { 4, 12 })
        {
            setup.AddStroke(out var boundary, edges).SetSamples(boundary, [new(-r,-r), new(r,-r), new(r,r), new(-r,r), new(-r,-r)], [1,1,1,1,1], [1,1,1,1,1]);
        }
        setup.Commit();
        edges.Get<CommonLayerSetting>().IsVisible.Value = false; // Measure only the fill; its reference geometry still participates.
        fill.Get<VectorFillLayerSetting>().ReferenceLayers.Add(edges);
        await LayerStrokeTopologyTests.Settled(fill);
        using var gpu = VulkanGraphicsDevice.Create();
        using var geometry = new VulkanPaintScene(gpu, DocumentView.CompileScene(doc));
        using var target = new Target(gpu, geometry, 32);
        target.SetCamera(new(Vector2.Zero, 1));
        target.Draw();
        Assert.Equal(0, target.Alpha(16,16));
        Assert.True(target.Alpha(8,16)>240);
        Assert.Equal(0, target.Alpha(2,16));

        using var canvas = new DocumentView(doc);
        var hole = edges.Node().Children[0].Get<SampledPolyline>();
        hole.Positions.Value = [new(2,-2), new(6,-2), new(6,2), new(2,2), new(2,-2)];
        await LayerStrokeTopologyTests.Settled(fill);
        canvas.FlushPending();
        using var changed = new VulkanPaintScene(gpu, canvas.Scene);
        using var moved = new Target(gpu, changed, 32);
        moved.SetCamera(new(Vector2.Zero,1)); moved.Draw();
        Assert.True(moved.Alpha(16,16) > 240);
        Assert.Equal(0, moved.Alpha(20,16));

        var polygon = seed.Get<PolygonFillView>();
        var positions = seed.Get<SampledPolyline>().Positions;
        positions.Value = [new(20,20)];
        Assert.Empty(polygon.Mesh.Indices);
        positions.Value = [new(-8,0)];
        Assert.NotEmpty(polygon.Mesh.Indices);
        CommandBuffer.Begin(doc, "move marker").AddVectorFillLayer(out var emptyLayer, doc)
            .PlaceAt(emptyLayer, seed, 0).Commit();
        Assert.Empty(polygon.Mesh.Indices);
        hole.Positions.Value = [];
        Assert.Empty(polygon.Mesh.Indices);
        history.Undo();
        await LayerStrokeTopologyTests.Settled(fill);
        Assert.NotEmpty(seed.Get<PolygonFillView>().Mesh.Indices);
    }

    [AvaloniaFact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void DraggedPolygonMatchesBakedAffineVerticesAndCancelRestoresTheOriginal()
    {
        using var data = DataWorld.CreateEmpty(); var doc = data.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc,"polygon").AddShapeLayer(out var layer, doc).AddFillBrush(out var brush)
            .AddFilledPolygon(out var shape, layer, brush, new(0,1,0,1)).SetSamples(shape, [new(-6,-7),new(6,-4),new(5,6),new(-4,8)]).Commit();
        layer.Get<CommonLayerSetting>().Opacity.Value = .65f;
        using var document = new DocumentView(doc); using var editorScene = new CanvasScene(); editorScene.Add(document);
        using var editor = new CanvasViewport(editorScene) { Update = ViewportUpdate.Always };
        using var expected = DataWorld.CreateEmpty(); var expectedDoc = expected.Document;
        using var expectedHistory = new CommandManager(expectedDoc); expectedDoc.Add(expectedHistory);
        CommandBuffer.Begin(expectedDoc, "reference").AddShapeLayer(out var layer2,expectedDoc).AddFillBrush(out var brush2)
            .AddFilledPolygon(out var reference,layer2,brush2,new(0,1,0,1)).Commit();
        layer2.Get<CommonLayerSetting>().Opacity.Value = .65f;
        using var lifetime = new R3.CompositeDisposable(); var drag = new Ciallo.Tool.ShapePreview(shape, null, editor.Scene, lifetime);
        Dispatcher.UIThread.RunJobs(); var version = editor.Presentation;
        using var gpu = VulkanGraphicsDevice.Create(); using var geometry = new VulkanPaintScene(gpu, version.Content.Scene);
        using var main = new Target(gpu, geometry, 56); main.SetCamera(new(default,1));
        var original = main.Draw(); var mesh = shape.Get<PolygonFillView>().Mesh;
        var source = shape.Get<SampledPolyline>().Positions.Value;
        foreach (var m in new[] { Matrix3x2.CreateTranslation(-8,3), Matrix3x2.CreateScale(-.8f,1.4f)*Matrix3x2.CreateRotation(.37f)*Matrix3x2.CreateTranslation(8,-3) })
        {
            drag.Transform(m);
            // Native pointer traffic can keep input-priority jobs pending through multiple GPU presents.
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Default);
            Assert.Equal(source, shape.Get<SampledPolyline>().Positions.Value);
            var actual = main.Draw(editor.Presentation.Frames); Assert.NotEqual(original, actual);
            reference.Get<PolygonFillView>().SetTriangles([.. mesh.Vertices.Select(p => Vector2.Transform(p,m))], mesh.Indices);
            using var fresh = new VulkanPaintScene(gpu, DocumentView.CompileScene(expectedDoc)); using var target = new Target(gpu, fresh,56);
            target.SetCamera(new(default,1)); Assert.Equal(target.Draw(),actual);
            Assert.Equal(source.Select(p => Vector2.Transform(p,m)).ToArray(),drag.Positions.ToArray());
        }
        lifetime.Dispose();
        Assert.Equal(original, main.Draw(editor.Presentation.Frames));
    }

    [AvaloniaFact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void SubmittedFrameKeepsAllPrimitivesAndOverlayAtTheSameInputPosition()
    {
        using var data = DataWorld.CreateEmpty(); var doc = data.Document;
        var layer = data.World.Create(); new ImageLayerPrefab(ImagePrimitive.White).Instantiate(layer, doc); doc.Node().AddChild(layer);
        var image = layer.Get<ImageLayerSetting>();
        using var document = new DocumentView(doc); using var editorScene = new CanvasScene(); editorScene.Add(document);
        using var editor = new CanvasViewport(editorScene) { Update = ViewportUpdate.Always };
        using var stroke = new StrokeView(StrokeMaterial.Wireframe);
        using var fillMaterial = new FillMaterial(new());
        using var fill = new PolygonFillView(fillMaterial) { ShapeColor = Vector4.One };
        using var marker = new VectorFillMarkerView { ShapeColor = Vector4.One };
        using var lineHandle = editor.Scene.Add(stroke,doc,ScenePosition.Top);
        using var fillHandle = editor.Scene.Add(fill,doc,ScenePosition.Top);
        using var markerHandle = editor.Scene.Add(marker);
        var path = new List<Vector2> { default, default }; // The tool immediately reuses this list.
        fill.SetTriangles([new(-4,-10), new(5,-10), new(0,0)], [0,1,2]); var mesh = fill.Mesh;
        Move(-16);
        var version = editor.Presentation; var left = version.Frames;
        using var gpu = VulkanGraphicsDevice.Create(); using var geometry = new VulkanPaintScene(gpu, version.Content.Scene);
        using var front = new VulkanPaintScene(gpu, version.Overlay!.Scene);
        using var inserts = new VulkanPaintScene(gpu, version.Content.Inserts!.Scene);
        using var target = new Target(gpu, geometry, 64, version.Content.Playback, front, inserts);
        target.SetCamera(new(default,1));
        Move(0); var middle = editor.Presentation.Frames;
        Move(8); Move(16); // Render thread skips an input and still consumes only the requested complete frames.
        Check(left,-16); Check(middle,0); Check(editor.Presentation.Frames,16);

        void Move(int x)
        {
            var before = editor.Submission.Scene.Frames;
            using (CanvasUpdates.DeferScenePublication())
            {
                path[0] = new(x-3,-18); path[1] = new(x+3,-18); stroke.SetGeometry(path,2);
                image.ImageTransform.Value = Matrix3x2.CreateScale(6) * Matrix3x2.CreateTranslation(x,6);
                using (CanvasUpdates.DeferScenePublication()) marker.SetMarkerGeometry([new(x,18)], [3]);
                Assert.Same(before,editor.Submission.Scene.Frames);
                fill.SetTriangles(mesh,Matrix3x2.CreateTranslation(x,0));
            }
            Assert.NotSame(before,editor.Submission.Scene.Frames);
        }
        void Check(CanvasFrames frames, int x)
        {
            var pixels = target.Draw(frames);
            foreach (int y in new[] { -18,-6,6,18 })
                foreach (int sample in new[] { -16,0,8,16 })
                    Assert.Equal(sample == x, pixels[4*((32+y)*64+32+sample)+3] > 128);
        }
    }

    [AvaloniaFact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void PolygonBatchGrowthClearAndRecolorMatchFreshRenderingEvenAfterSkippedEdits()
    {
        using var data = DataWorld.CreateEmpty(); var doc = data.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc,"polygons").AddShapeLayer(out var layer, doc).AddFillBrush(out var brush)
            .AddFilledPolygon(out var a, layer, brush, new(1,0,0,1)).SetSamples(a, [new(-9,-6),new(2,-6),new(2,6)])
            .AddFilledPolygon(out var b, layer, brush, new(0,1,0,1)).SetSamples(b, [new(0,-8),new(9,6),new(0,6)]).Commit();
        layer.Get<CommonLayerSetting>().Opacity.Value = .65f;
        using var document = new DocumentView(doc); var version = document.Version;
        using var gpu = VulkanGraphicsDevice.Create(); using var geometry = new VulkanPaintScene(gpu, version.Scene);
        using var main = new Target(gpu, geometry, 40); using var slow = new Target(gpu, geometry, 40);
        main.SetCamera(new(default,1)); slow.SetCamera(new(default,1));
        var first = main.Draw(); Assert.Equal(first, slow.Draw());
        var view = a.Get<PolygonFillView>();
        view.SetTriangles([new(-16,-8),new(-3,-8),new(-3,9),new(-16,9)], [0,1,2,0,2,3]); document.FlushPending();
        var moved = main.Draw(); Assert.NotEqual(first, moved); Assert.Equal(Fresh(), moved);
        view.Clear(); b.Get<PolygonFillView>().Clear(); document.FlushPending();
        Assert.All(main.Draw(), value => Assert.Equal(0, value));
        view.SetTriangles([new(3,-9),new(13,-9),new(13,11)], [0,1,2]);
        using var blue = new FillMaterial(new() { ActiveBrushFlags = { Value = 0 }, FillColor = { Value = new(0,0,1,1) } });
        view.Material = blue; document.FlushPending();
        var expected = Fresh(); Assert.Equal(expected, main.Draw()); Assert.Equal(expected, slow.Draw());
        byte[] Fresh()
        {
            using var full = new VulkanPaintScene(gpu, DocumentView.CompileScene(doc)); using var target = new Target(gpu, full, 40);
            target.SetCamera(new(default,1)); return target.Draw();
        }
    }

    [Fact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void StrokeEditsAndUndoMatchFreshRenderingEvenWhenAnotherViewportSkipsFrames()
    {
        using var data = DataWorld.CreateEmpty();
        var doc = data.Document;
        using var history = new CommandManager(doc);
        doc.Add(history);
        using var setup = CommandBuffer.Begin(doc, "paint");
        setup.AddShapeLayer(out var layer, doc).AddStrokeBrush(out var brush)
            .AddStroke(out var a, layer, brush, new(1,0,0,1)).SetSamples(a, [new(-12,0),new(0,0)], [4,4], [1,1])
            .AddStroke(out var b, layer, brush, new(1,0,0,1)).SetSamples(b, [new(0,0),new(12,0)], [4,4], [1,1]).Commit();
        var style = brush.Get<StrokeBrushSetting>();
        style.RenderingType.Value = BrushRenderingType.Airbrush;
        style.ActiveBrushFlags.Value = BrushFlags.UseShapeRgb | BrushFlags.Pressure2Flow;
        layer.Get<CommonLayerSetting>().Opacity.Value = .8f;
        using var canvas = new DocumentView(doc);
        using var gpu = VulkanGraphicsDevice.Create();
        using var geometry = new VulkanPaintScene(gpu, canvas.Scene);
        using var main = new Target(gpu, geometry, 48);
        using var slow = new Target(gpu, geometry, 48);
        main.SetCamera(new(Vector2.Zero,1)); slow.SetCamera(new(Vector2.Zero,1));
        var initial = main.Draw();
        Assert.Equal(initial, slow.Draw());
        a.Get<ShapeSetting>().Color.Value = new(1,0,0,.3f); // shape alpha is not used
        canvas.FlushPending();
        Assert.Equal(initial, main.Draw());
        a.Get<ShapeSetting>().Color.Value = new(0,1,0,1);
        canvas.FlushPending();
        var green = Expected();
        Assert.NotEqual(initial, green);
        Assert.Equal(green, main.Draw());
        using (var edit = CommandBuffer.Begin(doc, "move stroke"))
            edit.SetSamples(b, [new(-2,7),new(12,3)], [3,4], [.75f,1]).Commit();
        canvas.FlushPending();
        Assert.Equal(Expected(), main.Draw());
        history.Undo(); canvas.FlushPending();
        Assert.Equal(green, main.Draw());
        history.Redo(); canvas.FlushPending();
        Assert.Equal(Expected(), main.Draw());
        style.AlphaDensity.Value = .65f;
        style.ActiveBrushFlags.Value &= ~BrushFlags.UseShapeRgb;
        style.Color.Value = new(0,0,1,1);
        canvas.FlushPending();
        Assert.Equal(Expected(), main.Draw());
        var samples = a.Get<SampledPolyline>();
        samples.Positions.Value = [new(-16,-3),new(-10,8),new(-5,4),new(-4,1)];
        samples.Radii.Value = [2,3,4,2]; samples.Pressures.Value = [.2f,.8f,1,.5f];
        canvas.FlushPending();
        Assert.Equal(Expected(), main.Draw());
        // Shrink again; this viewport observes none of the intermediate data or offsets.
        samples.Positions.Value = [new(-16,-3),new(-10,8),new(-10,8),new(-4,1)];
        canvas.FlushPending();
        var moved = Expected();
        Assert.Equal(moved, slow.Draw()); Assert.Equal(moved, main.Draw());
        byte[] Expected()
        {
            using var full = new VulkanPaintScene(gpu, DocumentView.CompileScene(doc));
            using var target = new Target(gpu, full, 48);
            target.SetCamera(new(Vector2.Zero,1)); return target.Draw();
        }
    }

    [AvaloniaFact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void NavigatingHeldAndBlankExposuresKeepsOnionSkinsOutOfOtherViews()
    {
        using var data = DataWorld.CreateEmpty();
        var doc = data.Document;
        doc.Get<DocumentSetting>().ArtboardBounds.Value = Bounds2D.Centered(new(32, 32));
        var track = data.World.Create(); new FolderLayerPrefab(true).Instantiate(track, data.Document); doc.Node().AddChild(track);
        var brush = Brush(data,new FillBrushSetting());
        var keys = track.Get<FolderLayerSetting>().Exposures!;
        foreach (var (key, x) in new[] { (1, -8), (5, 0), (9, 8) })
        {
            var cel = data.World.Create(); new ShapeLayerPrefab().Instantiate(cel, data.Document); track.Node().AddChild(cel);
            var shape = data.World.Create(); new FilledPolygonPrefab(brush, Vector4.One).Instantiate(shape, data.Document);
            shape.Get<SampledPolyline>().Positions.Value = [new(x-2,-2),new(x+2,-2),new(x+2,2),new(x-2,2)];
            cel.Node().AddChild(shape); keys.Add(key, cel);
        }
        keys.Add(11, track);
        using var document = new DocumentView(doc);
        var version = document.Version;
        using var editorScene = new CanvasScene(); editorScene.Add(document);
        using var editor = new CanvasViewport(editorScene) { Update = ViewportUpdate.Always };
        using var cleanScene = new CanvasScene(); cleanScene.Add(document);
        using var clean = new CanvasViewport(cleanScene) { Update = ViewportUpdate.Always };
        doc.Get<SelectionManager>().SelectedLayers.Value = [track];
        doc.Get<TimelineSetting>().OnionSkinEnabled.Value = true;
        editor.OnionSkin = DocumentCanvas.ReadOnionSkin(doc); Assert.NotNull(editor.OnionSkin);
        editor.OnionSkin = new(track, [-1,1], LayerAppearance.Silhouette(0,255,0,.5f), LayerAppearance.Silhouette(255,0,0,.25f));
        Dispatcher.UIThread.RunJobs();
        var decorated = editor.Presentation;
        using var gpu = VulkanGraphicsDevice.Create();
        using var geometry = new VulkanPaintScene(gpu, version.Scene);
        using var main = new Target(gpu, geometry, 32, decorated.Content.Playback);
        using var navigator = new Target(gpu, geometry, 32, clean.Presentation.Content.Playback);
        main.SetCamera(new(Vector2.Zero,1)); navigator.SetCamera(new(Vector2.Zero,1));
        foreach (int frame in new[] { 1, 9, 11, 6, 1, 5 })
        {
            doc.Get<SelectionManager>().CurrentFrame.Value = frame;
            Dispatcher.UIThread.RunJobs();
            var n = navigator.Draw(clean.Presentation.Frames); var m = main.Draw(editor.Presentation.Frames);
            int current = frame == 11 ? -1 : frame >= 9 ? 2 : frame >= 5 ? 1 : 0;
            for (int i = 0; i < 3; i++)
            {
                int pixel = (16*32 + 8 + 8*i)*4;
                if (i == current) Assert.InRange((int)n[pixel+3], 250, 255); else Assert.Equal(0, n[pixel+3]);
                if (current == 1 && i == 0) { Assert.Equal(255, m[pixel+1]); Assert.InRange((int)m[pixel+3], 124,129); }
                if (current == 1 && i == 2) { Assert.Equal(255, m[pixel]); Assert.InRange((int)m[pixel+3], 63,65); }
            }
        }
        // A second viewport on the very same scene can pick a different frame and camera.
        using var still = new CanvasViewport(editorScene, gpu) { Frame = 1, Camera = new(new(-8,0), 2), Size = new(32,32) };
        var picture = still.Render();
        Assert.Equal(5, doc.Get<SelectionManager>().CurrentFrame.Value);
        Assert.InRange((int)picture.Pixels[(16*32+16)*4+3], 250, 255);

        using var stroke = new StrokeView(StrokeMaterial.Wireframe);
        stroke.SetGeometry([new(-10,5),new(-6,5)], [2,2], [1,1]);
        using var placement = editorScene.Add(stroke, track.Node().Children.First());
        var live = still.Presentation;
        Assert.Single(live.Content.Playback.Plans);
        Assert.Single(editor.Presentation.Content.Playback.Plans);
        Assert.Same(version.Resources, live.Content.Resources);
        Assert.Same(live.Content.Inserts, editor.Presentation.Content.Inserts);
        const int mark = (26 * 32 + 16) * 4 + 3;
        var frozen = still.Render();
        still.Frame = 9;
        Assert.Equal(0, still.Render().Pixels[mark]);
        Assert.NotEqual(0, frozen.Pixels[mark]);
        still.Frame = 1;
        Assert.Equal(frozen.Pixels.ToArray(), still.Render().Pixels.ToArray());
    }

    [AvaloniaFact(Skip = "Requires a Vulkan desktop device", SkipUnless = nameof(RunGpu))]
    public void EditingOneCelDoesNotRebuildUnrelatedExposuresOrLeaveSkippedFramesStale()
    {
        using var data = DataWorld.CreateEmpty(); var doc = data.Document;
        var track = data.World.Create(); new FolderLayerPrefab(true).Instantiate(track, doc); doc.Node().AddChild(track);
        var brush = Brush(data,new FillBrushSetting());
        var keys = track.Get<FolderLayerSetting>().Exposures!;
        PolygonFillView moved = null!;
        for (int i = 1; i <= 12; i++)
        {
            var cel = data.World.Create(); new ShapeLayerPrefab().Instantiate(cel,doc); track.Node().AddChild(cel);
            var shape = data.World.Create(); new FilledPolygonPrefab(brush,Vector4.One).Instantiate(shape,doc);
            shape.Get<SampledPolyline>().Positions.Value = [new(-9,-4),new(-3,-4),new(-6,5)];
            cel.Node().AddChild(shape); keys.Add(i,cel);
            if (i == 2) moved = shape.Get<PolygonFillView>();
        }
        using var document = new DocumentView(doc); var version = document.Version;
        using var gpu = VulkanGraphicsDevice.Create(); using var geometry = new VulkanPaintScene(gpu, version.Scene);
        using var target = new Target(gpu, geometry, 32); target.SetCamera(new(default,1));
        byte[] Draw(int frame) => target.Draw(new CanvasFrames(version.Scene.Edits.Current,null,version.Playback.ExposureAt(frame)));
        var left = Draw(1); Assert.Equal(left, Draw(2));
        moved.SetTriangles([new(3,-4),new(9,-4),new(6,5)], [0,1,2]); document.FlushPending();
        var before = target.EditStats;
        Assert.Equal(left, Draw(1)); // The changed cel is not in this plan.
        Assert.Equal(before.Resolved,target.EditStats.Resolved);
        var right = Draw(2);
        Assert.Equal(0, right[(16*32+10)*4+3]); Assert.True(right[(16*32+22)*4+3] > 240);
        var after = target.EditStats;
        Assert.Equal(1, after.Resolved-before.Resolved); Assert.Equal(1, after.Changed-before.Changed);
        Assert.InRange(after.Recorded-before.Recorded,1,2); // A new physical buffer can also invalidate the displayed unchanged cel.
        Assert.Equal(left,Draw(1)); Assert.Equal(right,Draw(2)); Assert.Equal(after,target.EditStats);
        TestContext.Current.TestOutputHelper!.WriteLine($"{version.Playback.Plans.Length} exposures; {after.Resolved-before.Resolved} resolved, {after.Changed-before.Changed} changed, {after.Recorded-before.Recorded} recorded; {1000.0*(after.RecordTicks-before.RecordTicks)/System.Diagnostics.Stopwatch.Frequency:F3} ms recording");
    }

    internal sealed class Target : IDisposable
    {
        public readonly CanvasFrame Frame;
        private readonly VulkanPaintViewport _viewport;
        private readonly CanvasAttachment _image;
        private readonly CanvasBuffer _pixels;
        private readonly int _size;
        private readonly VulkanGraphicsDevice _gpu;
        public Target(VulkanGraphicsDevice gpu, VulkanPaintScene scene, int size, PaintPlayback? playback = null, VulkanPaintScene? overlay = null, VulkanPaintScene? inserts = null)
        {
            _size = size; _gpu = gpu;
            var extent = new Extent2D((uint)size,(uint)size);
            _viewport = new(gpu, new(scene, playback ?? new PaintPlayback(scene.Scene, null, 1), inserts), extent,
                Format.R8G8B8A8Unorm, ImageLayout.TransferSrcOptimal,
                overlay == null ? null : new VulkanDrawing(overlay, new(overlay.Scene, null, 0)));
            _image = new(gpu, extent, Format.R8G8B8A8Unorm);
            Frame = new(gpu);
            _pixels = new(gpu, (ulong)size * (ulong)size * 4, BufferUsageFlags.TransferDstBit);
            Record();
        }
        private void Record()
        {
            Frame.Begin(reusable:true);
            _viewport.RecordOutput(Frame.Cmd, _image, _viewport.Extent);
            var copy = new BufferImageCopy {ImageSubresource = new(ImageAspectFlags.ColorBit,0,0,1), ImageExtent = new((uint)_size,(uint)_size,1)};
            _gpu.Vk.CmdCopyImageToBuffer(Frame.Cmd, _image.Image, ImageLayout.TransferSrcOptimal, _pixels.Buffer, 1, in copy);
            Frame.End();
        }
        public void SetCamera(CanvasCamera camera, float seconds = 0) => _viewport.SetCamera(camera, _viewport.Extent, seconds: seconds);
        public int ResourceBindings => _viewport.ResourceBindings;
        public int RecordedRanges => _viewport.RecordedRanges;
        public void SetDrawing(VulkanDrawing drawing) { if (_viewport.SetScene(drawing)) Record(); }
        public (int Resolved, int Changed, int Recorded, long RecordTicks) EditStats => _viewport.EditStats;
        public void Submit(CanvasFrames? frames = null, Silk.NET.Vulkan.Queue? queue = null)
        {
            if (frames == null ? _viewport.PrepareFrame() : _viewport.PrepareFrame(frames)) Record();
            Frame.Submit(queue: queue, layers: _viewport.PrepareSubmission(_viewport.Extent));
        }
        public byte[] Draw(CanvasFrames? frames = null)
        {
            Submit(frames); Frame.Wait();
            return ReadPixels();
        }
        public byte[] ReadPixels() => _pixels.Read(_size * _size * 4);
        public byte Alpha(int x, int y) => ReadPixels()[(y * _size + x) * 4 + 3];
        public void Dispose() { Frame.Dispose(); _pixels.Dispose(); _image.Dispose(); _viewport.Dispose(); }
    }
}
