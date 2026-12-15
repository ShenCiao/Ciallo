using Ciallo.Data;
using Ciallo.Localization;
using Avalonia.Controls;
using Frent;

namespace Ciallo.GuiControl;

internal sealed class BrushLibraryDialog : EditorDialog
{
    // Application brushes and their previews live independently of any open document.
    private readonly BrushChoices<StrokeBrushSetting> _library = BrushChoices.ForLibrary();

    protected override void OnClosed(EventArgs e)
    {
        _library.Dispose();
        base.OnClosed(e);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e); // Let placement capture the still-visible normal bounds.
        if (IsVisible && e.CloseReason is WindowCloseReason.WindowClosing or WindowCloseReason.OwnerWindowClosing)
        {
            // A floating owner may close without the editor itself exiting.
            if (e.CloseReason == WindowCloseReason.WindowClosing) e.Cancel = true;
            Hide();
        }
    }

    internal async Task Open(Window owner, Entity doc)
    {
        // With a document open, both brush panes intentionally share its undo history.
        using var standalone = doc.IsNull ? new CommandManager() : null;
        var history = standalone ?? doc.Get<CommandManager>();
        using var palette = doc.IsNull ? null : BrushChoices.ForDocument(doc, stroke: true);
        Title = Localizer.Current["Brush library"];
        WindowState = WindowState.Normal;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        MinWidth = 360;
        MinHeight = 320;
        Width = doc.IsNull ? 480 : 880;
        Height = 630;
        Content = new BrushLibraryView(doc, history, _library, palette);
        using var keys = BrushEditorDialog.BindKeys(this, history);
        try { await ShowFor(owner, doc.IsNull ? DialogKind.BrushLibrary : DialogKind.BrushLibraryWithDocument); }
        finally { Content = null; }
    }
}
