using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Selection;
using Ciallo.Localization;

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

    internal BrushTileGrid Grid => (BrushTileGrid)ItemsPanelRoot!;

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
