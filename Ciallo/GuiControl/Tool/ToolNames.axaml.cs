using Avalonia;
using Avalonia.Controls;
using Ciallo.Localization;

namespace Ciallo.GuiControl;

internal static class ToolNames
{
    internal static string Get(object tool) => Localizer.Current[(string)Application.Current!.FindResource(tool)!];
}
