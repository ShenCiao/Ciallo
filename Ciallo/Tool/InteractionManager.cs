using System.Collections.Immutable;
using System.Numerics;
using Avalonia.Input;
using Frent;
using Ciallo.Input;
using R3;

namespace Ciallo.Tool;

internal static class InteractionManager
{
    private sealed class Idle : InteractionState;
    private static readonly Idle _idle = new();
    private static InteractionScope? _target;
    private static readonly Queue<Action> _pending = new();
    private static Action? _afterExit;
    private static bool _updating, _deferEntry, _notifyPending;
    private static Trigger? _pendingRefresh;
    private static ToolPopupRequest? _pendingPopup;
    private static readonly Subject<ToolPopupRequest> _popupRequested = new();
    private static readonly InteractionMachine _machine;
    private static readonly Dictionary<InteractionState, Trigger[]> _keyRoutes;
    // Stateless chooses the destination; this is the deepest state whose entry has actually run.
    private static InteractionState? _entered;
    internal static InteractionGraph States { get; }
    internal static ImmutableArray<Entity> SelectedLayers { get; private set; } = [];
    public static ToolCursor LatestCursor { get; private set; }
    public static InteractionScope? CurrentTool => RootOf(_entered) as InteractionScope;
    public static Interaction? CurrentInteraction => _entered as Interaction;
    internal static bool NeedsIntermediatePoints => CurrentInteraction is IMotionHistory;
    public static bool IsCapturing => CurrentInteraction is CapturingInteraction;
    internal static bool HasCursor { get; private set; }
    internal static void PointerLeft() { HasCursor = false; if (!IsCapturing) CurrentInteraction?.PointerLeft(); }
    internal static void ResetCursor() { _pendingPopup = null; HasCursor = false; LatestCursor = default; }
    internal static void RefreshViewport(Vector2 pixel, Vector2 position)
    {
        if (HasCursor || IsCapturing) LatestCursor = LatestCursor with { Pixel = pixel, Position = position };
        CurrentInteraction?.RefreshCursor(CursorRefresh.ViewportChanged);
    }
    public static event Action? StateChanged;
    internal static Observable<ToolPopupRequest> PopupRequested => _popupRequested;
    internal static void RequestPopup(ToolPopup popup)
    {
        _pendingPopup = new(popup, LatestCursor.Pixel);
        Update(notify: false);
    }

    static InteractionManager()
    {
        States = new(AppPreference.Tools);
        _machine = new(_idle);
        _machine.Configure(_idle).PermitDynamic(Trigger.EnterTool, () => _target!);
        foreach (var state in States.All)
        {
            var cfg = _machine.Configure(state).OnExit(t =>
            {
                // A layer/tool change during the edit may discard a destination before its entry.
                if (_entered != state) return;
                if (state.Parent == null) _pendingPopup = null;
                _pendingRefresh = null; // Invalidations belong to this activation, not its successor.
                _entered = state.Parent;
                _afterExit += state.Exit(t);
            });
            if (state is Interaction and not CapturingInteraction) cfg.PermitReentry(Trigger.InputCanvasChanged);
            if (state.Parent is { } parent) cfg.SubstateOf(parent);
            else cfg.Permit(Trigger.LeaveTool, _idle);
        }
        foreach (var state in States.All) state.ConfigureStateMachine(_machine);
        _keyRoutes = _machine.GetInfo().States.ToDictionary(state => (InteractionState)state.UnderlyingState, state =>
        {
            var triggers = new List<Trigger>();
            for (var level = state; level != null; level = level.Superstate)
                triggers.AddRange(level.Transitions.Concat(level.IgnoredTriggers).Select(t => (Trigger)t.Trigger.UnderlyingTrigger)
                    .Where(t => t.Action != null).OrderBy(t => t.Action!.Id, StringComparer.Ordinal));
            return triggers.Distinct().ToArray();
        });
    }

    private static InteractionState? RootOf(InteractionState? state)
    {
        while (state?.Parent is { } parent) state = parent;
        return state;
    }
    internal static InteractionState? ActiveChildOf(InteractionState parent)
    {
        for (var state = _entered; state?.Parent != null; state = state.Parent)
            if (state.Parent == parent) return state;
        return null;
    }
    internal static void LeaveTool() => Update(() =>
    {
        if (_machine.State != _idle) _machine.Fire(Trigger.LeaveTool);
    }, notify: false);

    internal static void RequestTool(InteractionScope? requested, ImmutableArray<Entity> layers) => Update(() =>
    {
        _target = requested;
        if (_machine.State != _idle && RootOf(_machine.State) != _target) _machine.Fire(Trigger.LeaveTool);
        SelectedLayers = layers;
        if (_machine.State == _idle && _target != null) _machine.Fire(Trigger.EnterTool);
    });

    public static bool DispatchMotion(ReadOnlySpan<ToolCursor> samples)
    {
        HasCursor = true;
        LatestCursor = samples[^1];
        var interaction = CurrentInteraction;
        DeliverMotion(interaction, samples);
        return interaction is CapturingInteraction;
    }

