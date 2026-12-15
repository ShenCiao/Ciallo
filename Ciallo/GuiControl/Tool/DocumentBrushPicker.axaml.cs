using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Ciallo.Prefab;

namespace Ciallo.GuiControl;

internal sealed partial class DocumentBrushPicker : Grid
{
    public static double PaletteHeightLimit => 4 * BrushPrefab.SampleSize.Height;
    public static readonly StyledProperty<ICommand> DismissCommandProperty =
        AvaloniaProperty.Register<DocumentBrushPicker, ICommand>(nameof(DismissCommand));
    public ICommand DismissCommand
    {
        get => GetValue(DismissCommandProperty);
        set => SetValue(DismissCommandProperty, value);
    }

    public DocumentBrushPicker()
    {
        InitializeComponent();
        PreviewDocument.Attach(this, doc =>
        {
            var options = new DocumentBrushOptions(doc, stroke: true);
            DataContext = options;
            return options;
        }, () => DataContext == null);
    }

    private void Choose(object? sender, TappedEventArgs e)
    {
        if (e.Source is Visual source && source.GetSelfAndVisualAncestors().OfType<ListBoxItem>().FirstOrDefault() is { } row)
            Accept((BrushChoice)row.DataContext!);
    }

    private void Confirm(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Palette.SelectedItem is not BrushChoice choice) return;
        e.Handled = true;
        Accept(choice);
    }

    // Browsing with the keyboard is provisional. Accepting the current brush also dismisses the picker.
    private void Accept(BrushChoice choice)
    {
        ((DocumentBrushOptions)DataContext!).Selected = choice;
        DismissCommand.Execute(null);
    }
}
