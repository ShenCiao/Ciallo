using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Selection;
using Ciallo.Localization;
using Ciallo.Prefab;
using Ciallo.Widget;

namespace Ciallo.GuiControl;

internal partial class BrushGridList : ListBox
{
    protected override Type StyleKeyOverride => typeof(ListBox);

    public BrushGridList()
    {
        Selection = new BrushSelection();
        InitializeComponent();
        if (Design.IsDesignMode) ItemsSource = PreviewSamples.SampleBrushes;
    }

    private sealed class BrushSelection : SelectionModel<BrushChoice>
    {
        protected override void OnSourceCollectionChanged(NotifyCollectionChangedEventArgs e)
        {
            // The default selection model treats moving the selected item as deleting it.
            if (e.Action == NotifyCollectionChangedAction.Move && SelectedIndex == e.OldStartingIndex)
                SelectedIndex = e.NewStartingIndex;
            else
                base.OnSourceCollectionChanged(e);
        }
    }

    internal BrushGridPanel Grid => (BrushGridPanel)ItemsPanelRoot!;

    internal void ShowDropHint(BrushDrop drop, BrushTransfer.Drag drag, Point gridPoint)
    {
        var grid = Grid;
        var (cell, edges) = grid.HintCell(drop, gridPoint, Bounds.Width);
        var origin = grid.TranslatePoint(cell.Position, this)!.Value;
        Canvas.SetLeft(DropMark, origin.X);
        Canvas.SetTop(DropMark, origin.Y);
        DropMark.Width = cell.Width;
        DropMark.Height = cell.Height;
        DropMark.BorderThickness = edges;

        var action = drop.Replace ? "Replace brush" : drag.Source == this ? "Reorder brushes" : "Copy brush here";
        DragText.Text = $"{drag.Choice.Name.Value} · {Localizer.Current[action]}";
        DropHint.IsVisible = true;
        DragCaption.MaxWidth = Bounds.Width;
        DragCaption.Measure(Bounds.Size);
        var pointer = grid.TranslatePoint(gridPoint, this)!.Value;
        var label = DragCaption.DesiredSize;
        const double gap = 12;
        Canvas.SetLeft(DragCaption, Math.Clamp(pointer.X + gap, 0, Math.Max(0, Bounds.Width - label.Width)));
        Canvas.SetTop(DragCaption, pointer.Y + gap + label.Height <= Bounds.Height
            ? pointer.Y + gap : Math.Max(0, pointer.Y - gap - label.Height));
    }

    internal void HideDropHint() => DropHint.IsVisible = false;
}

internal readonly record struct BrushDrop(int Slot, bool Replace);

internal sealed class BrushGridPanel : AdaptiveGridPanel
{
    public BrushGridPanel()
    {
        var sample = BrushPrefab.SampleSize;
        MinRowHeight = 64;
        MaxRowHeight = sample.Height;
        AspectRatio = (double)sample.Width / sample.Height;
    }

    internal BrushDrop DropAt(Point point, bool crossList)
    {
        int slot = InsertionSlot(point);
        if (crossList)
        {
            // A pointer over a tile resolves to the insertion slot just before or just after it.
            for (int i = Math.Max(0, slot - 1); i < Math.Min(LayoutChildCount, slot + 1); i++)
            {
                var cell = ItemRect(i);
                if (cell.Deflate(new Thickness(cell.Width * .15, cell.Height * .25)).Contains(point))
                    return new(i, true);
            }
        }
        return new(slot, false);
    }

    internal (Rect Cell, Thickness Edges) HintCell(BrushDrop drop, Point point, double emptyWidth)
    {
        const double line = 3;
        if (LayoutChildCount == 0) return (new Rect(0, 0, emptyWidth, line), new Thickness(0, line, 0, 0));
        if (drop.Replace) return (ItemRect(drop.Slot), new Thickness(line));
        // A row break can be shown on either row. Mark the side where the pointer actually is.
        bool after = drop.Slot == LayoutChildCount || (Cols > 1 && drop.Slot > 0 && drop.Slot % Cols == 0 && point.Y < ItemRect(drop.Slot).Y);
        var cell = ItemRect(after ? drop.Slot - 1 : drop.Slot);
        return (cell, Cols == 1 ? new Thickness(0, after ? 0 : line, 0, after ? line : 0)
                               : new Thickness(after ? 0 : line, 0, after ? line : 0, 0));
    }
}
