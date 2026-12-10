using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace Ciallo.Widget;

/// <summary>A responsive grid with uniform thumbnail cells that grow vertically to fit their captions.</summary>
/// <remarks>In a ScrollViewer, reserve vertical scrollbar space with VerticalScrollBarVisibility=Visible
/// to prevent width/height oscillation at the overflow threshold.</remarks>
public class AdaptiveGridPanel : Panel, INavigableContainer
{
    public static readonly StyledProperty<double> MinRowHeightProperty =
        AvaloniaProperty.Register<AdaptiveGridPanel, double>(nameof(MinRowHeight), 48,
            validate: value => double.IsFinite(value) && value > 0);
    public static readonly StyledProperty<double> MaxRowHeightProperty =
        AvaloniaProperty.Register<AdaptiveGridPanel, double>(nameof(MaxRowHeight), double.PositiveInfinity,
            validate: value => value > 0);
    public static readonly StyledProperty<double> AspectRatioProperty =
        AvaloniaProperty.Register<AdaptiveGridPanel, double>(nameof(AspectRatio), 1,
            validate: value => double.IsFinite(value) && value > 0);
    public static readonly StyledProperty<double> HorizontalSpacingProperty =
        AvaloniaProperty.Register<AdaptiveGridPanel, double>(nameof(HorizontalSpacing),
            validate: value => double.IsFinite(value) && value >= 0);
    public static readonly StyledProperty<double> VerticalSpacingProperty =
        AvaloniaProperty.Register<AdaptiveGridPanel, double>(nameof(VerticalSpacing),
            validate: value => double.IsFinite(value) && value >= 0);

    static AdaptiveGridPanel() => AffectsMeasure<AdaptiveGridPanel>(MinRowHeightProperty,
        MaxRowHeightProperty, AspectRatioProperty, HorizontalSpacingProperty, VerticalSpacingProperty);

    public double MinRowHeight { get => GetValue(MinRowHeightProperty); set => SetValue(MinRowHeightProperty, value); }
    public double MaxRowHeight { get => GetValue(MaxRowHeightProperty); set => SetValue(MaxRowHeightProperty, value); }
    public double AspectRatio { get => GetValue(AspectRatioProperty); set => SetValue(AspectRatioProperty, value); }
    public double HorizontalSpacing { get => GetValue(HorizontalSpacingProperty); set => SetValue(HorizontalSpacingProperty, value); }
    public double VerticalSpacing { get => GetValue(VerticalSpacingProperty); set => SetValue(VerticalSpacingProperty, value); }

    protected int Cols { get; private set; }
    protected Size ItemSize { get; private set; }
    protected int LayoutChildCount { get; private set; }

    protected virtual Control[] GetLayoutChildren() => Children.Where(child => child.IsVisible).ToArray();

    protected (int Columns, Size CellSize) CalculateLayout(double width, int childCount)
    {
        if (childCount == 0) return (0, default);
        if (!double.IsFinite(width)) width = childCount * MinRowHeight * AspectRatio + (childCount - 1) * HorizontalSpacing;
        var columns = (int)Math.Clamp(Math.Floor((width + HorizontalSpacing) /
            (MinRowHeight * AspectRatio + HorizontalSpacing)), 1, childCount);
        var slotWidth = Math.Max(0, (width - (columns - 1) * HorizontalSpacing) / columns);
        var cellWidth = Math.Min(slotWidth, MaxRowHeight * AspectRatio);
        return (columns, new Size(cellWidth, cellWidth / AspectRatio));
    }

    private double _contentHeight;

    protected override Size MeasureOverride(Size availableSize)
    {
        var children = GetLayoutChildren();
        var (columns, size) = CalculateLayout(availableSize.Width, children.Length);
        _contentHeight = 0;
        foreach (var child in children)
        {
            child.Measure(size.WithHeight(double.PositiveInfinity));
            _contentHeight = Math.Max(_contentHeight, child.DesiredSize.Height);
        }
        if (columns == 0) return default;
        var rows = (children.Length + columns - 1) / columns;
        return new Size(columns * size.Width + (columns - 1) * HorizontalSpacing,
            rows * Math.Max(size.Height, _contentHeight) + (rows - 1) * VerticalSpacing);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var children = GetLayoutChildren();
        (Cols, ItemSize) = CalculateLayout(finalSize.Width, children.Length);
        ItemSize = ItemSize.WithHeight(Math.Max(ItemSize.Height, _contentHeight));
        LayoutChildCount = children.Length;
        for (var i = 0; i < children.Length; i++) children[i].Arrange(ItemRect(i));
        return finalSize;
    }

    IInputElement? INavigableContainer.GetControl(NavigationDirection direction, IInputElement? from, bool wrap)
    {
        var cells = GetLayoutChildren();
        var i = Array.IndexOf(cells, from as Control);
        var next = direction switch
        {
            NavigationDirection.First => 0,
            NavigationDirection.Last => cells.Length - 1,
            NavigationDirection.Up => i - Cols,
            NavigationDirection.Down => i + Cols,
            NavigationDirection.Left or NavigationDirection.Previous => i - 1,
            NavigationDirection.Right or NavigationDirection.Next => i + 1,
            _ => -1,
        };
        return next >= 0 && next < cells.Length ? cells[next] : null;
    }

    internal int InsertionSlot(Point point)
    {
        if (LayoutChildCount == 0) return 0;
        var rowPitch = ItemSize.Height + VerticalSpacing;
        if (Cols == 1)
            return Math.Clamp((int)Math.Floor((point.Y + rowPitch / 2) / rowPitch), 0, LayoutChildCount);
        var row = Math.Max(0, (int)Math.Floor(point.Y / rowPitch));
        var colPitch = ItemSize.Width + HorizontalSpacing;
        var gap = Math.Clamp((int)Math.Floor((point.X + colPitch / 2) / colPitch), 0, Cols);
        return Math.Min(row * Cols + gap, LayoutChildCount);
    }

    protected Rect ItemRect(int index) => new(
        (index % Cols) * (ItemSize.Width + HorizontalSpacing),
        (index / Cols) * (ItemSize.Height + VerticalSpacing), ItemSize.Width, ItemSize.Height);
}
