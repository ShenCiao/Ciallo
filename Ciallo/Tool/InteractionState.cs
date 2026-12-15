global using InteractionMachine = Stateless.StateMachine<Ciallo.Tool.InteractionState, Ciallo.Tool.Trigger>;
using Avalonia.Input;
using System.Collections.Immutable;
using System.Numerics;
using Frent;
using R3;
using Ciallo.Geometry;
using Ciallo.Input;
using Ciallo.Rendering;
using Ciallo.GuiControl;

namespace Ciallo.Tool;

[AttributeUsage(AttributeTargets.Class)] internal sealed class RegisterStateAttribute : Attribute;
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)] internal sealed class SubstateAttribute : Attribute;
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)] internal sealed class StateAccessAttribute : Attribute;

internal abstract class InteractionState
{
    internal InteractionState? Parent { get; set; }
    protected static Entity Document => ToolRouter.CurrentCanvas!.Document;
    protected static ViewportPicking Picking => ToolRouter.CurrentCanvas!.Picking;
    protected static IDisposable RegisterHitSource(HitSource source, HitChannel channels, Action<HitTest> submit) =>
        ToolRouter.OnInputCanvas(canvas => canvas.Picking.Register(source, channels, submit));
    protected static CanvasScene Scene => ToolRouter.CurrentCanvas!.Scene;
    protected static float DistanceInPixels(Vector2 a, Vector2 b) => Vector2.Distance(a, b) * ToolRouter.CurrentCanvas!.Camera.Zoom;
    protected static void RefreshPointerShape() => ToolRouter.CurrentCanvas!.UpdateCursor();
    protected ImmutableArray<Entity> SelectedLayers => InteractionManager.SelectedLayers;
    protected Entity PrimaryLayer => SelectedLayers[0];
    protected void Fire(Trigger trigger) => InteractionManager.Fire(trigger);
    protected static void RequestPopup(ToolPopup popup) => InteractionManager.RequestPopup(popup);
    internal virtual bool IsValid => true;
    protected ToolCursor LatestCursor => InteractionManager.LatestCursor;
    public virtual void ConfigureStateMachine(InteractionMachine sm) { }
    // Generated for registered states with [DataMember] parameters, bound only while this state is entered.
    internal virtual IDisposable? WatchParameters(Action changed) => null;
    private IDisposable? _parameters;
    internal void Enter()
    {
        _parameters = WatchParameters(InteractionManager.ParametersChanged);
        OnEntry();
    }
    internal Action? Exit(InteractionMachine.Transition transition)
    {
        _parameters?.Dispose();
        _parameters = null;
        return OnExit(transition);
    }
    internal virtual void OnEntry() { }
    internal virtual Action? OnExit(InteractionMachine.Transition transition) => null;
}

internal interface ILayerDependent
{
    static abstract bool CanHandleLayers(ImmutableArray<Entity> layers);
}

internal abstract class InteractionScope : InteractionState
{
    private readonly Subject<Unit> _deactivated = new();
    internal Observable<Unit> Deactivated => _deactivated;
    internal Func<ImmutableArray<Entity>, bool> AcceptsLayers { get; set; } = static _ => true;
    public virtual StandardCursorType PointerShape => StandardCursorType.Arrow;
    protected virtual void OnActivated() { }
    protected virtual void OnDeactivated() { }
    internal sealed override void OnEntry() => OnActivated();
    internal sealed override Action? OnExit(InteractionMachine.Transition transition)
    {
        _deactivated.OnNext(Unit.Default);
        OnDeactivated();
        return null;
    }
}

internal enum InteractionExit { End, Cancel }
internal enum CursorRefresh { ModifiersChanged, ViewportChanged }

internal interface IMotionHistory
{
    void Moving(ReadOnlySpan<ToolCursor> samples);
}

