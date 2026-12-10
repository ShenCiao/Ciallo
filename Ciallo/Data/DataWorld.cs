using Frent;

namespace Ciallo.Data;

/// <summary>Owns a document's entities and data components, without a GUI or renderer.</summary>
public sealed class DataWorld : IDisposable
{
    public World World { get; } = new();
    public Entity Document { get; }

    static DataWorld() => _ = ProjectFormatRegistry.Components.Count;

    // The file reader attaches root components from their stored rows.
    internal DataWorld()
    {
        Document = World.Create();
        Document.Tag<ToSerializeTag>();
    }

    public static DataWorld CreateEmpty()
    {
        var data = new DataWorld();
        var document = data.Document;
        document.Add(new DocumentSetting());
        document.Add(new LayerTreeNode());
        document.Add(new FolderLayerSetting());
        document.Add(new TimelineSetting());
        document.Add(new SelectionManager());
        document.Add(new BrushManager());
        document.Add(new ColorManager());
        return data;
    }

    public void Dispose() => World.Dispose();
}
