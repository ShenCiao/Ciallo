using Frent;

namespace Ciallo.GuiControl;

// Document-bound models shared by the property dock and transient tool UI.
internal sealed class ToolEditorContext(Entity document) : IDisposable
{
    private DocumentBrushOptions? _stroke, _fill;
    public Entity Document => document;
    public DocumentBrushOptions StrokeBrush => _stroke ??= new(document, stroke: true);
    public DocumentBrushOptions FillBrush => _fill ??= new(document, stroke: false);

    public void Dispose()
    {
        _stroke?.Dispose();
        _fill?.Dispose();
    }
}
