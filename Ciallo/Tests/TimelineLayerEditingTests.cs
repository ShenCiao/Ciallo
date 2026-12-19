using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Skia.Helpers;
using SkiaSharp;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Editor;
using Ciallo.GuiControl;
using Frent;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class TimelineLayerEditingTests : IDisposable
{
    private readonly Entity _document = AppDocumentManager.Create("Timeline");

    public void Dispose() => AppDocumentManager.Close();

    [AvaloniaFact]
    public void LayerPanelChoosesActualMaskAndExtendsSelectionDownTheClickedColumn()
    {
        using var panels = new DocumentPanels(_document);
        var actions = panels.Actions;
        actions.Begin("Layers").AddShapeLayer(out var bottom, _document).AddLayerMask(out var a, bottom)
            .AddShapeLayer(out var middle, _document).AddShapeLayer(out var top, _document)
            .AddLayerMask(out var b, top).Commit();
        var window = new Window { Width = 310, Height = 650, Content = panels.LayerPanel };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var blocks = panels.Layers.GetVisualDescendants().OfType<LayerRow>()
                .ToDictionary(r => r.Layer, r => r.Children.OfType<LayerBlock>().Single());
            void Click(Control control, RawInputModifiers modifiers = RawInputModifiers.None)
            {
                var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
                window.MouseDown(point, MouseButton.Left, modifiers);
                window.MouseUp(point, MouseButton.Left, modifiers);
                Dispatcher.UIThread.RunJobs();
            }
            Click(blocks[top].NameArea);
            Click(blocks[bottom].NameArea, RawInputModifiers.Shift);
            Assert.Equal([top, middle, bottom], actions.Selection.SelectedLayers.Value);
            Click(blocks[top].Mask);
            Assert.Equal([b], actions.Selection.SelectedLayers.Value);
            Click(blocks[top].NameArea, RawInputModifiers.Control);
            Assert.Equal([b, top], actions.Selection.SelectedLayers.Value);
            Click(blocks[bottom].Mask, RawInputModifiers.Shift);
            Assert.Equal([b, a], actions.Selection.SelectedLayers.Value);
            Click(panels.LayerPanel.MaskInvert);
            Assert.True(a.Get<LayerMaskSetting>().Invert.Value && b.Get<LayerMaskSetting>().Invert.Value);
            actions.History.Undo();
            Dispatcher.UIThread.RunJobs();
            Assert.False(panels.LayerPanel.MaskInvert.IsChecked);
            Assert.True(actions.History.HasRedo);
            Click(blocks[top].Mask, RawInputModifiers.Control);
            Assert.Equal([a], actions.Selection.SelectedLayers.Value);
            Click(panels.LayerPanel.MaskSolo);
            Assert.True(actions.Selection.Solo.Value);
            Click(panels.LayerPanel.MaskEnabled);
            Assert.False(a.Get<LayerMaskSetting>().Enabled.Value);
            Assert.True(b.Get<LayerMaskSetting>().Enabled.Value);
        }
        finally { window.Close(); }
    }

    [Fact]
    public void NewCelOnlyRemapsFillReferencesToShapeLayersAndKeepsExternalReferences()
    {
        var actions = new LayerActions(_document);
        actions.Begin("Setup").AddShapeLayer(out var external, _document)
            .AddFolderLayer(out var track, _document, true).AddFolderLayer(out var cel, track)
            .AddFolderLayer(out var group, cel).AddShapeLayer(out var ink, cel).AddShapeLayer(out var other, cel)
            .AddVectorFillLayer(out var fill, cel)
            .Set(group.Get<CommonLayerSetting>().Name, "Ink").Set(ink.Get<CommonLayerSetting>().Name, "Ink")
            .Set(external.Get<CommonLayerSetting>().Name, "Other").Set(other.Get<CommonLayerSetting>().Name, "Other")
            .Include(fill.Get<VectorFillLayerSetting>().ReferenceLayers, ink)
            .Include(fill.Get<VectorFillLayerSetting>().ReferenceLayers, external)
            .Put(track.Get<FolderLayerSetting>().Exposures!, 1, cel).Commit();

        actions.NewCel(track, 5);
        var children = track.Exposed(5).Node().Children;
        var copy = children.Single(e => e.Has<VectorFillLayerSetting>());
        var references = copy.Get<VectorFillLayerSetting>().ReferenceLayers;
        Assert.Contains(external, references);
        var representative = children.Single(e => e.LayerName() == "Ink");
        Assert.Equal(representative.Has<ShapeLayerSetting>(), references.Contains(representative));
        Assert.All(references, e => Assert.True(e.Has<ShapeLayerSetting>() && (e == external || e == representative)));
    }

    [AvaloniaFact]
    public void DuplicateCelCopiesOwnedPaintAndRemapsFillReferences()
    {
        var actions = new LayerActions(_document);
        actions.Begin("Setup").AddFolderLayer(out var track, _document, true).AddFolderLayer(out var cel, track)
            .AddShapeLayer(out var ink, cel).AddVectorFillLayer(out var fill, cel)
            .Include(fill.Get<VectorFillLayerSetting>().ReferenceLayers, ink)
            .AddLayerMask(out var mask, ink).AddStroke(out var stroke, mask)
            .SetSamples(stroke, [new(0, 0), new(1, 1)], [1, 1])
            .Put(track.Get<FolderLayerSetting>().Exposures!, 1, cel).SelectLayers([mask], true).Commit();
        actions.DuplicateCel(track, 1);
        var copy = track.Exposed(actions.Frame);
        var copiedInk = copy.Node().Children[0];
        var copiedFill = copy.Node().Children[1];
        var copiedMask = copiedInk.Mask();
        Assert.Equal([copiedInk], copiedFill.Get<VectorFillLayerSetting>().ReferenceLayers);
        Assert.NotEqual(stroke, copiedMask.Node().Children.Single());
        Assert.Equal(copiedMask, actions.Selection.PrimaryLayer);
        actions.History.Undo();
        Assert.Equal([cel], track.Node().Children);
        Assert.Equal(mask, actions.Selection.PrimaryLayer);
        actions.History.Redo();
        actions.SetMask(true, true);
        Assert.True(copiedMask.Get<LayerMaskSetting>().Invert.Value);
        Assert.False(mask.Get<LayerMaskSetting>().Invert.Value);
    }

    [AvaloniaFact]
    public void CopyAndClearMaskKeepOriginalPaintAndUnrelatedSelectionsIntact()
    {
        var actions = new LayerActions(_document);
        var source = actions.Selection.PrimaryLayer;
        actions.Begin("Setup").AddLayerMask(out var mask, source)
            .Set(mask.Get<LayerMaskSetting>().Enabled, false).Set(mask.Get<LayerMaskSetting>().Invert, true)
            .AddStroke(out var stroke, mask).SetSamples(stroke, [new(0, 0), new(2, 3)], [1, 1])
            .AddFilledPolygon(out var fill, mask).SetSamples(fill, [new(0, 0), new(0, 4), new(4, 4)])
            .AddShapeLayer(out var target, _document).AddStroke(out var ink, target)
            .SetSamples(ink, [new(1, 0), new(0, 1)], [1, 1]).SelectLayers([mask]).Commit();

        actions.CopyMaskHere(target);
        var copy = target.Mask();
        Assert.Equal(copy, actions.Selection.PrimaryLayer);
        Assert.Equal(target, copy.OwnerOrSelf());
        var paint = copy.Node().Children.ToArray();
        Assert.Equal(2, paint.Length);
        Assert.DoesNotContain(stroke, paint);
        Assert.DoesNotContain(fill, paint);
        actions.History.Undo();
        Assert.True(target.Mask().IsNull);
        Assert.Equal(mask, actions.Selection.PrimaryLayer);
        actions.History.Redo();

        actions.Begin("Select").SelectLayers([copy, target]).SelectShapes(paint[0], ink).Commit();
        new MaskMenuActions(actions, copy).Clear();
        Assert.Equal(copy, target.Mask());
        Assert.False(copy.Get<LayerMaskSetting>().Enabled.Value);
        Assert.True(copy.Get<LayerMaskSetting>().Invert.Value);
        Assert.Empty(copy.Node().Children);
        Assert.Equal([ink], target.Node().Children);
        Assert.Equal([ink], actions.Selection.SelectedShapes.Value.ToArray());
        actions.History.Undo();
        Assert.Equal(paint, copy.Node().Children.ToArray());
        Assert.Equal([paint[0], ink], actions.Selection.SelectedShapes.Value.ToArray());
        actions.History.Redo();
        Assert.Empty(copy.Node().Children);
        Assert.Equal(mask, source.Mask());
        Assert.Equal([stroke, fill], mask.Node().Children);
    }

    [AvaloniaFact]
    public void MovingMaskAcrossTracksKeepsOwnershipAndEditingContextConsistent()
    {
        var actions = new LayerActions(_document);
        var source = actions.Selection.PrimaryLayer;
        actions.Begin("Setup").AddFolderLayer(out var target, _document, isCelFolder: true)
            .AddLayerMask(out var mask, source).AddStroke(out var stroke, mask)
            .SetSamples(stroke, [new(0, 0), new(3, 0)], [1, 1]).SelectLayers([mask]).SelectShapes(stroke).Commit();
        actions.Timeline.OnionSkinEnabled.Value = true;
        using var canvas = new DocumentCanvas(_document);

        actions.MoveMaskHere(target);
        Check(target, source);
        actions.History.Undo();
        Check(source, target);
        actions.History.Redo();
        Check(target, source);

        void Check(Entity owner, Entity other)
        {
            Assert.True(other.Mask().IsNull);
            Assert.Equal(mask, owner.Mask());
            Assert.Equal(owner, mask.OwnerOrSelf());
            Assert.Equal([stroke], mask.Node().Children);
            var layers = actions.Selection.SelectedLayers.Value;
            Assert.All(layers, layer => Assert.Contains(layer, _document.LayerOrderWithMasks()));
            Assert.All(actions.Selection.SelectedShapes.Value, shape => Assert.Contains(shape.ParentLayer(), layers));
            Assert.Equal(actions.ActiveTrack, canvas.Viewport!.OnionSkin?.Track ?? Entity.Null);
        }
    }

    [AvaloniaFact]
    public void MaskFollowsCelSelectionAndSurvivesMergeAndDeletionUndo()
    {
        var actions = new LayerActions(_document);
        actions.Begin("Setup").AddFolderLayer(out var track, _document, true)
            .AddFolderLayer(out var cel, track).AddShapeLayer(out var layer, cel)
            .Put(track.Get<FolderLayerSetting>().Exposures!, 1, cel)
            .Set(layer.Get<CommonLayerSetting>().Name, "Ink")
            .AddLayerMask(out var mask, layer).AddStroke(out var stroke, mask)
            .SetSamples(stroke, [new(0,0),new(2,3)], [2,2]).SelectLayers([mask, layer], true).Commit();
        actions.SetMask(true, true);
        actions.NewCel(track, 5);
        var next = track.Exposed(5).Node().Children.Single();
        Assert.NotEqual(mask, next.Mask());
        Assert.Equal([next.Mask(), next], actions.Selection.SelectedLayers.Value);
        Assert.Empty(next.Mask().Node().Children);
        Assert.True(next.Mask().Get<LayerMaskSetting>().Invert.Value);
        actions.Navigate(1);
        Assert.Equal([mask, layer], actions.Selection.SelectedLayers.Value);
        actions.Begin("Add").AddShapeLayer(out var other, cel).Commit();
        actions.Structure("Merge Layers", [other, layer]);
        Assert.Equal(other, mask.OwnerOrSelf());
        Assert.Equal(mask, other.Mask());
        actions.History.Undo();
        Assert.Equal(layer, mask.OwnerOrSelf());
        Assert.True(other.Mask().IsNull);
        actions.Begin("Remove mask").Delete(mask).Commit();
        Assert.True(layer.Mask().IsNull);
        Assert.True(layer.Tagged<ToSerializeTag>());
        Assert.False(stroke.Tagged<ToSerializeTag>());
        actions.History.Undo();
        Assert.Equal(mask, layer.Mask());
        actions.Begin("Remove both").Delete(layer, mask).Commit();
        Assert.False(stroke.Tagged<ToSerializeTag>());
        actions.History.Undo();
        Assert.Equal(layer, mask.OwnerOrSelf());
        Assert.Equal(stroke, mask.Node().Children.Single());
    }

    [AvaloniaFact]
    public void LayerPanelCanScrollPastTheLastLayerAndDropAtTheDocumentRoot()
    {
        using var panels = new DocumentPanels(_document);
        using var setup = panels.Actions.Begin("Fill layer list");
        for (int i = 0; i < 24; ++i) setup.AddShapeLayer(out _, _document);
        setup.Commit();
        var tree = panels.Layers;
        var window = new Window { Width = 300, Height = 320, Content = panels.LayerPanel };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            tree.ScrollToEnd();
            window.UpdateLayout();
            Assert.True(tree.Offset.Y > 0);
            var last = tree.GetVisualDescendants().OfType<LayerRow>().Last();
            var bottom = last.TranslatePoint(new Point(0, last.Bounds.Height), tree)!.Value.Y;
            Assert.True(tree.Padding.Bottom > 0);
            Assert.Equal(tree.Padding.Bottom, tree.Viewport.Height - bottom, 1);
            var slot = tree.ImageSlotAt(new Point(1, bottom + tree.Padding.Bottom / 2));
            Assert.Equal(_document, slot!.Value.Parent);
            Assert.True(slot.Value.Sibling.IsNull);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false, 240)]
    [InlineData(true, 850)]
    public async Task DropLineAtEndOfFolderShowsWhichParentWillReceiveTheLayer(bool timeline, int width)
    {
        using var panels = new DocumentPanels(_document);
        panels.Actions.Begin("Setup").AddShapeLayer(out var source, _document)
            .AddShapeLayer(out var sibling, _document).AddFolderLayer(out var folder, _document)
            .AddShapeLayer(out var child, folder).Commit();
        folder.Get<FolderLayerSetting>().IsExpanded.Value = true;
        var tree = timeline ? panels.Tracks : panels.Layers;
        var window = new Window { Width = width, Height = 550, Content = timeline ? panels.Timeline : panels.LayerPanel };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var blocks = tree.GetVisualDescendants().OfType<LayerRow>().Where(r => r.Archetype == null)
                .ToDictionary(r => r.Layer, r => r.GetVisualDescendants().OfType<LayerBlock>().Single());
            var hint = tree.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "DropHint");
            var name = blocks[source].NameArea;
            window.MouseDown(name.TranslatePoint(new Point(name.Bounds.Width / 2, name.Bounds.Height / 2), window)!.Value, MouseButton.Left);
            Point Edge(Entity layer, bool below) => blocks[layer].TranslatePoint(
                new Point(1, below ? blocks[layer].Bounds.Height - 1 : 1), window)!.Value;
            Rect Preview(Point point)
            {
                window.MouseMove(point, RawInputModifiers.LeftMouseButton);
                window.UpdateLayout();
                Assert.True(hint.IsVisible);
                return new Rect(hint.TranslatePoint(default, window)!.Value, hint.Bounds.Size);
            }

            var outside = Preview(Edge(folder, true));
            Assert.Equal(Preview(Edge(sibling, false)), outside);
            var inside = Preview(Edge(child, true));
            Assert.Equal(outside.Y, inside.Y);
            Assert.InRange(inside.Center.Y, Edge(child, true).Y, Edge(sibling, false).Y);
            Assert.Equal(blocks[folder].Fold.TranslatePoint(default, window)!.Value.X, outside.X);
            Assert.Equal(blocks[folder].Indent.IndentWidth, inside.X - outside.X);
            Assert.Equal(blocks[folder].TranslatePoint(new Point(blocks[folder].Bounds.Width, 0), window)!.Value.X, inside.Right);
            var highlight = (Color)window.FindResource("UI.Highlight")!;
            var expected = new SKColor(highlight.R, highlight.G, highlight.B, highlight.A);
            using var pixels = new SKBitmap((int)inside.Width, (int)inside.Height);
            using var canvas = new SKCanvas(pixels);
            await DrawingContextHelper.RenderAsync(canvas, hint, new Rect(hint.Bounds.Size), new Vector(96, 96));
            Assert.Equal(expected, pixels.GetPixel(pixels.Width / 2, pixels.Height / 2));
            window.MouseUp(Edge(child, true), MouseButton.Left);
            Assert.Equal(folder, source.ParentLayer());
            Assert.Equal(source, folder.Node().Children[0]);
            Assert.False(hint.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SwitchingBetweenLayersWithEqualOpacityDiscardsUncommittedText()
    {
        using var panels = new DocumentPanels(_document);
        var actions = panels.Actions;
        var panel = panels.LayerPanel;
        var window = new Window { Content = panel };
        try
        {
            window.Show();
            var first = actions.Selection.PrimaryLayer;
            actions.Begin("Setup").AddShapeLayer(out var second, first.ParentLayer()).Commit();
            actions.Selection.SelectedLayers.Value = [first];
            Dispatcher.UIThread.RunJobs();
            int baseline = actions.History.Count;
            var text = panel.OpacitySlider.GetVisualDescendants().OfType<TextBox>().Single();
            text.Focus();
            text.Text = "0";
            actions.Selection.SelectedLayers.Value = [second];
            panel.Blend.Focus(); // The deferred panel refresh has not run yet.
            Assert.Equal(1f, first.Get<CommonLayerSetting>().Opacity.Value);
            Assert.Equal(1f, second.Get<CommonLayerSetting>().Opacity.Value);
            Assert.Equal(baseline, actions.History.Count);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ChoosingPrimaryBlendModeAppliesItToMixedLayersAsOneEdit()
    {
        using var panels = new DocumentPanels(_document);
        var actions = panels.Actions;
        var panel = panels.LayerPanel;
        var window = new Window { Content = panel };
        try
        {
            window.Show();
            var primary = actions.Selection.PrimaryLayer;
            actions.Begin("Setup").AddShapeLayer(out var other, primary.ParentLayer()).Commit();
            var first = primary.Get<CommonLayerSetting>().BlendMode;
            var second = other.Get<CommonLayerSetting>().BlendMode;
            first.Value = LayerBlendMode.Add;
            second.Value = LayerBlendMode.Multiply;
            actions.Selection.SelectedLayers.Value = [primary, other];
            Dispatcher.UIThread.RunJobs();

            Assert.Null(panel.Blend.SelectedItem);
            int before = actions.History.Count;
            panel.Blend.SelectedItem = panel.Blend.Items.Cast<ComboBoxItem>().Single(item => Equals(item.Tag, LayerBlendMode.Add));
            Assert.Equal(LayerBlendMode.Add, first.Value);
            Assert.Equal(LayerBlendMode.Add, second.Value);
            Assert.Equal(before + 1, actions.History.Count);
            Assert.Equal(LayerBlendMode.Add, panel.Blend.SelectedValue);
            actions.History.Undo();
            Assert.Equal(LayerBlendMode.Add, first.Value);
            Assert.Equal(LayerBlendMode.Multiply, second.Value);

            Dispatcher.UIThread.RunJobs();
            Assert.Null(panel.Blend.SelectedItem);
            actions.Selection.SelectedLayers.Value = [other];
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(LayerBlendMode.Multiply, panel.Blend.SelectedValue);
            actions.Selection.SelectedLayers.Value = [];
            Dispatcher.UIThread.RunJobs();
            Assert.Null(panel.Blend.SelectedItem);
            Assert.False(panel.Blend.IsEffectivelyEnabled);
        }
        finally { window.Close(); }
    }

    [Fact]
    public void DraggingAcrossTracksUsesOriginalStackingAndRestoresOverlappingExposures()
    {
        var editor = new LayerActions(_document);
        var firstTrack = editor.ActiveTrack;
        var firstCel = firstTrack.Node().Children.Single();
        using var setup = editor.Begin("Set up tracks");
        setup
            .AddFolderLayer(out var secondCel, firstTrack)
            .AddFolderLayer(out var secondTrack, _document, isCelFolder: true)
            .AddFolderLayer(out var survivor, secondTrack)
            .Put(secondTrack.Get<FolderLayerSetting>().Exposures!, 0, survivor)
            .Put(firstTrack.Get<FolderLayerSetting>().Exposures!, 3, secondCel)
            .Commit();
        var roots = _document.OperationRoots([secondCel, firstCel.Node().Children[0], firstCel]);
        editor.Move(roots, survivor, LayerDropZone.Below);
        Assert.Equal([firstCel, secondCel, survivor], secondTrack.Node().Children);
        Assert.Empty(firstTrack.Get<FolderLayerSetting>().Exposures!);
        Assert.Equal(survivor, secondTrack.Exposed(0));
        Assert.Equal(secondCel, secondTrack.Exposed(3));
        editor.History.Undo();
        Assert.Equal([firstCel, secondCel], firstTrack.Node().Children);
        Assert.Equal(firstCel, firstTrack.Exposed(0));
        Assert.Equal(secondCel, firstTrack.Exposed(3));
        editor.History.Redo();
        Assert.Equal([firstCel, secondCel, survivor], secondTrack.Node().Children);
    }

    [Fact]
    public void NewCelCopiesSharedSchemaAndRemapsReferencesInOneHistoryStep()
    {
        var editor = new LayerActions(_document);
        var track = editor.ActiveTrack;
        var ink = editor.Selection.PrimaryLayer;
        var cel = ink.ParentLayer();
        editor
            .Begin("Add references")
            .AddVectorFillLayer(out var fill, cel)
            .Include(fill.Get<VectorFillLayerSetting>().ReferenceLayers, ink)
            .Commit();
        editor.NewCel(track, 4);
        var second = track.Exposed(4);
        var copiedInk = second.Node().Children[0];
        var copiedFill = second.Node().Children[1];
        Assert.Equal(copiedInk, editor.Selection.PrimaryLayer);
        Assert.Equal(
            copiedInk,
            Assert.Single(copiedFill.Get<VectorFillLayerSetting>().ReferenceLayers)
        );
        editor.History.Undo();
        Assert.Equal(cel, Assert.Single(track.Node().Children));
        Assert.Equal(ink, editor.Selection.PrimaryLayer);
        editor.History.Redo();
        Assert.Equal(second, track.Exposed(4));
        editor
            .Begin("Local layer")
            .AddShapeLayer(out var local, second)
            .Set(local.Get<CommonLayerSetting>().Name, "Only once")
            .Commit();
        editor.NewCel(track, 8);
        Assert.Equal(2, track.Exposed(8).Node().Children.Count);
    }

    [AvaloniaFact]
    public void ArchetypeChecksFollowTheCurrentCelAndNavigationRestoresRememberedNames()
    {
        using var panels = new DocumentPanels(_document);
        var actions = panels.Actions;
        var track = actions.ActiveTrack;
        var ink = actions.Selection.PrimaryLayer;
        actions.Begin("Add color layer").AddShapeLayer(out var color, ink.ParentLayer())
            .Set(color.Get<CommonLayerSetting>().Name, "Color").Commit();
        actions.NewCel(track, 4);
        actions.Navigate(0, track);
        Dispatcher.UIThread.RunJobs();
        var view = track.Get<LayerPresentation>();
        var inkRow = view.Archetypes[ink.LayerName()];
        var colorRow = view.Archetypes["Color"];
        var inkActions = new ArchetypeActions(actions, track, ink.LayerName());
        static void AssertRow(LayerRow row, string? glyph)
        {
            Dispatcher.UIThread.RunJobs();
            var block = Assert.Single(row.Children.OfType<LayerBlock>());
            Assert.Equal(glyph, ((Ciallo.Widget.AppIcon)block.Working.Content!).Glyph);
            Assert.Equal(glyph != null, block.Classes.Contains("selected"));
        }

        inkRow.Select(false);
        colorRow.Select(true);
        AssertRow(inkRow, "brush");
        AssertRow(colorRow, "check");
        Assert.All(inkActions.Units(), unit => Assert.Equal(2, unit.Length));

        view.TrackRow!.Select(false);
        Assert.Equal(track, Assert.Single(actions.Selection.SelectedLayers.Value));
        AssertRow(inkRow, null);
        AssertRow(colorRow, null);
        Assert.All(inkActions.Units(), unit => Assert.Equal(ink.LayerName(), Assert.Single(unit).LayerName()));

        actions.Navigate(4, track);
        Assert.All(actions.Selection.SelectedLayers.Value, layer => Assert.Equal(track.Exposed(4), layer.ParentLayer()));
        AssertRow(inkRow, "brush");
        AssertRow(colorRow, "check");

        view.TrackRow.Select(false);
        inkRow.Select(true);
        AssertRow(inkRow, "brush");
        AssertRow(colorRow, null);
    }

    [Fact]
    public void GroupRenameAndUndoFollowDuplicateArchetypesAcrossBlankAndUnexposedCels()
    {
        var editor = new LayerActions(_document);
        var track = editor.ActiveTrack;
        var ink = editor.Selection.PrimaryLayer;
        var name = ink.LayerName();
        var map = track.Get<FolderLayerSetting>().Exposures!;
        editor.NewCel(track, 4);
        var second = track.Exposed(4);
        var secondInk = second.Node().Children[0];
        editor
            .Begin("Blank")
            .Put(map, 4, track)
            .AddShapeLayer(out var duplicate, second)
            .Set(duplicate.Get<CommonLayerSetting>().Name, name)
            .Commit();
        editor.Navigate(4, track);
        Assert.Equal(track, editor.Selection.PrimaryLayer);
        var batch = new ArchetypeActions(editor, track, name);
        var units = batch.Units();
        Assert.Equal([secondInk, duplicate], units[1]);
        batch.Run("Group Layers", units);
        Assert.Equal(track, editor.Selection.PrimaryLayer);
        Assert.Equal([secondInk, duplicate], second.Node().Children.Single().Node().Children);
        editor.History.Undo();
        Assert.Equal([secondInk, duplicate], second.Node().Children);
        batch.Rename("Ink");
        Assert.All(new[] { ink, secondInk, duplicate }, e => Assert.Equal("Ink", e.LayerName()));
        Assert.Equal([ink], track.SelectionAt(1));
        editor.History.Undo();
        Assert.Equal([ink], track.SelectionAt(1));
    }
}
