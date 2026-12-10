using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Ciallo;

// Observe before the GUI consumes events, but never execute an action here. The focused control,
// active tool and window all query the same event, independently of its route through the tree.
internal sealed class ShortcutKeyboard(InputMap map)
{
    internal static ShortcutKeyboard Current { get; } = new(AppPreference.InputMap);
    private readonly ConditionalWeakTable<KeyEventArgs, Stroke> _events = new();
    private readonly Dictionary<(PhysicalKey, Key), ImmutableArray<Hotkey>> _held = [];

    public bool IsDown(Hotkey action) => _held.Values.Any(keys => keys.Contains(action));
    public void Clear() => _held.Clear();
    public Stroke Read(KeyEventArgs e) => _events.GetValue(e, Observe);
    private Stroke Observe(KeyEventArgs e)
    {
        var key = (e.PhysicalKey, e.PhysicalKey == PhysicalKey.None ? e.Key : Key.None);
        if (e.RoutedEvent == InputElement.KeyUpEvent)
            return new(_held.Remove(key, out var released) ? released : [], false, false);
        if (_held.TryGetValue(key, out var previous)) return new(previous, true, true);
        var actions = map.Match(e);
        _held.Add(key, actions);
        return new(actions, true, false);
    }

    internal sealed record Stroke(ImmutableArray<Hotkey> Actions, bool Down, bool Echo)
    {
        public bool Pressed(Hotkey action, bool allowEcho = false) => Down && (!Echo || allowEcho) && Actions.Contains(action);
        public bool Released(Hotkey action) => !Down && Actions.Contains(action);
    }

    // Installed once per process, including floating windows. A release in a textbox still clears the press.
    static ShortcutKeyboard()
    {
        InputElement.KeyDownEvent.AddClassHandler<Window>((_, e) => Current.Read(e), RoutingStrategies.Tunnel, true);
        InputElement.KeyUpEvent.AddClassHandler<Window>((_, e) => Current.Read(e), RoutingStrategies.Tunnel, true);
        Window.IsActiveProperty.Changed.AddClassHandler<Window>((window, _) => { if (!window.IsActive) Current.Clear(); });
        Window.WindowClosedEvent.AddClassHandler<Window>((_, _) => Current.Clear());
    }

    // Calling this at application startup installs the class handlers before the first key press.
    public static void Install() { }
}
