using Avalonia.Data;
using Ciallo.Localization;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using DockTool = Dock.Model.Avalonia.Controls.Tool;

namespace Ciallo.GuiControl;

public partial class DefaultDockLayout : DockControl
{
    protected override Type StyleKeyOverride => typeof(DockControl);
    internal WorkspacePanels Panels { get; }
    internal ScaledDockFactory DockFactory => (ScaledDockFactory)Factory!;
    internal IRootDock Root => (IRootDock)Layout!;
    private Dictionary<string, DockTool> _tools = null!;
    private DocumentDock _page = null!;
    internal DockTool Tool(string id) => _tools[id];
    internal IEnumerable<DockTool> MenuTools => Panels.Slots.Select(slot => Tool(slot.Id));

    public DefaultDockLayout() : this(new WorkspacePanels()) { }

    internal DefaultDockLayout(WorkspacePanels panels)
    {
        InitializeComponent();
        Panels = panels;
        Mount(Root);
        panels.AttachPreview(this);
    }

    internal void Unmount()
    {
        _page.EmptyContent = null;
        foreach (var tool in _tools.Values) tool.Content = null;
    }

    internal void Mount(IRootDock root)
    {
        var nodes = WorkspaceLayout.Nodes(root);
        _page = nodes.OfType<DocumentDock>().Single(d => d.Id == "Workspace");
        _page.EmptyContent = Panels.Page;
        _tools = nodes.OfType<DockTool>().ToDictionary(tool => tool.Id);
        foreach (var (id, label, content) in Panels.Slots)
        {
            var tool = Tool(id);
            tool.Bind(DockTool.TitleProperty, CompiledBinding.Create((Localizer l) => l[label], source: Localizer.Current));
            tool.Content = content;
        }
    }
}
