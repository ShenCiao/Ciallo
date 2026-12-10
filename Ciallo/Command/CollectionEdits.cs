using ObservableCollections;

namespace Ciallo.Command;

public sealed partial class CommandBuffer
{
    public CommandBuffer Insert<T>(IList<T> list, int index, T item) => RecordAtom(() =>
    {
        int slot = index < 0 ? list.Count + index + 1 : index;
        return new Reversible(() => list.Insert(slot, item), () => list.RemoveAt(slot));
    });

    public CommandBuffer RemoveAt<T>(IList<T> list, int index) => RecordAtom(() =>
    {
        T item = list[index];
        return new Reversible(() => list.RemoveAt(index), () => list.Insert(index, item));
    });

    public CommandBuffer ReplaceAt<T>(IList<T> list, int index, T value) => RecordAtom(() =>
    {
        var before = list[index];
        return EqualityComparer<T>.Default.Equals(before, value) ? null :
            new Reversible(() => list[index] = value, () => list[index] = before);
    });

    public CommandBuffer Move<T>(ObservableList<T> list, int from, int to) =>
        RecordAtom(() =>
        {
            ArgumentOutOfRangeException.ThrowIfNegative(to);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(to, list.Count);
            return from == to ? null : new Reversible(() => list.Move(from, to), () => list.Move(to, from));
        });

    public CommandBuffer Include<T>(ObservableHashSet<T> set, T item) where T : notnull => RecordAtom(() => set.Contains(item) ? null :
        new Reversible(() => set.Add(item), () => set.Remove(item)));

    public CommandBuffer Exclude<T>(ObservableHashSet<T> set, T item) where T : notnull => RecordAtom(() => !set.Contains(item) ? null :
        new Reversible(() => set.Remove(item), () => set.Add(item)));

    public CommandBuffer Put<K, V>(IDictionary<K, V> map, K key, V value) where K : notnull => RecordAtom(() =>
    {
        if (!map.TryGetValue(key, out var before))
            return new Reversible(() => map.Add(key, value), () => map.Remove(key));
        return EqualityComparer<V>.Default.Equals(before, value) ? null :
            new Reversible(() => map[key] = value, () => map[key] = before);
    });

    public CommandBuffer RemoveKey<K, V>(IDictionary<K, V> map, K key) where K : notnull => RecordAtom(() =>
        map.TryGetValue(key, out var before) ? new Reversible(() => map.Remove(key), () => map.Add(key, before)) : null);
}
