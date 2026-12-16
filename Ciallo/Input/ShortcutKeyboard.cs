using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Ciallo.Input;

// The focused subtree handles its own gestures without starting editor shortcuts.
internal sealed class ShortcutScope : AvaloniaObject
{
    public static readonly AttachedProperty<bool> LocalOnlyProperty =
        AvaloniaProperty.RegisterAttached<ShortcutScope, InputElement, bool>("LocalOnly", inherits: true);
    public static bool GetLocalOnly(InputElement element) => element.GetValue(LocalOnlyProperty);
    public static void SetLocalOnly(InputElement element, bool value) => element.SetValue(LocalOnlyProperty, value);
}

// Observe before the GUI consumes events, but never execute an action here. The focused control,
// active tool and window all query the same event, independently of its route through the tree.
internal sealed class ShortcutKeyboard(InputMap map)
{
    internal static ShortcutKeyboard Current { get; private set; } = null!;
    internal InputMap Bindings { get; } = map;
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
        // Only the first press chooses the scope. A local gesture can close its popup before
        // the next repeat, just as a key pressed in the editor can be released inside a popup.
        var local = e.Source is InputElement source && ShortcutScope.GetLocalOnly(source);
        var actions = local ? [] : Bindings.Match(e);
        _held.Add(key, actions);
        return new(actions, true, false);
    }

    internal sealed record Stroke(ImmutableArray<Hotkey> Actions, bool Down, bool Echo)
    {
        public bool Pressed(Hotkey action, bool allowEcho = false) => Down && (!Echo || allowEcho) && Actions.Contains(action);
        public bool Released(Hotkey action) => !Down && Actions.Contains(action);
    }

    static ShortcutKeyboard()
    {
        // An overlay flyout's route can start at Popup without passing through a TopLevel.
        // Read caches by event, so a route containing both still records the key only once.
        foreach (var keyEvent in new[] { InputElement.KeyDownEvent, InputElement.KeyUpEvent })
        {
            keyEvent.AddClassHandler<TopLevel>((_, e) => Current.Read(e), RoutingStrategies.Tunnel, true);
            keyEvent.AddClassHandler<Popup>((_, e) => Current.Read(e), RoutingStrategies.Tunnel, true);
        }
        Window.IsActiveProperty.Changed.AddClassHandler<Window>((window, _) => { if (!window.IsActive) Current.Clear(); });
        Window.WindowClosedEvent.AddClassHandler<Window>((_, _) => Current.Clear());
    }

    public static void Install(InputMap bindings) => Current = new(bindings);
}
