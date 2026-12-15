using Avalonia.Controls;
using Avalonia.Layout;
using Ciallo.Data;
using Frent;
using R3;

namespace Ciallo.GuiControl;

// Dock may move these hosts to another window. A layout reset reuses the same hosts;
// a document switch replaces only their contents and the subscriptions belonging to that document.
internal sealed class WorkspacePanels : IDisposable
{
    private readonly WelcomePanel _welcome = new();
    private readonly CompositeDisposable _document = new();
    public ToolPanel Tools { get; } = new();
    public ContentControl Properties { get; } = Host();
    public ContentControl Page { get; } = Host();
    public ContentControl Navigator { get; } = Host();
    public ContentControl Color { get; } = Host();
    public ContentControl Layers { get; } = Host();
    public ContentControl Timeline { get; } = Host();

    internal IEnumerable<(string Id, string Label, Control Content)> Slots =>
        [("Tools", "Tools", Tools), ("ToolProperties", "Tool properties", Properties),
         ("Navigator", "Navigator", Navigator), ("Layers", "Layers", Layers),
         ("Color", "Color", Color), ("Timeline", "Timeline", Timeline)];

    private static ContentControl Host() => new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch,
    };

    internal void AttachPreview(DefaultDockLayout workspace) => PreviewDocument.Attach(workspace, doc =>
    {
        ShowDocument(doc);
        return Disposable.Create(ClearDocument);
    });

    internal void ShowDocument(Entity document)
    {
        ClearDocument();
        Tools.IsVisible = Properties.IsVisible = !document.IsNull;
        if (document.IsNull)
        {
            Page.Content = _welcome;
            return;
        }

        var editors = new ToolEditorContext(document);
        if (Design.IsDesignMode)
        {
            // Leave the canvas host empty in the design preview.
            Navigator.Content = new NavigatorPanel();
        }
        else
        {
            var canvas = new DocumentCanvas(document);
            Page.Content = canvas;
            Navigator.Content = new NavigatorPanel(canvas).AddTo(_document);
            new ToolPopupPresenter(editors).AddTo(_document);
            canvas.AddTo(_document);
        }
        document.Get<SelectionManager>().IsPlayingOrScrubbing.Subscribe(preview => Tools.IsEnabled = !preview).AddTo(_document);
        Properties.Content = new ToolPropertyPanel(editors).AddTo(_document);
        editors.AddTo(_document);
        var panels = new DocumentPanels(document).AddTo(_document);
        Layers.Content = panels.LayerPanel;
        Timeline.Content = panels.Timeline;
        Color.Content = new ColorPanel(document).AddTo(_document);
    }

    internal void OpenDocument(string path, Window owner)
    {
        if (!_welcome.OpenDocument(path) && Page.Content is DocumentCanvas)
            _ = ShortcutDialogs.Message(owner, _welcome.OpenError.Text!);
    }

    private void ClearDocument()
    {
        Properties.IsVisible = false;
        Properties.Content = Navigator.Content = Page.Content = Color.Content = Layers.Content = Timeline.Content = null;
        _document.Clear();
    }

    public void Dispose()
    {
        ClearDocument();
        _document.Dispose();
        Tools.Dispose();
        _welcome.Dispose();
    }
}
