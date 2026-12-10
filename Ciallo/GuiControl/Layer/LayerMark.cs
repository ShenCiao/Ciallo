using System.Numerics;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Ciallo.GuiControl;

internal static class LayerMark
{
    internal static void Apply(Button button, Vector4? mark)
    {
        if (mark is { } value)
        {
            var color = DocumentPanels.ColorOf(value);
            if (button.Classes.Contains("layerMarked") && button.Background is ISolidColorBrush current && current.Color == color)
                return;
            button.Background = new ImmutableSolidColorBrush(color);
            button.Classes.Set("layerMarked", true);
        }
        else if (button.Classes.Contains("layerMarked"))
        {
            button.Classes.Set("layerMarked", false);
            button.ClearValue(Button.BackgroundProperty);
        }
    }
}
