using Avalonia.Controls;
using Ciallo.Data;
using Ciallo.Prefab;
using Frent;

namespace Ciallo.GuiControl;

internal static class PreviewDocument
{
    // Each designer surface owns its world. Neither rows nor undo history are shared between previews.
    internal static void Attach(Control view, Func<Entity, IDisposable> bind, Func<bool>? needsDocument = null)
    {
        if (!Design.IsDesignMode) return;
        IDisposable? lifetime = null;
        view.AttachedToVisualTree += (_, _) =>
        {
            if (needsDocument?.Invoke() == false) return; // A parent preview already bound this panel.
            var world = CreateWorld();
            var binding = bind(world.Document);
            lifetime = R3.Disposable.Create(() =>
            {
                binding.Dispose();
                world.Document.Get<CommandManager>().Dispose();
                world.Dispose();
            });
        };
        view.DetachedFromVisualTree += (_, _) => { lifetime?.Dispose(); lifetime = null; };
    }

    private static DataWorld CreateWorld()
    {
        var world = DataWorld.CreateEmpty();
        var doc = world.Document;
        doc.Add(new CommandManager(doc));
        var colors = doc.Get<ColorManager>();
        colors.CurrentColor.Value = new(.18f, .42f, .65f, 1);
        colors.Swatches.Value = [colors.CurrentColor.Value, new(.9f, .63f, .25f, 1), new(.28f, .65f, .46f, 1)];
        Entity Layer(Entity parent, LayerPrefab prefab, string name)
        {
            var layer = world.World.Create();
            prefab.Instantiate(layer, doc);
            prefab.EnterDocument(layer, doc);
            parent.Node().AddChild(layer);
            layer.Get<CommonLayerSetting>().Name.Value = name;
            return layer;
        }

        var selection = doc.Get<SelectionManager>();
        // The brush editor needs settings, not GPU thumbnail viewports, in the designer.
        foreach (var (prefab, stroke) in new (BrushPrefab, bool)[] { (new StrokeBrushPrefab("Graphite round"), true), (new FillBrushPrefab("Flat color"), false) })
        {
            var brush = world.World.Create();
            prefab.CreateData(brush);
            prefab.EnterDocument(brush, doc);
            (stroke ? selection.WorkingStrokeBrush : selection.WorkingFillBrush).Value = brush;
        }
        Layer(doc, new ShapeLayerPrefab(), "Background");
        var track = Layer(doc, new FolderLayerPrefab(isCelFolder: true), "Walk cycle");
        var settings = track.Get<FolderLayerSetting>();
        foreach (var (frame, name) in new[] { (0, "Contact"), (4, "Passing"), (8, "Lift") })
        {
            var cel = Layer(track, new FolderLayerPrefab(), name);
            var fill = Layer(cel, new ShapeLayerPrefab(), "Color");
            fill.Get<CommonLayerSetting>().MarkColor.Value = new(.32f, .58f, .74f, .8f);
            var ink = Layer(cel, new ShapeLayerPrefab(), "Ink");
            settings.Exposures!.Add(frame, cel);
            cel.Get<FolderLayerSetting>().IsExpanded.Value = frame == 4;
            if (frame == 4)
                selection.SelectedLayers.Value = [ink];
        }
        settings.CelSelection.Value = track.CelPicks(selection.SelectedLayers.Value);
        selection.CurrentFrame.Value = 5;
        doc.Get<TimelineSetting>().PlaybackEnd.Value = 12;
        return world;
    }
}
