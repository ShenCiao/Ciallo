using System.Collections.Immutable;
using Ciallo.Tool;
using Frent;
using R3;

namespace Ciallo.GuiControl;

internal sealed class ToolSelection(ToolSelectionSettings settings) : IDisposable
{
    public ToolSelectionSettings Settings { get; } = settings;
    internal ReactiveProperty<ToolButton?> Temporary { get; } = new(null);
    internal ToolButton ActiveButton => Temporary.Value ?? ToolButton.All.Single(b => b.Id == Settings.Selected.Value);
    internal void Select(ToolButton button)
    {
        if (InteractionManager.IsCapturing) return;
        if (button.Id is { } id) Settings.Selected.Value = id;
        Temporary.Value = button.TemporaryScope != null ? button : null;
    }
    public void Dispose() => Temporary.Dispose();

    internal Observable<Unit> ButtonChanged => Observable.Merge(Temporary.Skip(1).AsUnitObservable(), Settings.Selected.Skip(1).AsUnitObservable());

    internal Observable<Unit> RequestChanged => Observable.Merge(ButtonChanged,
            Settings.Repair.Skip(1).Where(_ => Settings.Selected.Value == ToolButtonId.TopologyRepair).AsUnitObservable(),
            Settings.Bucket.Skip(1).Where(_ => Settings.Selected.Value == ToolButtonId.BucketFill).AsUnitObservable());

    internal InteractionScope? Resolve(InteractionGraph states, ImmutableArray<Entity> layers) =>
        Temporary.Value is { } temp ? temp.TemporaryScope!(states) : layers.IsEmpty ? null : Settings.Selected.Value switch
    {
        ToolButtonId.Select => ImageLayerSelectTool.CanHandleLayers(layers) ? states.ImageLayerSelectTool : states.PolylineSelectTool,
        ToolButtonId.PaintStroke => states.PaintStrokeTool,
        ToolButtonId.PaintFill => states.PaintFillTool,
        ToolButtonId.Liquify => states.LiquifyTool,
        ToolButtonId.BucketFill => Settings.Bucket.Value switch {
            BucketOutput.Polygon => states.BucketFillTool,
            BucketOutput.Marker => VectorFillTool.CanHandleLayers(layers) ? states.VectorFillTool : states.VectorFillLayerCreationTool,
            _ => throw new ArgumentOutOfRangeException(nameof(Settings.Bucket)) },
        ToolButtonId.TopologyRepair => Settings.Repair.Value switch {
            RepairChoice.GapRepair => states.GapBridgeTool,
            RepairChoice.Trim => states.TrimTool,
            _ => throw new ArgumentOutOfRangeException(nameof(Settings.Repair)) },
        _ => throw new ArgumentOutOfRangeException(nameof(Settings.Selected))
    };
}
