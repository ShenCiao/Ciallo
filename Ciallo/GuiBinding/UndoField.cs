using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Core;
using Ciallo.Command;
using R3;
using static Avalonia.Markup.Xaml.MarkupExtensions.CompiledBindings.PropertyInfoAccessorFactory;

namespace Ciallo.GuiBinding;

internal static class UndoField
{
    internal static BindingExpressionBase Bind<T>(Control control, AvaloniaProperty<T> target, BindableReactiveProperty<T> field,
        CommandManager history, string label, CommitPolicy? policy = null) =>
        Bind<T, T>(control, target, field, history, label, v => v, v => v, policy);

    internal static BindingExpressionBase Bind<T, V>(Control control, AvaloniaProperty<V> target, BindableReactiveProperty<T> field,
        CommandManager history, string label, Func<T, V> read, Func<V, T> write, CommitPolicy? policy = null,
        UpdateSourceTrigger trigger = UpdateSourceTrigger.Default)
    {
        var member = Member<T, V>(() => history, label, read, (_, v) => write(v), policy);
        var path = new CompiledBindingPathBuilder().Property(member, CreateInpcPropertyAccessor).Build();
        return control.Bind(target, new CompiledBinding(path) { Source = field, Mode = BindingMode.TwoWay, UpdateSourceTrigger = trigger });
    }

    internal static IPropertyInfo Member<T, V>(Func<CommandManager> history, string label,
        Func<T, V> read, Func<T, V, T> write, CommitPolicy? policy, UndoPart? part = null) => new ClrPropertyInfo("Value",
            source => read(((BindableReactiveProperty<T>)source).Value),
            (source, next) =>
            {
                var p = (BindableReactiveProperty<T>)source;
                var value = write(p.Value, (V)next!);
                if (!EqualityComparer<T>.Default.Equals(value, p.Value))
                    CommandBuffer.Begin(history(), label).Set(p, value).Commit(policy ??
                        (part is null ? CommitPolicy.Coalesce(p) : CommitPolicy.Coalesce((p, part))));
            }, typeof(V));
}
