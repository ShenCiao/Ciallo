using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Ciallo.GuiControl;

// In-process only: never serialize a brush or its stamp texture to the OS clipboard.
internal static class BrushTransfer
{
    internal sealed record Drag(BrushGridList Source, BrushChoice Choice)
    {
        private BrushGridList? _hover;

        internal void ShowHint(BrushGridList list, BrushDrop drop, Point point)
        {
            if (_hover != list) ClearHint();
            _hover = list;
            list.ShowDropHint(drop, this, point);
        }

        internal void ClearHint()
        {
            _hover?.HideDropHint();
            _hover = null;
        }
    }

    private static readonly DataFormat<Drag> Format = DataFormat.CreateInProcessFormat<Drag>(
        "Ciallo.Brush"
    );

    internal static void Attach(
        BrushGridList list,
        Func<BrushGridList, bool> accepts,
        Action<Drag, int, bool> transfer
    )
    {
        PointerPressedEventArgs? pressed = null;
        Point start = default;
        BrushChoice? candidate = null;
        list.AddHandler(
            InputElement.PointerPressedEvent,
            (_, e) =>
            {
                pressed = null;
                if (
                    e.GetCurrentPoint(list).Properties.IsLeftButtonPressed
                    && e.Source is Visual source && !source.GetSelfAndVisualAncestors().OfType<Button>().Any()
                    && Row(source)?.DataContext is BrushChoice b
                )
                {
                    pressed = e;
                    start = e.GetPosition(list);
                    candidate = b;
                }
            },
            RoutingStrategies.Tunnel
        );
        list.AddHandler(
            InputElement.PointerMovedEvent,
            async (_, e) =>
            {
                if (
                    pressed is not { } p
                    || !e.GetCurrentPoint(list).Properties.IsLeftButtonPressed
                    || ((Vector)(e.GetPosition(list) - start)).Length < 5
                )
                    return;
                pressed = null;
                using var data = new DataTransfer();
                var drag = new Drag(list, candidate!);
                data.Add(DataTransferItem.Create(Format, drag));
                try { await DragDrop.DoDragDropAsync(p, data, DragDropEffects.Copy | DragDropEffects.Move); }
                finally { drag.ClearHint(); }
            },
            RoutingStrategies.Tunnel
        );
        list.AddHandler(
            InputElement.PointerReleasedEvent,
            (_, _) => pressed = null,
            RoutingStrategies.Tunnel
        );
        DragDrop.SetAllowDrop(list, true);
        list.AddHandler(DragDrop.DragEnterEvent, Hover);
        list.AddHandler(DragDrop.DragOverEvent, Hover);
        list.AddHandler(DragDrop.DragLeaveEvent, (_, _) => list.HideDropHint());
        void Hover(object? sender, DragEventArgs e)
        {
            if (e.DataTransfer.TryGetValue(Format) is not { } d || !accepts(d.Source))
                return;
            var point = e.GetPosition(list.Grid);
            d.ShowHint(list, list.Grid.DropAt(point, d.Source != list), point);
            e.DragEffects = d.Source == list ? DragDropEffects.Move : DragDropEffects.Copy;
            e.Handled = true;
        }
        list.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (e.DataTransfer.TryGetValue(Format) is not { } d || !accepts(d.Source))
                return;
            var drop = list.Grid.DropAt(e.GetPosition(list.Grid), d.Source != list);
            d.ClearHint();
            transfer(d, drop.Slot, drop.Replace);
            e.Handled = true;
        });
        static ListBoxItem? Row(object? source) =>
            source is ListBoxItem item
                ? item
                : (source as Visual)?.FindAncestorOfType<ListBoxItem>();
    }
}
