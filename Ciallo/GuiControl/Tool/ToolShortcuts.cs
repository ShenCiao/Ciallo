using Avalonia.Input;
using Ciallo.Tool;

namespace Ciallo.GuiControl;

internal sealed record ShortcutHint(string Gesture, string Label);
internal static class ToolShortcuts
{
    public static ShortcutHint[] Hints() => !InteractionManager.IsCapturing ? [] :
        [.. InteractionManager.ActiveKeyRoutes.Where(t => t.IsPress && !t.Action!.Gestures.IsEmpty)
            .Select(t => new ShortcutHint(t.Action!.Display, t.Action.Label))];

    public static void Handle(KeyEventArgs e)
    {
        if (e.Handled || ToolRouting.IsPlayingOrScrubbing) return;
        if (InteractionManager.DispatchKey(e)) { e.Handled = true; return; }
        foreach (var button in ToolButton.All)
        foreach (var shortcut in button.Shortcuts)
        {
            if (!shortcut.IsPressedBy(e, allowEcho: true)) continue;
            if (shortcut.IsPressedBy(e)) button.Select(shortcut);
            e.Handled = true;
            return;
        }
    }
}
