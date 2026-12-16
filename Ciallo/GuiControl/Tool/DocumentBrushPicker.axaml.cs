using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Ciallo.Widget;

namespace Ciallo.GuiControl;

// The document supplies the palette. Each caller decides what a confirmed choice changes.
internal sealed record BrushPickerModel(DocumentBrushOptions Options, BrushChoice? Selected,
    Action<BrushChoice> Accept, bool ShowMarker = false)
{
    public static BrushPickerModel Working(DocumentBrushOptions options, bool showMarker = false) =>
        new(options, options.Selected, choice => options.Selected = choice, showMarker);
}

internal sealed partial class DocumentBrushPicker : Grid
{
    internal static readonly FlyoutSizeKey PopupSize = new(minimumEms: new Size(21, 12));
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
        AddHandler(KeyDownEvent, PickByNumber, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, (_, e) => e.Handled = true, RoutingStrategies.Tunnel);
        PreviewDocument.Attach(this, doc =>
        {
            var options = new DocumentBrushOptions(doc, stroke: true);
            DataContext = BrushPickerModel.Working(options);
            return options;
        }, () => DataContext == null);
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        // Take focus after the flyout's initial focus traversal, even when the palette is empty.
        Focus();
    }

    // The number belongs to a position in the document, not to a brush or a visible grid cell.
    private static string? Keycap(int index) => index is >= 0 and < 9 ? (index + 1).ToString() : null;
    private void PrepareTile(object? sender, ContainerPreparedEventArgs e) => e.Container.Tag = Keycap(e.Index);
    private void RenumberTile(object? sender, ContainerIndexChangedEventArgs e) => e.Container.Tag = Keycap(e.NewIndex);

    private void Choose(object? sender, TappedEventArgs e)
    {
        if (e.Source is Visual source && source.GetSelfAndVisualAncestors().OfType<ListBoxItem>().FirstOrDefault() is { } row)
            Accept((BrushChoice)row.DataContext!);
    }

    private void PickByNumber(object? sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (e.KeyModifiers != KeyModifiers.None) return;
        int index = e.Key switch
        {
            >= Key.D1 and <= Key.D9 => e.Key - Key.D1,
            >= Key.NumPad1 and <= Key.NumPad9 => e.Key - Key.NumPad1,
            _ => -1
        };
        if (index >= 0 && index < Palette.ItemCount) Accept((BrushChoice)Palette.Items[index]!);
    }

    private void Accept(BrushChoice choice)
    {
        ((BrushPickerModel)DataContext!).Accept(choice);
        DismissCommand.Execute(null);
    }
}
