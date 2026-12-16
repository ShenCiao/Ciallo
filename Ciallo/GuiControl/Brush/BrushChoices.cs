using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Editor;
using Frent;
using ObservableCollections;

namespace Ciallo.GuiControl;

internal static class BrushChoices
{
    internal static BrushChoices<Entity> ForDocument(Entity document, bool stroke)
    {
        var brushes = document.Get<BrushManager>();
        return new(stroke ? brushes.StrokeBrushes : brushes.FillBrushes, b => ForDocumentBrush(document, b, stroke));
    }

    internal static BrushChoice ForDocumentBrush(Entity document, Entity brush, bool stroke) =>
        new(document, brush, stroke ? brush.Get<StrokeBrushSetting>().Name : brush.Get<FillBrushSetting>().Name);

    internal static BrushChoices<StrokeBrushSetting> ForLibrary() => new(AppStrokeBrushLibrary.Brushes,
        s => new BrushChoice(default, AppStrokeBrushLibrary.EntityFor(s), s.Name, s));
}

// A one-to-one projection: choice indices are also source indices.
internal sealed class BrushChoices<T>(ObservableList<T> source, Func<T, BrushChoice> project) : IDisposable
{
    private readonly NotifyCollectionChangedSynchronizedViewList<BrushChoice> _items = source.ToNotifyCollectionChanged(project);
    public IReadOnlyList<BrushChoice> Items => _items;
    public ObservableList<T> Source { get; } = source;

    // Drop slots count gaps before the dragged brush is removed.
    public void MoveToSlot(CommandManager history, BrushChoice choice, int slot)
    {
        int from = _items.IndexOf(choice);
        Move(history, from, slot > from ? slot - 1 : slot);
    }

    public void MoveBy(CommandManager history, BrushChoice choice, int delta)
    {
        int from = _items.IndexOf(choice);
        int to = from + delta;
        if (to >= 0 && to < Source.Count) Move(history, from, to);
    }

    private void Move(CommandManager history, int from, int to)
    {
        if (from != to) CommandBuffer.Begin(history, "Move brush").Move(Source, from, to).Commit();
    }

    public void Dispose() => _items.Dispose();
}
