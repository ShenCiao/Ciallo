using Avalonia.Controls;
using Avalonia.Markup.Xaml.Templates;

namespace Ciallo.Widget;

internal static class ContextMenus
{
    // Each opening owns its selection/frame snapshot and its popup controls.
    internal static ContextMenu CreateMenu(this Control owner, string resourceKey, object context)
    {
        var template = (DataTemplate)owner.Resources[resourceKey]!;
        var menu = (ContextMenu)template.Build(context)!;
        menu.DataContext = context;
        return menu;
    }
}
