using Ciallo.Editor;
using Ciallo.Geometry;
using System.Numerics;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.UserData;
using Frent;
using R3;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class CommandHistoryTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("ciallo-history-");
    private string ProjectPath => Path.Combine(_directory.FullName, "edited.ciallo");

    [Fact]
    public void CreatingSelectingAndBranchingKeepsIdentityAndDisposesOnlyTheAbandonedBrush()
    {
        var doc = AppDocumentManager.Create("Untitled");
        var history = doc.Get<CommandManager>();
        var selection = doc.Get<SelectionManager>();
        var list = doc.Get<BrushManager>().StrokeBrushes;
        var initial = selection.WorkingStrokeBrush.Value;
        CommandBuffer.Begin(history, "use brush").AddStrokeBrush(out var ink, "Ink")
            .Set(selection.WorkingStrokeBrush, ink).Commit();
        Assert.Equal([initial, ink],list.ToArray());
        Assert.Equal(ink, selection.WorkingStrokeBrush.Value);
        AppDocumentManager.SaveAs(ProjectPath);
        Assert.False(history.DocumentModified.CurrentValue);
        history.Undo();
        Assert.True(ink.IsAlive);
        Assert.Equal(initial,selection.WorkingStrokeBrush.Value);
        Assert.Equal(initial,Assert.Single(list));
        Assert.True(history.DocumentModified.CurrentValue);
        history.Redo();
        Assert.Equal([initial, ink],list.ToArray());
        Assert.False(history.DocumentModified.CurrentValue);
        history.Undo();
        CommandBuffer.Begin(history, "alternative").AddStrokeBrush(out var other, "Other").Set(selection.WorkingStrokeBrush, other).Commit();
        Assert.False(ink.IsAlive);
        Assert.False(history.HasRedo);
        Assert.True(history.DocumentModified.CurrentValue);
        var blockedPath = Directory.CreateDirectory(Path.Combine(_directory.FullName, "occupied"));
        Assert.ThrowsAny<IOException>(() => AppDocumentManager.SaveAs(blockedPath.FullName));
        Assert.True(history.DocumentModified.CurrentValue);
        Assert.Equal(ProjectPath, doc.Get<DocumentSetting>().FilePath);
        AppDocumentManager.Save();
        var reopened = AppDocumentManager.Reload();
        Assert.False(reopened.Get<CommandManager>().HasUndo);
        Assert.Equal("Other", reopened.Get<SelectionManager>().WorkingStrokeBrush.Value.Get<StrokeBrushSetting>().Name.Value);
        Assert.Throws<ObjectDisposedException>(history.Undo);
    }

    [Fact]
    public void StrokeCreationUsesDeferredBrushAndSamplesAndSavesOnlyActiveEntities()
    {
        var doc = AppDocumentManager.Create("Ink");
        var history = doc.Get<CommandManager>();
        var selection = doc.Get<SelectionManager>();
        var layer = selection.PrimaryLayer;
        using var paint = CommandBuffer.Begin(doc, "paint");
        paint.AddStrokeBrush(out var brush, "Ink")
            .AddStroke(out var stroke, layer, brush, Vector4.One)
            .SetSamples(stroke, positions: [new(1, 2)], radii: [3])
            .SelectShapes(stroke)
            .Commit();
        Assert.Equal(stroke, Assert.Single(layer.Get<LayerTreeNode>().Children));
        Assert.Equal(stroke, Assert.Single(selection.SelectedShapes.Value));
        AppDocumentManager.SaveAs(ProjectPath);
        history.Undo();
        Assert.Empty(layer.Get<LayerTreeNode>().Children);
        Assert.Empty(selection.SelectedShapes.Value);
        AppDocumentManager.Save();
        using (var disk = DuckDbProjectSerializer.Load(ProjectPath))
            Assert.Empty(disk.Document.Get<SelectionManager>().PrimaryLayer.Get<LayerTreeNode>().Children);
        history.Redo();
        Assert.Equal(stroke, Assert.Single(layer.Get<LayerTreeNode>().Children));
        Assert.Equal(3, Assert.Single(stroke.Get<SampledPolyline>().Radii.Value));
        Assert.Equal(brush, stroke.Get<StrokeSetting>().Brush.Value);
        Assert.Contains(brush,doc.Get<BrushManager>().StrokeBrushes);
    }

    [Fact]
    public void PlaceOrdersExistingAndNewShapesAcrossLayersAndRestoresBothTrees()
    {
        var doc = AppDocumentManager.Create("Ink");
        var history = doc.Get<CommandManager>();
        var dest = doc.Get<SelectionManager>().PrimaryLayer;
        using var setup = CommandBuffer.Begin("layers");
        setup.AddStroke(out var a, dest).AddFilledPolygon(out var b, dest).AddStroke(out var c, dest)
            .AddShapeLayer(out var source).AddFilledPolygon(out var moved, source).Commit();
        using var buffer = CommandBuffer.Begin("place");
        buffer.CreateFilledPolygon(out var created).PlaceAt(dest, [c, moved, created, a, c], remainingIndex: 1).Commit();
        Assert.Equal([b, c, moved, created, a], dest.Get<LayerTreeNode>().Children);
        Assert.Empty(source.Get<LayerTreeNode>().Children);
        Assert.Equal(dest, moved.Get<LayerTreeNode>().ParentValue);
        CommandBuffer.Begin("same positions").PlaceAt(dest, [c, moved, created, a], remainingIndex: 1).Commit();
        Assert.Equal(2, history.Count);
        history.Undo();
        Assert.Equal([a, b, c], dest.Get<LayerTreeNode>().Children);
        Assert.Equal(moved, Assert.Single(source.Get<LayerTreeNode>().Children));
        Assert.False(created.Tagged<ToSerializeTag>());
        history.Redo();
        Assert.Equal([b, c, moved, created, a], dest.Get<LayerTreeNode>().Children);
        AppDocumentManager.SaveAs(ProjectPath);
    }

    [Fact]
    public void RelativePlacementUsesTheSiblingsParentAtExecutionAndKeepsBatchOrder()
    {
        var doc = AppDocumentManager.Create("Layers");
        var history = doc.Get<CommandManager>();
        using var setup = CommandBuffer.Begin(doc, "layers");
        setup.AddFolderLayer(out var source).AddFolderLayer(out var destination)
            .AddShapeLayer(out var a, source).AddShapeLayer(out var b, source)
            .AddShapeLayer(out var c, source).AddShapeLayer(out var d, source).Commit();
        using var move = CommandBuffer.Begin(doc, "move layers");
        move.AddShapeLayer(out var sibling, source)
            .Place(destination, sibling)
            .PlaceAfter(sibling, [c, b])
            .PlaceBefore(sibling, a)
            .Commit();
        Assert.Equal([a, sibling, c, b], destination.Get<LayerTreeNode>().Children);
        Assert.Equal([d], source.Get<LayerTreeNode>().Children);
        history.Undo();
        Assert.Equal([a, b, c, d], source.Get<LayerTreeNode>().Children);
        Assert.Empty(destination.Get<LayerTreeNode>().Children);
        history.Redo();
        Assert.Equal([a, sibling, c, b], destination.Get<LayerTreeNode>().Children);
    }

    [Fact]
    public void DroppingAnAdjacentBlockBackInPlacePreservesRedo()
    {
        var doc = AppDocumentManager.Create("Layers");
        var history = doc.Get<CommandManager>();
        using var setup = CommandBuffer.Begin(doc, "layers");
        setup.AddFolderLayer(out var folder)
            .AddShapeLayer(out var a, folder).AddShapeLayer(out var b, folder)
            .AddShapeLayer(out var c, folder).AddShapeLayer(out var d, folder).Commit();
        var node = folder.Get<LayerTreeNode>();
        CommandBuffer.Begin("reorder").PlaceAfter(c, b).Commit();
        Assert.Equal([a, c, b, d], node.Children);
        history.Undo();

        CommandBuffer.Begin("already here").PlaceAfter(a, [b, c]).PlaceBefore(d, [b, c]).Commit();
        Assert.Equal([a, b, c, d], node.Children);
        Assert.True(history.HasRedo);
    }

    [Fact]
    public void PlaceMovesOnlyTheOutermostSubtreeAndRollsBackInvalidDestinations()
    {
        var doc = AppDocumentManager.Create("Drawing");
        using var setup = CommandBuffer.Begin("artwork");
        setup.CreateFolderLayer(out var folder).Place(doc, folder)
            .CreateVectorFillLayer(out var fill).Place(folder, fill)
            .CreateVectorFillMarker(out var marker).Place(fill, marker)
            .AddFolderLayer(out var dest).Commit();
        var history = doc.Get<CommandManager>();
        CommandBuffer.Begin("move artwork").Place(dest, [marker, folder, fill]).Commit();
        Assert.Equal(folder, Assert.Single(dest.Get<LayerTreeNode>().Children));
        Assert.Equal(fill, Assert.Single(folder.Get<LayerTreeNode>().Children));
        Assert.Equal(marker, Assert.Single(fill.Get<LayerTreeNode>().Children));
        // Deleted descendants still have parent pointers so undo can restore the subtree.
        Assert.Throws<InvalidOperationException>(() => CommandBuffer.Begin("deleted sibling").Delete(folder).PlaceAfter(fill, doc.Get<SelectionManager>().PrimaryLayer).Commit());
        Assert.Throws<InvalidOperationException>(() => CommandBuffer.Begin("inside subtree").PlaceBefore(fill, folder).Commit());
        Assert.Throws<InvalidOperationException>(() => CommandBuffer.Begin("cycle").Place(folder, dest).Commit());
        Assert.Equal(2, history.Count);
        history.Undo();
        Assert.Equal(doc, folder.Get<LayerTreeNode>().ParentValue);
        Assert.Empty(dest.Get<LayerTreeNode>().Children);
        AppDocumentManager.SaveAs(ProjectPath);
    }

    [Fact]
    public void DocumentRetainsShapesBySettledParentLayerWithoutAnActiveTool()
    {
        var doc = AppDocumentManager.Create("Layer selection");
        var s = doc.Get<SelectionManager>();
        var a = s.PrimaryLayer;
        CommandBuffer.Begin(doc, "Shapes").AddShapeLayer(out var b, doc)
            .AddStroke(out var first, a).AddStroke(out var second, b).AddStroke(out var third, b)
            .SelectLayers([a, b]).SelectShapes(third, first, second).Commit();
        s.SelectedLayers.Value = [b, a];
        Assert.Equal([third, first, second], s.SelectedShapes.Value.ToArray());
        s.IsPlayingOrScrubbing.Value = true;
        s.SelectedLayers.Value = [];
        s.CurrentFrame.Value++;
        s.SelectedLayers.Value = [b];
        Assert.Equal([third, first, second], s.SelectedShapes.Value.ToArray());
        s.IsPlayingOrScrubbing.Value = false;
        Assert.Equal([third, second], s.SelectedShapes.Value.ToArray());
        CommandBuffer.Begin(doc, "Move to unselected layer").Place(a, third).Commit();
        Assert.Equal([second], s.SelectedShapes.Value.ToArray());
        CommandBuffer.Begin(doc, "Select both layers").SelectLayers([a, b]).Commit();
        s.SelectedShapes.Value = [second, first];
        var history = doc.Get<CommandManager>();
        history.Undo();
        Assert.Equal([second], s.SelectedShapes.Value.ToArray());
        history.Redo();
        Assert.Equal([second], s.SelectedShapes.Value.ToArray()); // Expanding the scope does not resurrect selections.
        s.SelectedLayers.Value = [];
        Assert.Empty(s.SelectedShapes.Value);
    }

    [Fact]
    public void DeletingShapesAcrossLayersRestoresTheirOrderAndBrushesInOneUndo()
    {
        using var source = DocumentPersistenceTests.CreateDocument();
        var doc = AppDocumentManager.CopyDataWorld(source);
        var selection = doc.Get<SelectionManager>();
        var layers = selection.SelectedLayers.Value;
        var fill = layers[0].Get<LayerTreeNode>();
        var ink = layers[1].Get<LayerTreeNode>();
        var marker = Assert.Single(fill.Children);
        var stroke = ink.Children[0];
        var polygon = ink.Children[1];
        var brush = stroke.Get<StrokeSetting>().Brush.Value;
        selection.SelectedShapes.Value = [stroke, marker, polygon];

        CommandBuffer.Begin("delete shapes").Delete(polygon, marker, stroke, polygon).Commit();
        Assert.Empty(ink.Children);
        Assert.Empty(fill.Children);
        Assert.Empty(selection.SelectedShapes.Value);
        Assert.Equal(layers, selection.SelectedLayers.Value);
        AppDocumentManager.SaveAs(ProjectPath);

        var history = doc.Get<CommandManager>();
        history.Undo();
        Assert.Equal([stroke, polygon], ink.Children);
        Assert.Equal(marker, Assert.Single(fill.Children));
        Assert.Equal(brush, stroke.Get<StrokeSetting>().Brush.Value);
        AppDocumentManager.Save();
        history.Redo();
        Assert.Empty(ink.Children);
        Assert.Empty(fill.Children);
    }

    [Fact]
    public void DeletingReferencedBrushRestoresItsSlotWorkingBrushAndStroke()
    {
        using var source = DocumentPersistenceTests.CreateDocument();
        var doc = AppDocumentManager.CopyDataWorld(source);
        var history = doc.Get<CommandManager>();
        var selection = doc.Get<SelectionManager>();
        var list = doc.Get<BrushManager>().StrokeBrushes;
        var brush = selection.WorkingStrokeBrush.Value;
        var ink = selection.SelectedLayers.Value[1];
        var stroke = ink.Get<LayerTreeNode>().Children[0].Get<StrokeSetting>();
        CommandBuffer.Begin(history, "copy brush").AddStrokeBrush(out var spare, at: 0, copy: brush).Commit();
        Assert.Equal([spare, brush], list);
        Assert.Equal(brush.Get<StrokeBrushSetting>().IndependentRadius.Value, spare.Get<StrokeBrushSetting>().IndependentRadius.Value);
        CommandBuffer.Begin(history, "delete").Delete(brush).Commit();
        Assert.Equal([spare], list);
        Assert.Equal(spare, selection.WorkingStrokeBrush.Value);
        Assert.True(stroke.Brush.Value.IsNull);
        AppDocumentManager.SaveAs(ProjectPath);
        history.Undo();
        Assert.Equal([spare, brush], list);
        Assert.Equal(brush, selection.WorkingStrokeBrush.Value);
        Assert.Equal(brush, stroke.Brush.Value);
        history.Redo();
        Assert.Equal([spare], list);
        Assert.True(stroke.Brush.Value.IsNull);
    }

    [Fact]
    public void MovingCelAndDeletingReferencedSubtreeRestoreExposureOrderAndSelection()
    {
        using var source = DocumentPersistenceTests.CreateDocument();
        var doc = AppDocumentManager.CopyDataWorld(source);
        var history = doc.Get<CommandManager>();
        var root = doc.Get<LayerTreeNode>();
        var track = root.Children[0];
        var cel = track.Get<LayerTreeNode>().Children[0];
        var other = root.Children[1];
        var exposure = track.Get<FolderLayerSetting>().Exposures!;
        var destExposure = other.Get<FolderLayerSetting>().Exposures!;
        var selection = doc.Get<SelectionManager>();
        var ink = selection.SelectedLayers.Value[1];
        var fill = selection.SelectedLayers.Value[0];
        var refs = fill.Get<VectorFillLayerSetting>().ReferenceLayers;
        CommandBuffer.Begin(history, "move cel").PlaceAt(other, cel, remainingIndex: 0).Commit();
        Assert.False(exposure.ContainsKey(0));
        Assert.Equal(track, exposure[12]);
        Assert.Equal(cel, destExposure[0]);
        AppDocumentManager.SaveAs(ProjectPath);
        history.Undo();
        Assert.Equal(cel, exposure[0]);
        Assert.Empty(destExposure);
        var children = ink.Get<LayerTreeNode>().Children.ToArray();
        CommandBuffer.Begin(history, "delete ink").Delete(ink).Commit();
        Assert.DoesNotContain(ink, refs);
        Assert.Equal([fill], selection.SelectedLayers.Value);
        Assert.All(children, e => Assert.False(e.Tagged<ToSerializeTag>()));
        AppDocumentManager.Save();
        history.Undo();
        Assert.Contains(ink, refs);
        Assert.Equal([fill, ink], selection.SelectedLayers.Value);
        Assert.Equal(children, ink.Get<LayerTreeNode>().Children);
        AppDocumentManager.Save();
        CommandBuffer.Begin(history, "remove cel").Delete(cel, ink).Commit();
        Assert.False(exposure.ContainsKey(0));
        AppDocumentManager.Save();
        history.Undo();
        Assert.Equal(cel, exposure[0]);
    }

    [Fact]
    public void TypedCreationUsesTheCommitTargetsDocumentEvenInsideContinuations()
    {
        var working = AppDocumentManager.Create("Working");
        using var other = DataWorld.CreateEmpty();
        using var history = new CommandManager(other.Document);
        using var buffer = CommandBuffer.Begin(history, "paint");
        buffer.AddFillBrush(out var brush, "Paint")
            .AddFolderLayer(out var folder, isCelFolder: true)
            .AddVectorFillLayer(out var fill, folder)
            .AddVectorFillMarker(out var marker, fill, brush)
            .SelectLayers([fill])
            .SelectShapes(marker)
            .Then(child => child
                .AddShapeLayer(out var ink, folder)
                .AddFilledPolygon(out var shape, ink, brush)
                .SetSamples(shape, positions: [new(1, 2)]))
            .AddImageLayer(folder)
            .Commit();
        Assert.Equal(folder, Assert.Single(other.Document.Get<LayerTreeNode>().Children));
        var children = folder.Get<LayerTreeNode>().Children;
        Assert.Equal(marker, Assert.Single(other.Document.Get<SelectionManager>().SelectedShapes.Value));
        Assert.Equal(brush, Assert.Single(other.Document.Get<BrushManager>().FillBrushes));
        Assert.Equal(marker, Assert.Single(children[0].Get<LayerTreeNode>().Children));
        Assert.Equal(brush, marker.Get<VectorFillMarkerSetting>().BrushE.Value);
        var polygon = Assert.Single(children[1].Get<LayerTreeNode>().Children);
        Assert.Equal(brush, polygon.Get<FilledPolygonSetting>().BrushE.Value);
        Assert.Equal([new Vector2(1, 2)], polygon.Get<SampledPolyline>().Positions.Value);
        Assert.True(children[2].Has<ImageLayerSetting>());
        Assert.Equal(0, working.Get<CommandManager>().Count);
        history.Undo();
        Assert.Empty(other.Document.Get<LayerTreeNode>().Children);
        Assert.Empty(other.Document.Get<BrushManager>().FillBrushes);
        history.Redo();
        Assert.Equal(folder, Assert.Single(other.Document.Get<LayerTreeNode>().Children));
        DocumentDataValidation.Validate(other);
    }

    [Fact]
    public void MixedDeleteRestoresOverlappingSubtreesPaletteAndSurvivingReferencesInOneUndo()
    {
        using var source = DocumentPersistenceTests.CreateDocument();
        var doc = AppDocumentManager.CopyDataWorld(source);
        var history = doc.Get<CommandManager>();
        var selection = doc.Get<SelectionManager>();
        var ink = selection.SelectedLayers.Value[1];
        var fill = selection.PrimaryLayer;
        var stroke = ink.Get<LayerTreeNode>().Children[0];
        var marker = Assert.Single(fill.Get<LayerTreeNode>().Children).Get<VectorFillMarkerSetting>();
        var brush = selection.WorkingFillBrush.Value;
        var palette = doc.Get<BrushManager>().FillBrushes;
        CommandBuffer.Begin("spare").AddFillBrush("spare").Commit();
        var spare = palette[1];
        List<Entity> targets = [brush, stroke, ink, spare, stroke, ink];

        CommandBuffer.Begin("delete").Delete(targets).Commit();
        Assert.Equal(2, history.Count);
        Assert.Empty(palette);
        Assert.True(selection.WorkingFillBrush.Value.IsNull);
        Assert.True(marker.BrushE.Value.IsNull);
        Assert.False(stroke.Tagged<ToSerializeTag>());
        Assert.DoesNotContain(ink, fill.Get<VectorFillLayerSetting>().ReferenceLayers);
        history.Undo();
        Assert.Equal([brush, spare], palette);
        Assert.Equal(brush, selection.WorkingFillBrush.Value);
        Assert.Equal(brush, marker.BrushE.Value);
        Assert.Equal(stroke, ink.Get<LayerTreeNode>().Children[0]);
        Assert.Contains(ink, fill.Get<VectorFillLayerSetting>().ReferenceLayers);
        history.Redo();
        AppDocumentManager.SaveAs(ProjectPath);
    }

    [Fact]
    public void ContinuousEditsRespectPropertyIdentityAndSavepointsAndKeepRedoOnNoOp()
    {
        using var history = new CommandManager();
        using var a = new ReactiveProperty<int>(0);
        using var b = new ReactiveProperty<int>(0);
        void Set(ReactiveProperty<int> target, int value) => CommandBuffer.Begin(history, "radius").Set(target, value).Commit(CommitPolicy.Coalesce("drag"));
        Set(a, 1); Set(a, 2); Set(b, 3);
        Assert.Equal(2, history.Count);
        history.Undo();
        Assert.Equal(0, b.Value);
        Set(a, 2);
        Assert.True(history.HasRedo);
        history.OnSave();
        Set(a, 4);
        history.Undo();
        Assert.False(history.DocumentModified.CurrentValue);
        Assert.Equal(2, a.Value);
        history.Undo();
        Assert.Equal(0, a.Value);
        history.Redo();
        Assert.Equal(2, a.Value);
        CommandBuffer.Begin(history, "frame").Set(a, 3).Commit(CommitPolicy.Group("timeline"));
        CommandBuffer.Begin(history, "layers").Set(b, 4).Commit(CommitPolicy.Group("timeline"));
        history.Undo();
        Assert.Equal((2, 0), (a.Value, b.Value));
        history.Redo();
        Assert.Equal((3, 4), (a.Value, b.Value));
        CommandBuffer.Begin(history, "rename").Set(a, 7).Commit();
        CommandBuffer.Begin(history, "select").Set(b, 9).Commit(CommitPolicy.Latest);
        history.Undo();
        Assert.Equal((3, 4), (a.Value, b.Value));
    }

    [Fact]
    public void FailedCompositeAndCancelledPreviewPreserveRedoAndOldDocument()
    {
        var doc = AppDocumentManager.Create("test");
        var history = doc.Get<CommandManager>();
        var settings = doc.Get<DocumentSetting>();
        CommandBuffer.Begin(history, "size").Set(settings.ArtboardBounds, Bounds2D.Centered(new(10, 20))).Commit();
        history.Undo();
        var original = settings.ArtboardBounds.Value;
        using (var preview = history.Preview(settings.ArtboardBounds, "resize"))
        {
            preview.Update(Bounds2D.Centered(new(3, 4)));
            Assert.Throws<InvalidOperationException>(() => AppDocumentManager.SaveAs(ProjectPath));
        }
        Assert.Equal(original, settings.ArtboardBounds.Value);
        Assert.True(history.HasRedo);
        using var invalid = CommandBuffer.Begin(history, "invalid");
        invalid.AddStrokeBrush(out var abandoned, "brush").AddStroke(doc, abandoned);
        Assert.Throws<InvalidOperationException>(() => invalid.Commit());
        Assert.False(abandoned.IsAlive);
        Assert.Equal(doc.Get<SelectionManager>().WorkingStrokeBrush.Value, Assert.Single(doc.Get<BrushManager>().StrokeBrushes));
        Assert.True(history.HasRedo);
        var events = new List<Bounds2D>();
        using var subscription = settings.ArtboardBounds.Subscribe(events.Add);
        var end = Bounds2D.Centered(new(30, 40));
        using var live = history.Preview(settings.ArtboardBounds, "resize");
        live.Update(end);
        live.Commit();
        Assert.Equal([original, end], events);
        history.Undo();
        Assert.Equal(original, settings.ArtboardBounds.Value);
        history.Redo();
        Assert.Equal(end, settings.ArtboardBounds.Value);
    }

    [Fact]
    public void ZeroHistoryLimitTransfersCreatedEntitiesAndReclaimsDeletedSubtrees()
    {
        int original = Global.AppPreference.CommandHistoryLimit.Value;
        try
        {
            Global.AppPreference.CommandHistoryLimit.Value = 0;
            var doc = AppDocumentManager.Create("test");
            var history = doc.Get<CommandManager>();
            var selection = doc.Get<SelectionManager>();
            CommandBuffer.Begin(history, "brush").AddStrokeBrush(out var brush, "Ink").Set(selection.WorkingStrokeBrush, brush).Commit();
            Assert.True(selection.WorkingStrokeBrush.Value.IsAlive);
            var folder = doc.Get<LayerTreeNode>().Children[0];
            var descendant = selection.PrimaryLayer;
            CommandBuffer.Begin(history, "delete").Delete(folder).Commit();
            Assert.False(folder.IsAlive);
            Assert.False(descendant.IsAlive);
            Assert.False(history.HasUndo);
            AppDocumentManager.SaveAs(ProjectPath);
        }
        finally { Global.AppPreference.CommandHistoryLimit.Value = original; }
    }

    public void Dispose()
    {
        AppDocumentManager.Close();
        _directory.Delete(recursive: true);
    }
}
