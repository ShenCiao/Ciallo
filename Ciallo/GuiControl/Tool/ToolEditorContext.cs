using Frent;

namespace Ciallo.GuiControl;

// Document-bound models shared by the property dock and transient tool UI.
internal sealed class ToolEditorContext : IDisposable
{
    private DocumentBrushOptions? _stroke, _fill;
    public ToolEditorContext(Entity document)
    {
        Document = document;
        Popups = new ToolPopupPresenter(this);
    }

    public Entity Document { get; }
    public ToolPopupPresenter Popups { get; }
    public DocumentBrushOptions StrokeBrush => _stroke ??= new(Document, stroke: true);
    public DocumentBrushOptions FillBrush => _fill ??= new(Document, stroke: false);

    public void Dispose()
    {
        Popups.Dispose();
        _stroke?.Dispose();
        _fill?.Dispose();
    }
}
