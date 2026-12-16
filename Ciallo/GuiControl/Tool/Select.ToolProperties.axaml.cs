using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Ciallo.Tool;

namespace Ciallo.GuiControl;

internal sealed partial class PolylineSelectToolProperties
{
    private void ChangeStrokeBrush(object? sender, RoutedEventArgs e) => ChangeBrush((Button)sender!, stroke: true);
    private void ChangeFillBrush(object? sender, RoutedEventArgs e) => ChangeBrush((Button)sender!, stroke: false);

    private static void ChangeBrush(Button button, bool stroke)
    {
        var editors = button.GetLogicalAncestors().OfType<ToolPropertyPanel>().First().Editors;
        var tool = (PolylineSelectTool)button.DataContext!;
        var options = stroke ? editors.StrokeBrush : editors.FillBrush;
        var used = stroke ? tool.UsedStrokeBrushes : tool.UsedFillBrushes;
        var selected = used.Where(b => b.Selected).Take(2).ToArray();
        var current = selected.Length == 1 ? selected[0].Preview : null;
        editors.Popups.ShowAt(button, new BrushPickerModel(options, current,
            choice => tool.AssignBrush(choice.Brush, stroke), ShowMarker: !stroke && tool.HasSelectedFillMarkers));
    }
}
