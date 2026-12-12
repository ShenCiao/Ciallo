using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Avalonia.Collections;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Serializer.SystemTextJson;
using DockTool = Dock.Model.Avalonia.Controls.Tool;

[assembly: DockJsonSourceGeneration]

namespace Ciallo.GuiControl;

// Node numbers refer to this snapshot's containment order, not Dock.Id: floating a pane can copy its Id.
internal sealed record WorkspaceLayout(JsonElement Dock, Dictionary<int, double> Collapsed,
    Dictionary<string, int> ReturnTo, bool[] OpenWindows)
{
    // Dock nodes also inherit StyledElement. The live controls and binding contexts belong to
    // WorkspacePanels, not to the persisted layout. Mount reconnects them after deserialization.
    private static readonly DockSerializer Serializer = new(new DockSystemTextJsonResolver().WithAddedModifier(type =>
    {
        if (!typeof(Avalonia.StyledElement).IsAssignableFrom(type.Type)) return;
        for (int i = type.Properties.Count - 1; i >= 0; --i)
            if (type.Properties[i].Name is "DataContext" or "Context" or "EmptyContent" or "Resources" or "Transitions")
                type.Properties.RemoveAt(i);
    }));

    internal static List<IDockable> Nodes(IRootDock root)
    {
        var nodes = new List<IDockable>();
        var visited = new HashSet<IDockable>();
        void Visit(IDockable node)
        {
            if (node == null || !visited.Add(node)) throw new InvalidDataException("Invalid dock containment.");
            nodes.Add(node);
            if (node is IDock dock)
                foreach (var child in dock.VisibleDockables ?? []) Visit(child);
            if (node is not IRootDock r) return;
            foreach (var list in new[] { r.HiddenDockables, r.LeftPinnedDockables, r.RightPinnedDockables,
                         r.TopPinnedDockables, r.BottomPinnedDockables })
                foreach (var child in list ?? []) Visit(child);
            // PinnedDock is only a preview of tools already present in the edge lists.
            foreach (var window in r.Windows ?? []) Visit(window?.Layout ?? throw new InvalidDataException("Missing floating layout."));
        }
        Visit(root);
        return nodes;
    }

    internal static WorkspaceLayout Capture(IRootDock root)
    {
        var windows = root.Windows!;
        foreach (var window in windows) window.Save();
        var nodes = Nodes(root);
        var collapsed = new Dictionary<int, double>();
        var returnTo = new Dictionary<string, int>();
        for (int i = 0; i < nodes.Count; i++)
        {
            var n = nodes[i];
            if (double.IsFinite(n.CollapsedProportion)) collapsed.Add(i, n.CollapsedProportion);
            if (n is not DockTool tool) continue;
            var pane = tool.OriginalOwner ?? (tool.Factory!.IsDockablePinned(tool) ? tool.Owner : null);
            if (pane is IToolDock or IDocumentDock) returnTo.Add(tool.Id, nodes.IndexOf(pane));
        }
        using var json = JsonDocument.Parse(Serializer.Serialize<IDock>(root));
        return new(json.RootElement.Clone(), collapsed, returnTo, windows.Select(w => w.Host != null).ToArray());
    }

    internal IRootDock Read(WorkspacePanels panels)
    {
        if (Dock.ValueKind != JsonValueKind.Object || Serializer.Deserialize<IDock>(Dock.GetRawText()) is not IRootDock root ||
            Collapsed == null || ReturnTo == null || OpenWindows == null || root.Windows?.Count != OpenWindows.Length)
            throw new InvalidDataException("Invalid workspace layout.");
        var nodes = Nodes(root);
        var tools = nodes.OfType<DockTool>().ToDictionary(t => t.Id);
        if (!tools.Keys.ToHashSet().SetEquals(panels.Slots.Select(s => s.Id)) ||
            nodes.OfType<DocumentDock>().Count(d => d.Id == "Workspace") != 1)
            throw new InvalidDataException("Layout does not match the editor panels.");
        foreach (var (index, value) in Collapsed)
        {
            if ((uint)index >= nodes.Count || !double.IsFinite(value) || value < 0)
                throw new InvalidDataException("Invalid collapsed proportion.");
            nodes[index].CollapsedProportion = value;
        }
        foreach (var (id, index) in ReturnTo)
        {
            if ((uint)index >= nodes.Count || nodes[index] is not (IToolDock or IDocumentDock) || !tools.TryGetValue(id, out var tool))
                throw new InvalidDataException("Invalid panel return location.");
            tool.OriginalOwner = nodes[index];
        }
        foreach (var r in nodes.OfType<IRootDock>())
        {
            // Dock's edge strips must keep receiving collection notifications after a restore.
            r.HiddenDockables = new AvaloniaList<IDockable>(r.HiddenDockables ?? []);
            if (r.HiddenDockables.Any(t => t is not DockTool || t.OriginalOwner == null)) throw new InvalidDataException("Missing hidden panel location.");
            r.LeftPinnedDockables = new AvaloniaList<IDockable>(r.LeftPinnedDockables ?? []);
            r.RightPinnedDockables = new AvaloniaList<IDockable>(r.RightPinnedDockables ?? []);
            r.TopPinnedDockables = new AvaloniaList<IDockable>(r.TopPinnedDockables ?? []);
            r.BottomPinnedDockables = new AvaloniaList<IDockable>(r.BottomPinnedDockables ?? []);
            r.PinnedDock = null;
        }
        foreach (var w in root.Windows!)
            if (w.Layout!.Window != w || w.Layout.Windows?.Count > 0 || !double.IsFinite(w.X) || !double.IsFinite(w.Y) ||
                !double.IsFinite(w.Width) || w.Width <= 0 || !double.IsFinite(w.Height) || w.Height <= 0)
                throw new InvalidDataException("Invalid floating window.");
        return root;
    }
}
