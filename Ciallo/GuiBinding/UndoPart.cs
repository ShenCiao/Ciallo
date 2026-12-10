using Avalonia.Data.Core;
using Ciallo.Command;

namespace Ciallo.GuiBinding;

// ConvertBack alone cannot preserve the other components: a partial edit also needs the current field value.
public abstract class UndoPart
{
    internal abstract IPropertyInfo Member(Func<CommandManager> history, string label, CommitPolicy? policy);

    internal static UndoPart Create<T, V>(Func<T, V> read, Func<T, V, T> write) => new Part<T, V>(read, write);

    private sealed class Part<T, V>(Func<T, V> read, Func<T, V, T> write) : UndoPart
    {
        internal override IPropertyInfo Member(Func<CommandManager> history, string label, CommitPolicy? policy) =>
            UndoField.Member(history, label, read, write, policy, this);
    }
}
