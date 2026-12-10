using Avalonia.Controls;
using Ciallo.Data;
using Ciallo.GuiBinding;
using Frent;

namespace Ciallo.GuiControl;

internal sealed partial class ColorPanel : ScrollViewer, IDisposable
{
    protected override Type StyleKeyOverride => typeof(ScrollViewer);
    private readonly IDisposable _swatches = R3.Disposable.Empty;

    public ColorPanel()
    {
        InitializeComponent();
        PreviewDocument.Attach(this, Bind);
    }

    internal ColorPanel(Entity document)
    {
        InitializeComponent();
        _swatches = Bind(document);
    }

    private IDisposable Bind(Entity document)
    {
        EditScope.SetHistory(this, document.Get<CommandManager>());
        DataContext = document.Get<ColorManager>();
        return DocumentColorControls.BindSwatches(CurrentColorPicker.Swatches, document);
    }

    public void Dispose() => _swatches.Dispose();
}
