using Ciallo.Command;
using Ciallo.Data;
using Ciallo.GuiBinding;
using Ciallo.Widget;
using Frent;
using R3;

namespace Ciallo.GuiControl;

internal static class DocumentColorControls
{
    internal static IDisposable BindSwatches(PickerSwatches picker, Entity document) => document.IsNull
        ? Disposable.Empty
        : UndoField.Bind(picker, PickerSwatches.PaletteProperty, document.Get<ColorManager>().Swatches,
            document.Get<CommandManager>(), "Edit color swatches", CommitPolicy.Separate);
}
