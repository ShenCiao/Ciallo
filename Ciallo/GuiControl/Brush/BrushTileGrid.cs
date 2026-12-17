using Avalonia;
using Ciallo.Widget;

namespace Ciallo.GuiControl;

internal readonly record struct BrushDrop(int Slot, bool Replace);

internal sealed class BrushTileGrid : ScalingTileGrid
{
    internal BrushDrop DropAt(Point point, bool crossList)
    {
        int slot = Layout.InsertionSlot(point);
        if (crossList)
        {
            // A pointer over a tile resolves to the insertion slot just before or just after it.
            for (int i = Math.Max(0, slot - 1); i < Math.Min(Layout.Count, slot + 1); i++)
            {
                var cell = Layout.ItemRect(i);
                if (cell.Deflate(new Thickness(cell.Width * .15, cell.Height * .25)).Contains(point))
                    return new(i, true);
            }
        }
        return new(slot, false);
    }

    internal (Rect Cell, Thickness Edges) HintCell(BrushDrop drop, Point point, double emptyWidth)
    {
        const double line = 3;
        if (Layout.Count == 0) return (new Rect(0, 0, emptyWidth, line), new Thickness(0, line, 0, 0));
        if (drop.Replace) return (Layout.ItemRect(drop.Slot), new Thickness(line));
        // A row break can be shown on either row. Mark the side where the pointer actually is.
        bool after = drop.Slot == Layout.Count || (Layout.Columns > 1 && drop.Slot > 0
            && drop.Slot % Layout.Columns == 0 && point.Y < Layout.ItemRect(drop.Slot).Y);
        var cell = Layout.ItemRect(after ? drop.Slot - 1 : drop.Slot);
        return (cell, Layout.Columns == 1
            ? new Thickness(0, after ? 0 : line, 0, after ? line : 0)
            : new Thickness(after ? 0 : line, 0, after ? line : 0, 0));
    }
}
