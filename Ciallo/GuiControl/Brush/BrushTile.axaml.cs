using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Ciallo.Command;

namespace Ciallo.GuiControl;

internal enum BrushEye { Hidden, Indicator, Toggle }

internal partial class BrushTile : Border
{
    public static readonly AttachedProperty<BrushEye> EyeProperty =
        AvaloniaProperty.RegisterAttached<BrushTile, Control, BrushEye>(nameof(Eye), inherits: true);
    public static BrushEye GetEye(Control control) => control.GetValue(EyeProperty);
    public static void SetEye(Control control, BrushEye value) => control.SetValue(EyeProperty, value);
    public BrushEye Eye { get => GetEye(this); set => SetEye(this, value); }

    private void ToggleVisibility(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        var choice = (BrushChoice)DataContext!;
        BrushEdits.ToggleVisibility(choice.Document, choice.Brush);
    }

    public static readonly StyledProperty<string?> KeycapProperty =
        AvaloniaProperty.Register<BrushTile, string?>(nameof(Keycap));
    public string? Keycap { get => GetValue(KeycapProperty); set => SetValue(KeycapProperty, value); }

    public BrushTile() => InitializeComponent();
}
