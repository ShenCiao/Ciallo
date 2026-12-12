using System.Collections.Immutable;
using System.Runtime.Serialization;
using Ciallo.Data;
using Ciallo.Tool;
using Frent;
using R3;

namespace Ciallo.GuiControl;

public enum RepairChoice { GapRepair, Trim }
public enum BucketOutput { Polygon, Marker }

[GenerateSettings]
public sealed partial class ToolSelection : IDisposable
{
    [DataMember] public BindableReactiveProperty<ToolButtonId> Selected { get; } = new(ToolButtonId.PaintStroke);
    [DataMember] public BindableReactiveProperty<RepairChoice> Repair { get; } = new(RepairChoice.GapRepair);
    [DataMember] public BindableReactiveProperty<BucketOutput> Bucket { get; } = new(BucketOutput.Polygon);

    internal ReactiveProperty<ToolButton?> Temporary { get; } = new(null);
    internal ToolButton ActiveButton => Temporary.Value ?? ToolButton.All.Single(b => b.Id == Selected.Value);
    internal void Select(ToolButton button)
    {
        if (InteractionManager.IsCapturing) return;
        if (button.Id is { } id) Selected.Value = id;
        Temporary.Value = button.TemporaryScope != null ? button : null;
    }
    internal bool IsValid => Enum.IsDefined(Selected.Value) && Enum.IsDefined(Repair.Value) && Enum.IsDefined(Bucket.Value);
    public void Dispose() => Disposable.Dispose(Selected, Repair, Bucket, Temporary);

    internal Observable<Unit> ButtonChanged => Observable.Merge(Temporary.Skip(1).AsUnitObservable(), Selected.Skip(1).AsUnitObservable());

    internal Observable<Unit> RequestChanged => Observable.Merge(ButtonChanged,
            Repair.Skip(1).Where(_ => Selected.Value == ToolButtonId.TopologyRepair).AsUnitObservable(),
            Bucket.Skip(1).Where(_ => Selected.Value == ToolButtonId.BucketFill).AsUnitObservable());

    internal InteractionScope? Resolve(InteractionGraph states, ImmutableArray<Entity> layers) =>
        Temporary.Value is { } temp ? temp.TemporaryScope!(states) : layers.IsEmpty ? null : Selected.Value switch
    {
        ToolButtonId.Select => ImageLayerSelectTool.CanHandleLayers(layers) ? states.ImageLayerSelectTool : states.PolylineSelectTool,
        ToolButtonId.PaintStroke => states.PaintStrokeTool,
        ToolButtonId.PaintFill => states.PaintFillTool,
        ToolButtonId.Liquify => states.LiquifyTool,
        ToolButtonId.BucketFill => Bucket.Value switch {
            BucketOutput.Polygon => states.BucketFillTool,
            BucketOutput.Marker => VectorFillTool.CanHandleLayers(layers) ? states.VectorFillTool : states.VectorFillLayerCreationTool,
            _ => throw new ArgumentOutOfRangeException(nameof(Bucket)) },
        ToolButtonId.TopologyRepair => Repair.Value switch {
            RepairChoice.GapRepair => states.GapBridgeTool,
            RepairChoice.Trim => states.TrimTool,
            _ => throw new ArgumentOutOfRangeException(nameof(Repair)) },
        _ => throw new ArgumentOutOfRangeException(nameof(Selected))
    };
}