internal abstract class Interaction : InteractionState
{
    public virtual void Start(ToolCursor cursor) { }
    public virtual void Moving(ToolCursor cursor) { }
    public virtual void RefreshCursor(CursorRefresh reason) { }
    public virtual void PointerLeft() { }
    public virtual bool OnWheel(float delta, KeyModifiers modifiers) => false;
    public virtual bool OnMouseButton(MouseButton button, bool pressed, ToolCursor cursor) => false;
    public virtual void BeforeSourceExit(Interaction source, InteractionExit exit) { }
    // Runs after source cleanup, before activating the destination.
    public virtual Action? End(ToolCursor cursor) => null;
    public virtual Action? Cancel() => null;

    internal event Action<CompositeDisposable>? BindReentry;
    private CompositeDisposable? _reentryBindings;
    internal sealed override void OnEntry()
    {
        BindReentry?.Invoke(_reentryBindings = new());
        if (this is CapturingInteraction) Diagnostics.AppLog.GestureStarted(GetType().Name, Document, LatestCursor.Device);
        Start(LatestCursor);
    }
    internal sealed override Action? OnExit(InteractionMachine.Transition transition)
    {
        _reentryBindings?.Dispose();
        _reentryBindings = null;
        var exit = CancelsOn(transition) ? InteractionExit.Cancel : InteractionExit.End;
        if (!transition.IsReentry && transition.Source == this && transition.Destination is Interaction destination)
            destination.BeforeSourceExit(this, exit);
        var edit = exit == InteractionExit.Cancel ? Cancel() : End(LatestCursor);
        if (this is CapturingInteraction capture)
            Diagnostics.AppLog.GestureEnded(GetType().Name, exit == InteractionExit.Cancel,
                transition.Trigger == Trigger.InputCaptureLost ? capture.CancelReason : transition.Trigger.ToString());
        return edit;
    }
    internal virtual bool CancelsOn(InteractionMachine.Transition transition) => false;
}

internal abstract class CapturingInteraction : Interaction
{
    internal string CancelReason { get; set; } = "InputCaptureLost";
    internal readonly HashSet<(Trigger, InteractionState)> EndTransitions = [];
    public abstract override Action? Cancel();
    internal sealed override bool CancelsOn(InteractionMachine.Transition transition) =>
        !EndTransitions.Contains((transition.Trigger, transition.Destination));
}

internal abstract record ToolPopup;
internal readonly record struct ToolPopupRequest(ToolPopup Content, Vector2 Pixel);

internal sealed class Trigger(string name, Hotkey? action = null, bool press = false)
{
    public override string ToString() => name;
    internal static readonly Trigger LeaveTool = new(nameof(LeaveTool)), EnterTool = new(nameof(EnterTool));
    internal static readonly Trigger InputCaptureLost = new(nameof(InputCaptureLost));
    public static readonly Trigger InputCanvasChanged = new(nameof(InputCanvasChanged));
    public static readonly Trigger ToolParametersChanged = new(nameof(ToolParametersChanged));
    public static readonly Trigger VersionChanged = new(nameof(VersionChanged));
    public static Trigger Press(MouseButton button) => Presses[button];
    public static Trigger Release(MouseButton button) => Releases[button];
    internal Hotkey? Action { get; } = action;
    internal bool IsPress { get; } = press;
    public static Trigger Press(Hotkey action) => Down[action];
    public static Trigger Release(Hotkey action) => Up[action];
    private static readonly Dictionary<MouseButton, Trigger> Presses = Enum.GetValues<MouseButton>().ToDictionary(b => b, b => new Trigger($"Press({b})"));
    private static readonly Dictionary<MouseButton, Trigger> Releases = Enum.GetValues<MouseButton>().ToDictionary(b => b, b => new Trigger($"Release({b})"));
    private static readonly Dictionary<Hotkey, Trigger> Down = AppHotkeys.All.ToDictionary(a => a, a => new Trigger($"Press({a.Id})", a, true));
    private static readonly Dictionary<Hotkey, Trigger> Up = AppHotkeys.All.ToDictionary(a => a, a => new Trigger($"Release({a.Id})", a));
}
