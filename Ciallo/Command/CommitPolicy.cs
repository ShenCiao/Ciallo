namespace Ciallo.Command;

internal enum CommitMode { Separate, Latest, Group, Coalesce }

public readonly struct CommitPolicy
{
    internal CommitMode Mode { get; }
    internal object? Key { get; }
    private CommitPolicy(CommitMode mode, object? key = null) => (Mode, Key) = (mode, key);
    public static CommitPolicy Separate => default;
    public static CommitPolicy Latest => new(CommitMode.Latest);
    public static CommitPolicy Group(object kind) => new(CommitMode.Group, kind);
    public static CommitPolicy Coalesce(object editKey) => new(CommitMode.Coalesce, editKey);
}
