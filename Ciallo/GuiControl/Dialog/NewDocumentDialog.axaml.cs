using System.Numerics;
using Avalonia.Controls;
using Ciallo.Data;
using Ciallo.Localization;

namespace Ciallo.GuiControl;

internal sealed record NewDocumentSettings(string Name, Vector2 Size, Vector4 Background, bool Animation);

internal sealed partial class NewDocumentDialog : EditorDialog
{
    public NewDocumentDialog()
    {
        InitializeComponent();
        CanvasWidth.Maximum = CanvasHeight.Maximum = DocumentSetting.MaxReferenceDimension;
        BackgroundColor.Value = Vector4.One;
        Preset.SelectionChanged += (_, _) =>
        {
            bool animation = Preset.SelectedIndex == 0;
            CanvasWidth.Value = animation ? 1920 : 3000;
            CanvasHeight.Value = animation ? 1080 : 3000;
        };

        var create = new Button { Content = Localizer.Current["NewDocument"] };
        ShortcutDialogs.AddActions(this, Actions, create);
        void UpdateCreateButton() => create.IsEnabled = !string.IsNullOrWhiteSpace(DocumentName.Text)
            && CanvasWidth.Value > 0 && CanvasHeight.Value > 0;
        DocumentName.TextChanged += (_, _) => UpdateCreateButton();
        CanvasWidth.ValueChanged += (_, _) => UpdateCreateButton();
        CanvasHeight.ValueChanged += (_, _) => UpdateCreateButton();
        UpdateCreateButton();
        create.Click += (_, _) => Close(new NewDocumentSettings(DocumentName.Text!.Trim(),
            new((float)CanvasWidth.Value!.Value, (float)CanvasHeight.Value!.Value),
            BackgroundColor.Value ?? Vector4.Zero, Preset.SelectedIndex == 0));
        Opened += (_, _) => { DocumentName.Focus(); DocumentName.SelectAll(); };
    }

    internal static Task<NewDocumentSettings?> Prompt(Window owner) => new NewDocumentDialog().ShowFor<NewDocumentSettings?>(owner);
}
