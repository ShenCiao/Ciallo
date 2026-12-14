using Ciallo.Editor;
using Ciallo.Input;
using Ciallo.Localization;
using Avalonia.Controls;
using Avalonia.Input;
using Ciallo.Data;
using R3;

namespace Ciallo.GuiControl;

internal sealed partial class BrushEditorDialog : EditorDialog
{
    public BrushEditorDialog() => InitializeComponent();

    public static async Task Edit(Window owner, BrushChoice brush, CommandManager history)
    {
        using var life = new CompositeDisposable();
        var w = new BrushEditorDialog { Title = Localizer.Current[brush.Library != null ? "Library brush settings" : "Document brush settings"] };
        w.PreviewHost.Child = new BrushDetail(brush.Preview);
        w.FieldsHost.Content = new StrokeBrushFields(brush.Library ?? brush.Brush.Get<StrokeBrushSetting>(), brush.Document, history);
        history
            .HistoryNavigated.Subscribe(_ =>
            {
                bool exists =
                    brush.Library != null
                        ? AppStrokeBrushLibrary.Brushes.Contains(brush.Library)
                        : brush.Brush.IsAlive && brush.Brush.Tagged<ToSerializeTag>();
                if (!exists)
                    w.Close();
            })
            .AddTo(life);
        using var keys = BindKeys(w, history);
        await w.ShowFor(owner, DialogKind.BrushEditor);
    }

    internal static IDisposable BindKeys(Window w, CommandManager history)
    {
        void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if (history.HasUndo && AppHotkeys.Edit.Undo.IsPressedBy(e))
            {
                history.Undo();
                e.Handled = true;
            }
            else if (history.HasRedo && AppHotkeys.Edit.Redo.IsPressedBy(e))
            {
                history.Redo();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                w.Close();
                e.Handled = true;
            }
        }
        w.KeyDown += OnKeyDown;
        return Disposable.Create(() => w.KeyDown -= OnKeyDown);
    }
}
