using Avalonia.Input;
using Ciallo.Input;
using Ciallo.Tool;

namespace Ciallo.GuiControl;

internal sealed record ShortcutHint(string Gesture, string Label);
internal static class ToolShortcuts
{
    private readonly record struct Binding(Hotkey Key, ToolId Id, Action? Configure = null);
    private static readonly Binding[] Bindings =
    [
        new(AppHotkeys.Tools.Select, ToolId.Select),
        new(AppHotkeys.Tools.PaintStroke, ToolId.PaintStroke),
        new(AppHotkeys.Tools.PaintFill, ToolId.PaintFill),
        new(AppHotkeys.Tools.Bucket, ToolId.BucketFill),
        new(AppHotkeys.Tools.Liquify, ToolId.Liquify),
        new(AppHotkeys.Tools.Trim, ToolId.TopologyRepair, () => AppPreference.Tools.RepairMethod.Value = RepairChoice.Trim),
        new(AppHotkeys.Tools.GapRepair, ToolId.TopologyRepair, () => AppPreference.Tools.RepairMethod.Value = RepairChoice.GapRepair)
    ];

    internal static string Tip(ToolId id)
    {
        var keys = Bindings.Where(binding => binding.Id == id).Select(binding => binding.Key).ToArray();
        var labels = keys.Where(key => !key.Gestures.IsEmpty).Select(key => keys.Length == 1 ? key.Display : $"{key.Label}: {key.Display}");
        return string.Join("\n", labels.Prepend(ToolNames.Get(id)));
    }

    public static ShortcutHint[] Hints() => !InteractionManager.IsCapturing ? [] :
        [.. InteractionManager.ActiveKeyRoutes.Where(t => t.IsPress && !t.Action!.Gestures.IsEmpty)
            .Select(t => new ShortcutHint(t.Action!.Display, t.Action.Label))];

    public static void Handle(KeyEventArgs e)
    {
        if (e.Handled || ToolRouter.IsPlayingOrScrubbing) return;
        if (InteractionManager.DispatchKey(e)) { e.Handled = true; return; }
        var input = ShortcutKeyboard.Current.Read(e);
        foreach (var (shortcut, id, configure) in Bindings)
        {
            if (!input.Pressed(shortcut, allowEcho: true)) continue;
            if (!input.Echo)
            {
                configure?.Invoke();
                ToolRouter.Select(id);
            }
            e.Handled = true;
            return;
        }
    }
}
