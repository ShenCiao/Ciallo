using System.Runtime.Serialization;
using R3;

namespace Ciallo.Tool;

public enum ToolId { Select, PaintStroke, PaintFill, BucketFill, Liquify, TopologyRepair }
public enum RepairChoice { GapRepair, Trim }
public enum BucketOutput { Polygon, Marker }

// The graph generator adds the individual tool instances to these shared choices.
internal sealed partial class ToolPreferences
{
    [DataMember] public BindableReactiveProperty<ToolId> SelectedTool { get; } = new(ToolId.PaintStroke);
    [DataMember] public BindableReactiveProperty<RepairChoice> RepairMethod { get; } = new(RepairChoice.GapRepair);
    [DataMember] public BindableReactiveProperty<BucketOutput> BucketOutput { get; } = new(Ciallo.Tool.BucketOutput.Polygon);
}
