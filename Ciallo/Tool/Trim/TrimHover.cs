namespace Ciallo.Tool;

[RegisterState]
internal sealed class TrimHover : Interaction
{
    [StateAccess] public TrimTool Tool { get; internal set; } = null!;

    public override void Start(ToolCursor cursor) =>
        Tool.HasBoundaries.Value = Tool.Topology.CurrentValue is { SourceCount: > 0 };
}
