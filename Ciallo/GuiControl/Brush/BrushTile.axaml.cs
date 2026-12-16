using Avalonia;
using Avalonia.Controls;

namespace Ciallo.GuiControl;

internal partial class BrushTile : Border
{
    public static readonly StyledProperty<string?> KeycapProperty =
        AvaloniaProperty.Register<BrushTile, string?>(nameof(Keycap));
    public string? Keycap { get => GetValue(KeycapProperty); set => SetValue(KeycapProperty, value); }

    public BrushTile() => InitializeComponent();
}
