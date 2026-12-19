using Ciallo.Command;
using Ciallo.Editor;
using Ciallo.Geometry;
using System.Buffers;
using System.Numerics;
using Ciallo.Data;
using DuckDB.NET.Data;
using Frent;
using MessagePack;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class DocumentPersistenceTests
{
    [Theory]
    [InlineData("UPDATE component_StrokeSetting SET Brush = 99999;")]
    [InlineData("UPDATE component_LayerTreeNode SET Children = [0] WHERE entity_id = 0;")]
    [InlineData("UPDATE metadata SET value = '999' WHERE key = 'format_version';")]
    [InlineData("UPDATE component_SampledPolyline SET Positions = [{x: NULL, y: 1}, {x: 2, y: 3}] WHERE len(Positions) = 2;")]
    [InlineData("UPDATE component_SampledPolyline SET Radii = [1, NULL] WHERE len(Positions) = 2;")]
    [InlineData("ALTER TABLE component_SampledPolyline ALTER Radii TYPE DOUBLE[];")]
    [InlineData("ALTER TABLE component_DocumentSetting ALTER Name TYPE INTEGER USING 42;")]
    [InlineData("UPDATE component_LayerTreeNode SET Children = [NULL] WHERE entity_id = 0;")]
    [InlineData("DROP TABLE component_ColorManager;")]
    [InlineData("ALTER TABLE component_CommonLayerSetting DROP COLUMN Opacity;")]
    [InlineData("CREATE TABLE component_Unknown (entity_id INTEGER);")]
    public void OpeningAnInvalidFilePreservesUnsavedWorkAndLeavesTheFileUntouched(string mutation)
    {
        using var files = new ProjectFiles();
        using var existing = CreateDocument();
        DuckDbProjectSerializer.Save(existing, files.Path);
        using (var db = Open(files.Path)) Sql(db, mutation);
        var originalBytes = File.ReadAllBytes(files.Path);
        var current = AppDocumentManager.Create("Unsaved drawing");
        try
        {
            Assert.Throws<InvalidDataException>(() => AppDocumentManager.Open(files.Path));
            Assert.Equal(current, AppDocumentManager.WorkingDocument.CurrentValue);
            Assert.True(current.IsAlive);
            Assert.Equal(originalBytes, File.ReadAllBytes(files.Path));
        }
        finally { AppDocumentManager.Close(); }
    }

    [Fact]
    public void ExtraComponentColumnsAreIgnoredOnOpenAndOmittedOnSaveAs()
    {
        using var files = new ProjectFiles();
        using var data = CreateDocument();
        DuckDbProjectSerializer.Save(data, files.Path);
        using (var db = Open(files.Path))
            Sql(db, """
                ALTER TABLE component_FolderLayerSetting ADD ObsoleteNames VARCHAR[];
                UPDATE component_FolderLayerSetting SET ObsoleteNames = ['Ink', 'Color'];
                ALTER TABLE component_CommonLayerSetting ADD ExtraValue INTEGER DEFAULT 42;
                """);
        var original = File.ReadAllBytes(files.Path);
        var copy = Path.Combine(files.Directory, "copy.ciallo");
        try
        {
            AppDocumentManager.Open(files.Path);
            AppDocumentManager.SaveAs(copy);
            var reopened = AppDocumentManager.Reload();
            var track = reopened.Node().Children.Single(e => e.LayerName() == "Animation");
            Assert.Equal("Ink", track.Exposed(0).Node().Children[0].LayerName());
            Assert.Equal(track, track.Exposed(12));
        }
        finally { AppDocumentManager.Close(); }

        Assert.Equal(original, File.ReadAllBytes(files.Path));
        using var saved = Open(copy);
        using var command = saved.CreateCommand();
        command.CommandText = "SELECT count(*) FROM information_schema.columns WHERE column_name IN ('ObsoleteNames', 'ExtraValue');";
        Assert.Equal(0L, command.ExecuteScalar());
    }

    [Fact]
    public void ReopenedMaskSelectionSkipsMissingMasksAndFindsTheNextCel()
    {
        using var files = new ProjectFiles();
        using var data = DataWorld.CreateEmpty();
        var doc = data.Document;
        using var history = new CommandManager(doc);
        doc.Add(history);
        var setup = Ciallo.Command.CommandBuffer.Begin(doc, "Track").AddFolderLayer(out var track, doc, true);
        for (int frame = 1; frame <= 3; ++frame)
        {
            setup.AddFolderLayer(out var cel, track).AddShapeLayer(out var ink, cel)
                .Set(ink.Get<CommonLayerSetting>().Name, "Ink")
                .Put(track.Get<FolderLayerSetting>().Exposures!, frame, cel);
            if (frame == 2) continue;
            setup.AddLayerMask(out var mask, ink);
            if (frame == 1) setup.SelectLayers([mask], true);
        }
        setup.Commit();
        DuckDbProjectSerializer.Save(data, files.Path);
        try
        {
            AppDocumentManager.Open(files.Path);
            var timeline = new Ciallo.GuiControl.LayerActions(AppDocumentManager.WorkingDocument.CurrentValue);
            var active = timeline.ActiveTrack;
            timeline.Navigate(2);
            Assert.Equal(active, timeline.Selection.PrimaryLayer);
            timeline.Navigate(3);
            Assert.Equal(active.Exposed(3).Node().Children.Single().Mask(), timeline.Selection.PrimaryLayer);
        }
        finally { AppDocumentManager.Close(); }
    }

    [Fact]
    public void MaskOwnershipAndSelectionRoundTripAcrossWorlds()
    {
        using var files = new ProjectFiles();
        using var data = DataWorld.CreateEmpty();
        var doc = data.Document;
        using var history = new CommandManager(doc);
        doc.Add(history);
        Ciallo.Command.CommandBuffer.Begin(doc, "Mask").AddImageLayer(out var layer, doc)
            .AddLayerMask(out var mask, layer).AddStroke(out var stroke, mask)
            .SetSamples(stroke, [new(0,0),new(2,3)], [1,1], [1,1])
            .Set(mask.Get<LayerMaskSetting>().Invert, true).SelectLayers([mask]).Commit();
        DuckDbProjectSerializer.Save(data, files.Path);
        try
        {
            AppDocumentManager.Open(files.Path);
            var document = AppDocumentManager.WorkingDocument.CurrentValue;
            var copy = document.LayerOrder().Single();
            var copiedMask = copy.Mask();
            Assert.True(copiedMask.ParentLayer().IsNull);
            Assert.Equal(copy, copiedMask.OwnerOrSelf());
            Assert.Equal(copiedMask, document.Get<SelectionManager>().PrimaryLayer);
            Assert.True(copiedMask.Get<LayerMaskSetting>().Invert.Value);
            Assert.Equal(copiedMask, copiedMask.Node().Children.Single().ParentLayer());
            Assert.True(copy.Get<CommonLayerSetting>().CopySettings().Mask.Value.IsNull);
        }
        finally { AppDocumentManager.Close(); }
    }

    [Fact]
    public void DocumentBrushVisibilitySurvivesSaveAndReopeningTheWorkingDocument()
    {
        using var files = new ProjectFiles();
        using var data = CreateDocument();
        data.Document.Get<BrushManager>().StrokeBrushes.Single().Get<CommonBrushSetting>().IsVisible.Value = false;
        DuckDbProjectSerializer.Save(data, files.Path);
        try
        {
            AppDocumentManager.Open(files.Path);
            var brushes = AppDocumentManager.WorkingDocument.CurrentValue.Get<BrushManager>();
            Assert.False(brushes.StrokeBrushes.Single().Get<CommonBrushSetting>().IsVisible.Value);
            Assert.True(brushes.FillBrushes.Single().Get<CommonBrushSetting>().IsVisible.Value);
        }
        finally { AppDocumentManager.Close(); }
    }

    [Fact]
    public void Ciallo004DocumentLoadsWithDefaultColorsAndPreservesStrokeColorOnSave()
    {
        using var files = new ProjectFiles();
        using var data = DataWorld.CreateEmpty();
        var layer = Layer(data, data.Document, "Ink");
        layer.Add(new ShapeLayerSetting());
        var stroke = Shape(data, layer);
        stroke.Add(new StrokeSetting());
        DuckDbProjectSerializer.Save(data, files.Path);
        using (var db = Open(files.Path))
            Sql(db, """
                UPDATE metadata SET value = '1' WHERE key = 'format_version';
                UPDATE metadata SET value = '0.0.4' WHERE key = 'ciallo_version';
                ALTER TABLE component_DocumentSetting DROP ArtboardBounds;
                ALTER TABLE component_DocumentSetting ADD ReferenceSize STRUCT(x FLOAT, y FLOAT);
                UPDATE component_DocumentSetting SET ReferenceSize = {x: 101, y: 81};
                ALTER TABLE component_ShapeLayerSetting ADD RenderMode INTEGER DEFAULT 0;
                DROP TABLE component_ColorManager;
                DROP TABLE component_ShapeSetting;
                ALTER TABLE component_BrushManager DROP CurrentStrokeRadius;
                ALTER TABLE component_FillBrushSetting DROP ActiveBrushFlags;
                ALTER TABLE component_StrokeSetting ADD OverrideColor STRUCT(r FLOAT, g FLOAT, b FLOAT, a FLOAT);
                UPDATE component_StrokeSetting SET OverrideColor = {r: 1, g: 0.5, b: 0, a: 0.25};
                """);

        Assert.Empty(DuckDbProjectSerializer.ReadSwatches(files.Path));
        using var loaded = DuckDbProjectSerializer.Load(files.Path);
        var paper = loaded.Document.Get<DocumentSetting>().ArtboardBounds;
        Assert.Equal(Bounds2D.Centered(new(101, 81)), paper.Value);
        paper.Value = new(new(123, -5), new(260, 110));
        var colors = loaded.Document.Get<ColorManager>();
        Assert.Equal(new Vector4(0, 0, 0, 1), colors.CurrentColor.Value);
        Assert.Empty(colors.Swatches.Value);
        Assert.Equal(5.5f, loaded.Document.Get<BrushManager>().CurrentStrokeRadius.Value);
        var newPath = Path.Combine(files.Directory, "upgraded.ciallo");
        colors.Swatches.Value = [new(0, 1, 1, 1)];
        DuckDbProjectSerializer.Save(loaded, newPath);
        using (var db = Open(newPath))
        using (var command = db.CreateCommand())
        {
            command.CommandText = "SELECT value FROM metadata WHERE key = 'format_version'";
            Assert.Equal(DuckDbProjectSerializer.FormatVersion.ToString(), command.ExecuteScalar());
            command.CommandText = "SELECT value FROM metadata WHERE key = 'ciallo_version'";
            Assert.Equal(AppVersion.Release, command.ExecuteScalar());
        }
        using var reopened = DuckDbProjectSerializer.Load(newPath);
        Assert.Equal(paper.Value, reopened.Document.Get<DocumentSetting>().ArtboardBounds.Value);
        Assert.Equal(new Vector4(0, 1, 1, 1), Assert.Single(reopened.Document.Get<ColorManager>().Swatches.Value));
        var reopenedLayer = Assert.Single(reopened.Document.Get<LayerTreeNode>().Children);
        var reopenedStroke = Assert.Single(reopenedLayer.Get<LayerTreeNode>().Children);
        Assert.Equal(new Vector4(1, .5f, 0, .25f), reopenedStroke.Get<ShapeSetting>().Color.Value);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void LegacyBrushCurvesAndTexturesSurviveResaving(int version)
    {
        using var files = new ProjectFiles();
        using var data = DataWorld.CreateEmpty();
        var brush = data.World.Create();
        brush.Tag<ToSerializeTag>();
        brush.Add(new CommonBrushSetting());
        brush.Add(new StrokeBrushSetting());
        var settings = brush.Get<StrokeBrushSetting>();
        settings.StampTexture.Value = new ImageTexture(2, 1, Pixels);
        settings.Pressure2RadiusCurve.Value = [new(0, .25f), new(1, .75f)];
        data.Document.Get<BrushManager>().StrokeBrushes.Add(brush);
        DuckDbProjectSerializer.Save(data, files.Path);

        using (var db = Open(files.Path))
        {
            Sql(db, $$"""
                UPDATE metadata SET value = '{{version}}' WHERE key = 'format_version';
                DROP TABLE component_CommonBrushSetting;
                ALTER TABLE component_DocumentSetting DROP ArtboardBounds;
                ALTER TABLE component_DocumentSetting ADD ReferenceSize STRUCT(x FLOAT, y FLOAT);
                UPDATE component_DocumentSetting SET ReferenceSize = {x: 51, y: 73};
                """);
            if (version == 1)
            {
                var buffer = new ArrayBufferWriter<byte>();
                var writer = new MessagePackWriter(buffer);
                writer.Write(settings.StampTexture.Value.EncodePng());
                writer.Flush();
                Sql(db, $$$"""
                    ALTER TABLE component_StrokeBrushSetting DROP Pressure2RadiusCurve;
                    ALTER TABLE component_StrokeBrushSetting ADD Pressure2RadiusCurve
                        STRUCT(p STRUCT(x FLOAT, y FLOAT), "in" STRUCT(x FLOAT, y FLOAT), "out" STRUCT(x FLOAT, y FLOAT))[];
                    UPDATE component_StrokeBrushSetting SET StampTexture = from_hex('{{{Convert.ToHexString(buffer.WrittenSpan)}}}'),
                        Pressure2RadiusCurve = [
                            {p: {x: 0, y: 0.25}, "in": {x: 0, y: 0}, "out": {x: 0, y: 0}},
                            {p: {x: 1, y: 0.75}, "in": {x: 0, y: 0}, "out": {x: 0, y: 0}}];
                    """);
            }
        }

        using var loaded = DuckDbProjectSerializer.Load(files.Path);
        Assert.True(loaded.Document.Get<BrushManager>().StrokeBrushes.Single().Get<CommonBrushSetting>().IsVisible.Value);
        var migrated = loaded.Document.Get<BrushManager>().StrokeBrushes.Single().Get<StrokeBrushSetting>();
        var curve = migrated.Pressure2RadiusCurve.Value;
        Assert.Equal(new Vector2(0, .25f), curve[0]);
        Assert.Equal(new Vector2(1, .75f), curve[^1]);
        DuckDbProjectSerializer.Save(loaded, files.Path);
        using var reopened = DuckDbProjectSerializer.Load(files.Path);
        var saved = reopened.Document.Get<BrushManager>().StrokeBrushes.Single().Get<StrokeBrushSetting>();
        Assert.Equal(Pixels, saved.StampTexture.Value!.Pixels.ToArray());
        Assert.True(curve.AsSpan().SequenceEqual(saved.Pressure2RadiusCurve.Value.AsSpan()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("ALTER TABLE component_ShapeLayerSetting ADD RenderMode INTEGER DEFAULT 1;")]
    public void EmptyShapeLayerSurvivesResavingWithOrWithoutLegacyColumns(string legacyColumn)
    {
        using var files = new ProjectFiles();
        using var data = DataWorld.CreateEmpty();
        Layer(data, data.Document, "Ink").Add(new ShapeLayerSetting());
        DuckDbProjectSerializer.Save(data, files.Path);
        using (var db = Open(files.Path))
            Sql(db, "DELETE FROM metadata WHERE key = 'ciallo_version';" + legacyColumn);

        using var loaded = DuckDbProjectSerializer.Load(files.Path);
        DuckDbProjectSerializer.Save(loaded, files.Path);
        using (var db = Open(files.Path))
        using (var command = db.CreateCommand())
        {
            command.CommandText = "SELECT * FROM component_ShapeLayerSetting;";
            using var reader = command.ExecuteReader();
            Assert.Equal(1, reader.FieldCount);
            Assert.Equal("entity_id", reader.GetName(0));
            Assert.True(reader.Read());
        }
        using var reopened = DuckDbProjectSerializer.Load(files.Path);
        Assert.True(Assert.Single(reopened.Document.Get<LayerTreeNode>().Children).Has<ShapeLayerSetting>());
    }

    [Fact]
    public void MultipleNativeChunksPreserveEmptyArraysAndNullableStructs()
    {
        using var files = new ProjectFiles();
        using var data = DataWorld.CreateEmpty();
        for (int i = 0; i < 2051; i++)
        {
            var layer = Layer(data, data.Document, i.ToString());
            layer.Add(new FolderLayerSetting { IsCelFolder = i % 2 == 0 });
            layer.Get<CommonLayerSetting>().MarkColor.Value = i % 2 == 0 ? new Vector4(.1f, .2f, .3f, .4f) : null;
        }
        DuckDbProjectSerializer.Save(data, files.Path);
        using var loaded = DuckDbProjectSerializer.Load(files.Path);
        var children = loaded.Document.Get<LayerTreeNode>().Children;
        Assert.Equal(2051, children.Count);
        for (int i = 0; i < children.Count; i++)
        {
            Assert.Equal(i.ToString(), Name(children[i]));
            Assert.Equal(i % 2 == 0, children[i].Get<FolderLayerSetting>().Exposures is not null);
            Assert.Equal(i % 2 == 0 ? new Vector4(.1f, .2f, .3f, .4f) : (Vector4?)null,
                children[i].Get<CommonLayerSetting>().MarkColor.Value);
        }
    }

    [Fact]
    public void SampleRowsAcrossChunksKeepTheirOwnCoordinatesAndDynamics()
    {
        using var files = new ProjectFiles();
        using var data = DataWorld.CreateEmpty();
        var layer = Layer(data, data.Document, "Ink");
        layer.Add(new ShapeLayerSetting());
        for (int i = 0; i < 2051; i++)
        {
            var stroke = Shape(data, layer);
            stroke.Add(new StrokeSetting());
            var samples = stroke.Get<SampledPolyline>();
            samples.Positions.Value = [new(i, -i), new(i + 1, i)];
            samples.Radii.Value = [i, i + 1];
            if (i % 2 == 0)
            {
                samples.Tilts.Value = [new(.1f, .2f), new(.3f, .4f)];
                samples.Pressures.Value = [.25f, .75f];
            }
        }
        DuckDbProjectSerializer.Save(data, files.Path);
        using var loaded = DuckDbProjectSerializer.Load(files.Path);
        var strokes = loaded.Document.Get<LayerTreeNode>().Children.Single().Get<LayerTreeNode>().Children;
        Assert.Equal(2051, strokes.Count);
        for (int i = 0; i < strokes.Count; i++)
        {
            var expected = layer.Get<LayerTreeNode>().Children[i].Get<SampledPolyline>();
            var actual = strokes[i].Get<SampledPolyline>();
            Assert.True(expected.Positions.Value.AsSpan().SequenceEqual(actual.Positions.Value.AsSpan()));
            Assert.True(expected.Radii.Value.AsSpan().SequenceEqual(actual.Radii.Value.AsSpan()));
            Assert.True(expected.Pressures.Value.AsSpan().SequenceEqual(actual.Pressures.Value.AsSpan()));
            Assert.True(expected.Tilts.Value.AsSpan().SequenceEqual(actual.Tilts.Value.AsSpan()));
        }
    }

    internal static readonly byte[] Pixels = [25, 123, 241, 255, 151, 71, 17, 128];

    internal static DataWorld CreateDocument()
    {
        var data = DataWorld.CreateEmpty();
        var brush = data.World.Create();
        brush.Tag<ToSerializeTag>();
        brush.Add(new CommonBrushSetting());
        brush.Add(new StrokeBrushSetting());
        brush.Get<StrokeBrushSetting>().Color.Value = new(.31f, .27f, .49f, .01f);
        brush.Get<StrokeBrushSetting>().IndependentRadius.Value = 3.25f;
        brush.Get<StrokeBrushSetting>().StampTexture.Value = new(2, 1, Pixels);
        var fillBrush = data.World.Create();
        fillBrush.Tag<ToSerializeTag>();
        fillBrush.Add(new CommonBrushSetting());
        fillBrush.Add(new FillBrushSetting());
        data.Document.Get<BrushManager>().StrokeBrushes.Add(brush);
        data.Document.Get<BrushManager>().FillBrushes.Add(fillBrush);
        data.Document.Get<ColorManager>().Swatches.Value = [new(.11f, .22f, .33f, .44f), new(1, 0, 0, 1)];
        data.Document.Get<TimelineSetting>().PlaybackEnd.Value = 48;
        var track = Layer(data, data.Document, "Animation");
        track.Add(new FolderLayerSetting { IsCelFolder = true });
        var cel = Layer(data, track, "1");
        cel.Add(new FolderLayerSetting());
        track.Get<FolderLayerSetting>().Exposures!.Add(0, cel);
        track.Get<FolderLayerSetting>().Exposures!.Add(12, track);
        var ink = Layer(data, cel, "Ink");
        ink.Add(new ShapeLayerSetting());
        var fill = Layer(data, cel, "Color");
        fill.Add(new VectorFillLayerSetting());
        fill.Get<VectorFillLayerSetting>().ReferenceLayers.Add(ink);
        var stroke = Shape(data, ink);
        stroke.Add(new StrokeSetting());
        stroke.Get<StrokeSetting>().Brush.Value = brush;
        stroke.Get<ShapeSetting>().Color.Value = new(.1234567f, .2345678f, .3456789f, .5f);
        var samples = stroke.Get<SampledPolyline>();
        samples.Positions.Value = [new(0, 0), new(10, 20)];
        samples.Radii.Value = [1, 2];
        samples.Pressures.Value = [.2f, .8f];
        samples.Tilts.Value = [new(.1f, .2f), new(.3f, .4f)];
        var polygon = Shape(data, ink);
        polygon.Add(new FilledPolygonSetting());
        polygon.Get<SampledPolyline>().Positions.Value = [new(0, 0), new(1, 0), new(1, 1), new(0, 0)];
        var marker = Shape(data, fill);
        marker.Add(new VectorFillMarkerSetting());
        marker.Get<VectorFillMarkerSetting>().BrushE.Value = fillBrush;
        marker.Get<SampledPolyline>().Positions.Value = [new(5, 6)];
        var emptyTrack = Layer(data, data.Document, "Empty track");
        emptyTrack.Add(new FolderLayerSetting { IsCelFolder = true });
        var image = Layer(data, data.Document, "Image");
        image.Add(new ImageLayerSetting { Texture = { Value = new(2, 1, Pixels) } });
        image.Get<ImageLayerSetting>().ImageTransform.Value = new(2, .25f, -.5f, 3, 7, 9);
        var backgroundInk = Layer(data, data.Document, "Background ink");
        backgroundInk.Add(new ShapeLayerSetting());
        fill.Get<VectorFillLayerSetting>().ReferenceLayers.Add(backgroundInk);
        var selection = data.Document.Get<SelectionManager>();
        selection.SelectedLayers.Value = [fill, ink];
        selection.CurrentFrame.Value = 7;
        selection.WorkingStrokeBrush.Value = brush;
        selection.WorkingFillBrush.Value = fillBrush;
        return data;
    }

    private static Entity Layer(DataWorld data, Entity parent, string name)
    {
        var entity = data.World.Create();
        entity.Tag<ToSerializeTag>();
        entity.Add(new LayerTreeNode());
        entity.Add(new CommonLayerSetting());
        entity.Get<CommonLayerSetting>().Name.Value = name;
        parent.Get<LayerTreeNode>().AddChild(entity);
        return entity;
    }
    private static Entity Shape(DataWorld data, Entity parent)
    {
        var entity = data.World.Create();
        entity.Tag<ToSerializeTag>();
        entity.Add(new LayerTreeNode());
        entity.Add(new ShapeSetting());
        entity.Add(new SampledPolyline());
        parent.Get<LayerTreeNode>().AddChild(entity);
        return entity;
    }
    private static string Name(Entity entity) => entity.Get<CommonLayerSetting>().Name.Value;
    private static DuckDBConnection Open(string path)
    {
        var db = new DuckDBConnection(new DuckDBConnectionStringBuilder { DataSource = path }.ConnectionString);
        db.Open();
        return db;
    }
    private static void Sql(DuckDBConnection db, string sql)
    {
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
    private sealed class ProjectFiles : IDisposable
    {
        public string Directory { get; } = System.IO.Directory.CreateTempSubdirectory("ciallo-persistence-").FullName;
        public string Path => System.IO.Path.Combine(Directory, "drawing.ciallo");
        public void Dispose() => System.IO.Directory.Delete(Directory, recursive: true);
    }
}
