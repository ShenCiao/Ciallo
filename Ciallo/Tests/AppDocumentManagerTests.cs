using Avalonia.Headless.XUnit;
using Ciallo.Editor;
using Ciallo.Geometry;
using System.Numerics;
using Ciallo.Data;
using Frent;
using R3;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class AppDocumentManagerTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("ciallo-working-");

    [AvaloniaFact]
    public async Task OpeningRestoresReferenceBoundariesAndReloadCannotPublishTheOldDocument()
    {
        var path = Path.Combine(_directory.FullName, "topology.ciallo");
        using (var source = DocumentPersistenceTests.CreateDocument()) DuckDbProjectSerializer.Save(source, path);
        var doc = AppDocumentManager.Open(path);
        var fill = doc.Get<SelectionManager>().PrimaryLayer;
        // The restored marker subscribed during Open, before the cel's forward references were fixed up.
        var ready = LayerStrokeTopology.For(fill);
        Assert.Null(ready.CurrentValue);
        var shapeLayer = doc.Get<SelectionManager>().SelectedLayers.Value[1];
        var versions = await Task.WhenAll(LayerStrokeTopologyTests.Settled(fill), LayerStrokeTopologyTests.Settled(shapeLayer));
        var stroke = shapeLayer.Node().Children[0];
        Assert.All(versions, map => Assert.Equal([LayerStrokeTopology.SourceId(stroke)], map.SourceIds));
        stroke.Get<SampledPolyline>().Positions.Value = [];
        var next = AppDocumentManager.Reload(); // Disposes both layers with unapplied changes.
        var restored = await LayerStrokeTopologyTests.Settled(next.Get<SelectionManager>().PrimaryLayer);
        Assert.Equal(1,restored.SourceCount);
        Assert.All(versions, map => Assert.Throws<ObjectDisposedException>(() => map.Locate(default)));
        Assert.Null(ready.CurrentValue);
    }

    [Fact]
    public void OpenRebuildsAnIndependentDocumentThatCanBeEditedSavedAndReloaded()
    {
        var path = Path.Combine(_directory.FullName, "mixed.ciallo");
        Guid id;
        using (var source = DocumentPersistenceTests.CreateDocument())
        {
            var root = source.Document;
            id = root.Get<DocumentSetting>().DocumentId.Value;
            root.Get<DocumentSetting>().BackgroundColor.Value = new(.1f, .2f, .3f, .4f);
            root.Get<TimelineSetting>().OnionSkinOffsets.Value = [-2, 3];
            DuckDbProjectSerializer.Save(source, path);
        }
        var document = AppDocumentManager.Open(path);
        var children = document.Get<LayerTreeNode>().Children;
        var track = children[0];
        var cel = track.Get<LayerTreeNode>().Children[0];
        var ink = cel.Get<LayerTreeNode>().Children[0];
        var fill = cel.Get<LayerTreeNode>().Children[1];
        Assert.Equal(cel, track.Get<FolderLayerSetting>().Exposures![0]);
        Assert.Equal(track, track.Get<FolderLayerSetting>().Exposures![12]);
        Assert.True(fill.Get<VectorFillLayerSetting>().ReferenceLayers.SetEquals([ink, children[3]]));
        var selection = document.Get<SelectionManager>();
        Assert.Equal([fill, ink], selection.SelectedLayers.Value);
        Assert.Equal(7, selection.CurrentFrame.Value);
        var brushes = document.Get<BrushManager>();
        Assert.Equal(brushes.StrokeBrushes.Single(), selection.WorkingStrokeBrush.Value);
        Assert.Equal(brushes.FillBrushes.Single(), selection.WorkingFillBrush.Value);
        Assert.Equal([-2, 3], document.Get<TimelineSetting>().OnionSkinOffsets.Value);
        var stroke = ink.Node().Children[0];
        Assert.Equal(selection.WorkingStrokeBrush.Value, stroke.Get<StrokeSetting>().Brush.Value);
        Assert.Equal(selection.WorkingFillBrush.Value, fill.Node().Children[0].Get<VectorFillMarkerSetting>().BrushE.Value);
        Assert.True(ink.Node().Children[1].Get<FilledPolygonSetting>().BrushE.Value.IsNull);
        Assert.Empty(children[1].Get<FolderLayerSetting>().Exposures!);
        Assert.Equal(new Vector4(.1234567f, .2345678f, .3456789f, .5f), stroke.Get<ShapeSetting>().Color.Value);
        var image = children[2].Get<ImageLayerSetting>();
        Assert.Equal(new Matrix3x2(2, .25f, -.5f, 3, 7, 9), image.ImageTransform.Value);
        Assert.Equal(DocumentPersistenceTests.Pixels, image.Texture.Value!.Pixels.ToArray());
        Assert.Equal(DocumentPersistenceTests.Pixels, selection.WorkingStrokeBrush.Value.Get<StrokeBrushSetting>().StampTexture.Value!.Pixels.ToArray());
        Assert.Equal(new Vector4(.1f, .2f, .3f, .4f), document.Get<DocumentSetting>().BackgroundColor.Value);

        stroke.Get<SampledPolyline>().Positions.Value = [new(0, 0), new(20, 40)];
        AppDocumentManager.Save();
        var reopened = AppDocumentManager.Reload();
        Assert.False(document.IsAlive);
        var reopenedInk = reopened.Get<SelectionManager>().SelectedLayers.Value[1];
        Assert.Equal(new Vector2(20, 40), reopenedInk.Node().Children[0].Get<SampledPolyline>().Positions.Value[1]);
        Assert.Equal(id, reopened.Get<DocumentSetting>().DocumentId.Value);
    }

    [Fact]
    public void SaveAsCommitsIdentityAndPathOnlyAfterTheFileIsWritten()
    {
        var originalPath = Path.Combine(_directory.FullName, "first.ciallo");
        var copyPath = Path.Combine(_directory.FullName, "second.ciallo");
        var document = AppDocumentManager.Create("Untitled", new(800, 600));
        var settings = document.Get<DocumentSetting>();
        AppDocumentManager.SaveAs(originalPath);
        var originalId = settings.DocumentId.Value;
        AppDocumentManager.SaveAs(copyPath);
        var copyId = settings.DocumentId.Value;
        Assert.NotEqual(originalId, copyId);
        Assert.Equal(copyPath, settings.FilePath);
        var goodBytes = File.ReadAllBytes(copyPath);
        var names = new List<string>();
        using var subscription = settings.Name.Subscribe(names.Add);
        document.Get<ColorManager>().CurrentColor.Value = new(float.NaN, 0, 0, 1);
        Assert.Throws<InvalidDataException>(() => AppDocumentManager.SaveAs(copyPath));
        Assert.Throws<InvalidDataException>(() => AppDocumentManager.SaveAs(Path.Combine(_directory.FullName, "failed.ciallo")));
        Assert.Equal(["second"], names);
        Assert.Equal(copyId, settings.DocumentId.Value);
        Assert.Equal(copyPath, settings.FilePath);
        Assert.Equal(goodBytes, File.ReadAllBytes(copyPath));
        Assert.Equal(2, _directory.GetFiles().Length);

        using var first = DuckDbProjectSerializer.Load(originalPath);
        Assert.Equal(originalId, first.Document.Get<DocumentSetting>().DocumentId.Value);
        Assert.Equal("first", first.Document.Get<DocumentSetting>().Name.Value);
        var reloaded = AppDocumentManager.Reload().Get<DocumentSetting>();
        Assert.Equal(copyId, reloaded.DocumentId.Value);
        Assert.Equal("second", reloaded.Name.Value);
        Assert.Equal(new Vector2(800, 600), reloaded.ArtboardBounds.Value.Size);
    }

    [Fact]
    public void NewDocumentSizeLimitDoesNotCropOrRejectLargerSavedDocuments()
    {
        var limit = new Vector2(16384);
        var created = AppDocumentManager.Create("at limit", limit);
        Assert.Equal(limit, created.Get<DocumentSetting>().ArtboardBounds.Value.Size);
        Assert.Throws<ArgumentOutOfRangeException>(() => AppDocumentManager.Create("too wide", new Vector2(16385, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => AppDocumentManager.Create("too tall", new Vector2(1, 16385)));

        var large = new Vector2(32768, 512);
        var path = Path.Combine(_directory.FullName, "large.ciallo");
        using (var old = DocumentPersistenceTests.CreateDocument())
        {
            old.Document.Get<DocumentSetting>().ArtboardBounds.Value = Bounds2D.Centered(large);
            DuckDbProjectSerializer.Save(old, path);
        }
        Assert.Equal(large, AppDocumentManager.Open(path).Get<DocumentSetting>().ArtboardBounds.Value.Size);
    }

    public void Dispose()
    {
        AppDocumentManager.Close();
        _directory.Delete(recursive: true);
    }
}
