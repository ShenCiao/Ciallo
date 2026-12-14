using System.Runtime.Serialization;
using Ciallo.Data;
using R3;

namespace Ciallo.Tool;

public enum ToolButtonId { Select, PaintStroke, PaintFill, BucketFill, Liquify, TopologyRepair }
public enum RepairChoice { GapRepair, Trim }
public enum BucketOutput { Polygon, Marker }

[GenerateSettings]
public sealed partial class ToolSelectionSettings : IDisposable
{
    [DataMember] public BindableReactiveProperty<ToolButtonId> Selected { get; } = new(ToolButtonId.PaintStroke);
    [DataMember] public BindableReactiveProperty<RepairChoice> Repair { get; } = new(RepairChoice.GapRepair);
    [DataMember] public BindableReactiveProperty<BucketOutput> Bucket { get; } = new(BucketOutput.Polygon);

    internal bool IsValid => Enum.IsDefined(Selected.Value) && Enum.IsDefined(Repair.Value) && Enum.IsDefined(Bucket.Value);
    public void Dispose() => Disposable.Dispose(Selected, Repair, Bucket);
}
