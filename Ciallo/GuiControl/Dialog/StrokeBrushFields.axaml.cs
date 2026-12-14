using Avalonia.Controls;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Editor;
using Ciallo.GuiBinding;
using Frent;

namespace Ciallo.GuiControl;

internal sealed partial class StrokeBrushFields : StackPanel
{
    public StrokeBrushFields() => InitializeComponent();

    internal StrokeBrushFields(StrokeBrushSetting brush, Entity document, CommandManager history) : this()
    {
        EditScope.SetHistory(this, history);
        Rgb.PaletteDocument = document;
        DataContext = brush;
        UndoField.Bind<float?, bool?>(OwnRadius, CheckBox.IsCheckedProperty, brush.IndependentRadius,
            history, "Independent radius", radius => radius.HasValue,
            enabled => enabled == true ? brush.IndependentRadius.Value ?? CurrentRadius() : null, CommitPolicy.Separate);

        float CurrentRadius()
        {
            var source = document.IsNull ? AppDocumentManager.WorkingDocument.CurrentValue : document;
            return source.IsNull ? BrushManager.DefaultStrokeRadius : source.Get<BrushManager>().CurrentStrokeRadius.Value;
        }
    }
}