    private static void DeliverMotion(Interaction? interaction, ReadOnlySpan<ToolCursor> samples)
    {
        if (interaction is IMotionHistory history) history.Moving(samples);
        else interaction?.Moving(samples[^1]);
    }

    public static bool DispatchWheel(float delta, KeyModifiers modifiers) => CurrentInteraction?.OnWheel(delta, modifiers) == true;

    public static bool DispatchMouseButton(MouseButton button, bool pressed, ToolCursor cursor)
    {
        HasCursor = true;
        LatestCursor = cursor;
        var interaction = CurrentInteraction;
        if (interaction is CapturingInteraction)
        {
            DeliverMotion(interaction, [cursor]);
            // Sampling can itself end the gesture. Do not deliver its button to the next interaction.
            if (interaction != CurrentInteraction) return true;
        }
        var trigger = pressed ? Trigger.Press(button) : Trigger.Release(button);
        return TryFire(trigger) || interaction?.OnMouseButton(button, pressed, cursor) == true || interaction is CapturingInteraction;
    }

    internal static IEnumerable<Trigger> ActiveKeyRoutes => _keyRoutes[_machine.State].Where(CanFire);

    public static bool DispatchKey(KeyEventArgs key)
    {
        UpdateModifiers(key.KeyModifiers);
        var input = ShortcutKeyboard.Current.Read(key);
        foreach (var trigger in _keyRoutes[_machine.State])
        {
            if (trigger.IsPress != input.Down || !input.Actions.Contains(trigger.Action!) || !CanFire(trigger)) continue;
            if (!input.Echo) Fire(trigger);
            return true;
        }
        return IsCapturing;
    }

    private static void UpdateModifiers(KeyModifiers modifiers)
    {
        if (LatestCursor.Modifiers == modifiers) return;
        LatestCursor = LatestCursor with { Modifiers = modifiers };
        if (HasCursor || IsCapturing) CurrentInteraction?.RefreshCursor(CursorRefresh.ModifiersChanged);
    }
    public static bool CanFire(Trigger trigger) => _entered == _machine.State && _machine.CanFire(trigger);
    private static bool TryFire(Trigger trigger)
    {
        if (!CanFire(trigger)) return false;
        Fire(trigger);
        return true;
    }
    internal static void Fire(Trigger trigger) => Update(() => _machine.Fire(trigger));

    internal static void RequestReentry(Trigger trigger)
    {
        if (CurrentInteraction is null or CapturingInteraction || !CanFire(trigger)) return;
        _pendingRefresh = trigger; // A full reentry includes a fresh parameter preview.
        Update();
    }

    internal static void ParametersChanged()
    {
        if (!CanFire(Trigger.ToolParametersChanged)) return;
        _pendingRefresh ??= Trigger.ToolParametersChanged;
        Update();
    }

    // Exits still run against the outgoing layer. Starts only read settled document data.
    internal static void DeferEntry(bool defer)
    {
        _deferEntry = defer;
        if (!defer) Update(notify: false);
    }

    // A command can synchronously publish new layers/topology. Never rebind state or let the UI observe
    // an intermediate child while its previous branch is still exiting.
    private static void Update(Action? operation = null, bool notify = true)
    {
        _notifyPending |= notify;
        if (_updating)
        {
            if (operation != null) _pending.Enqueue(operation);
            return;
        }
        _updating = true;
        try
        {
            operation?.Invoke();
            while (true)
            {
                if (_afterExit is { } edit) { _afterExit = null; edit(); continue; }
                if (_pending.TryDequeue(out var next)) { next(); continue; }
                if (_deferEntry) return;
                if (_pendingRefresh is { } refresh)
                {
                    _pendingRefresh = null;
                    if (CanFire(refresh)) _machine.Fire(refresh);
                    continue;
                }
                // Exit actions and their synchronous routing changes settle before the next Start.
                var state = _machine.State;
                if (state == _idle || state == _entered) break;
                while (state.Parent != _entered) state = state.Parent!;
                _entered = state;
                state.Enter();
                if (state is InteractionScope) Diagnostics.AppLog.ToolChanged(state.GetType().Name);
            }
        }
        finally { _updating = false; }
        // TODO: Generalize deferred popup requests into a UI Effect system. Opening a flyout can
        // move focus and reenter input routing, so publish effects only after the graph has settled.
        if (_pendingPopup is { } popup)
        {
            _pendingPopup = null;
            if (!IsCapturing) _popupRequested.OnNext(popup);
        }
        if (_notifyPending) { _notifyPending = false; StateChanged?.Invoke(); }
    }
    public static void Cancel(string reason = "Canceled")
    {
        if (CurrentInteraction is CapturingInteraction capture)
            Update(() =>
            {
                if (CurrentInteraction != capture) return;
                capture.CancelReason = reason;
                _machine.Fire(Trigger.InputCaptureLost);
            });
    }
}
