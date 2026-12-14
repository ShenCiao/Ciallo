using System.Numerics;
using Ciallo.Command;
using Ciallo.Geometry;
using R3;

namespace Ciallo.Tool;

[RegisterState]
internal sealed class LiquifyDrag : CapturingInteraction
{
    [StateAccess] internal LiquifyTool Tool = null!;
    private readonly CompositeDisposable _lifetime = new();
    private LiquifyTarget[] _targets = [];
    private LiquifyMode _mode;
    private Vector2 _previous;

    public override void Start(ToolCursor cursor)
    {
        _mode = Tool.Mode.Value;
        bool sync = _mode == LiquifyMode.Pressure && Tool.SyncPressureToThickness.Value;
        _targets = [.. Tool.Targets().Select(e =>
        {
            Tool.ShowMarkerOverlay(e, _lifetime);
            return new LiquifyTarget(e, sync);
        })];
        Document.Get<CommandManager>().VersionChanged.Subscribe(_ => InteractionManager.Cancel("VersionChanged")).AddTo(_lifetime);
        _previous = cursor.Position;
        if (_mode != LiquifyMode.Push) Apply(Dab(cursor, Vector2.Zero, initial: true));
    }

    private LiquifyDab Dab(ToolCursor c, Vector2 delta, bool initial = false) =>
        new(c.Position, delta, Tool.Radius.Value, Tool.StrengthFor(_mode), c.Pressure, Tool.Falloff, initial);

    public override void Moving(ToolCursor cursor)
    {
        var delta = cursor.Position - _previous;
        _previous = cursor.Position;
        if (delta != Vector2.Zero) Apply(Dab(cursor, delta));
    }

    public override void RefreshCursor(CursorRefresh reason)
    {
        if (reason == CursorRefresh.ViewportChanged) _previous = LatestCursor.Position;
    }

    private void Apply(LiquifyDab dab)
    {
        foreach (var target in _targets)
            if (PickIntersections.Disk(target.Bounds, dab.Center, dab.Radius)) target.Apply(_mode, dab, Scene, _lifetime);
    }

    public override Action? End(ToolCursor cursor)
    {
        var edits = _targets.Where(t => t.HasEdits).ToArray();
        Clear();
        return edits.Length == 0 ? null : () =>
        {
            using var cmd = CommandBuffer.Begin(Document, "Liquify");
            foreach (var target in edits) target.Record(cmd);
            cmd.Commit();
        };
    }

    public override Action? Cancel() { Clear(); return null; }
    private void Clear() { _lifetime.Clear(); _targets = []; }
}
