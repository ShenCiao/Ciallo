using System.Runtime.CompilerServices;
using R3;
using Ciallo.Input;

namespace Ciallo.Tool;

internal static class StateMachineExtensions
{
    public static InteractionMachine.StateConfiguration PermitReentry<T>(this InteractionMachine.StateConfiguration config,
        Func<ReadOnlyReactiveProperty<T>?> property, [CallerArgumentExpression(nameof(property))] string name = "") =>
        BindReentry(config, () => property()?.Skip(1), name);

    // Change signals have no initial value; unlike a property their first emission is an edit.
    public static InteractionMachine.StateConfiguration PermitReentry(this InteractionMachine.StateConfiguration config,
        Func<Observable<Unit>> changes, [CallerArgumentExpression(nameof(changes))] string name = "") =>
        BindReentry(config, changes, name);

    private static InteractionMachine.StateConfiguration BindReentry<T>(InteractionMachine.StateConfiguration config,
        Func<Observable<T>?> changes, string name)
    {
        var trigger = new Trigger(name);
        ((Interaction)config.State).BindReentry += lifetime => changes()?
            .Subscribe(_ => InteractionManager.RequestReentry(trigger)).AddTo(lifetime);
        return config.PermitReentry(trigger);
    }

    public static InteractionMachine.StateConfiguration PermitEnd(this InteractionMachine.StateConfiguration config,
        Trigger trigger, InteractionState destination, Func<bool>? guard = null)
    {
        ((CapturingInteraction)config.State).EndTransitions.Add((trigger, destination));
        return guard == null ? config.Permit(trigger, destination) : config.PermitIf(trigger, destination, guard);
    }

    public static InteractionMachine.StateConfiguration PermitStandardExits(this InteractionMachine.StateConfiguration config,
        InteractionState fallback) => config
        .PermitEnd(Trigger.Press(AppHotkeys.Interaction.Confirm), fallback)
        .Permit(Trigger.Press(AppHotkeys.Interaction.Cancel), fallback)
        .Permit(Trigger.InputCaptureLost, fallback);
}
