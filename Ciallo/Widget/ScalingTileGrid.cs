using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;

namespace Ciallo.Widget;

/// <summary>Tiles grow and shrink to share the row between column changes. The preferred
/// width sets the wrap point, not the tile size. Children own their aspect ratio and padding.</summary>
/// <remarks>In a ScrollViewer, reserve vertical scrollbar space with VerticalScrollBarVisibility=Visible
/// to prevent width/height oscillation at the overflow threshold.</remarks>
public class ScalingTileGrid : Panel, INavigableContainer
{
    public static readonly StyledProperty<double> PreferredColumnEmsProperty =
        AvaloniaProperty.Register<ScalingTileGrid, double>(nameof(PreferredColumnEms), 14,
            validate: value => double.IsFinite(value) && value > 0);
    public static readonly StyledProperty<double> MaxColumnEmsProperty =
        AvaloniaProperty.Register<ScalingTileGrid, double>(nameof(MaxColumnEms), 22.5,
            validate: value => double.IsFinite(value) && value > 0);
    public static readonly StyledProperty<double> HorizontalSpacingProperty =
        AvaloniaProperty.Register<ScalingTileGrid, double>(nameof(HorizontalSpacing),
            validate: value => double.IsFinite(value) && value >= 0);
    public static readonly StyledProperty<double> VerticalSpacingProperty =
        AvaloniaProperty.Register<ScalingTileGrid, double>(nameof(VerticalSpacing),
            validate: value => double.IsFinite(value) && value >= 0);

    static ScalingTileGrid() => AffectsMeasure<ScalingTileGrid>(PreferredColumnEmsProperty, MaxColumnEmsProperty,
        TextElement.FontSizeProperty, HorizontalSpacingProperty, VerticalSpacingProperty);

    public double PreferredColumnEms { get => GetValue(PreferredColumnEmsProperty); set => SetValue(PreferredColumnEmsProperty, value); }
    public double MaxColumnEms { get => GetValue(MaxColumnEmsProperty); set => SetValue(MaxColumnEmsProperty, value); }
    public double HorizontalSpacing { get => GetValue(HorizontalSpacingProperty); set => SetValue(HorizontalSpacingProperty, value); }
    public double VerticalSpacing { get => GetValue(VerticalSpacingProperty); set => SetValue(VerticalSpacingProperty, value); }

    protected int ColumnCount { get; private set; }
    private Size ItemSize { get; set; }
    protected int LayoutChildCount { get; private set; }

    private Control[] GetLayoutChildren() => Children.Where(child => child.IsVisible).ToArray();

    protected override Size MeasureOverride(Size availableSize)
    {
        var children = GetLayoutChildren();
        if (children.Length == 0) return default;

        var (columns, tile) = MeasureTiles(children, availableSize.Width);
        var rows = (children.Length + columns - 1) / columns;
        return new Size(columns * tile.Width + (columns - 1) * HorizontalSpacing,
            rows * tile.Height + (rows - 1) * VerticalSpacing);
    }

    private (int Columns, Size Tile) MeasureTiles(Control[] children, double width)
    {
        var gap = HorizontalSpacing;
        var em = TextElement.GetFontSize(this);
        var preferred = PreferredColumnEms * em;
        var maximum = MaxColumnEms * em;
        var preferredColumns = Math.Floor((width + gap) / (preferred + gap));
        // Open another column early rather than leave a strip beside full-size tiles.
        var columnsToFill = Math.Ceiling((width + gap) / (maximum + gap));
        var columns = (int)Math.Clamp(Math.Max(preferredColumns, columnsToFill), 1, children.Length);
        var tileWidth = Math.Min(maximum, (width - (columns - 1) * gap) / columns);
        var constraint = new Size(tileWidth, double.PositiveInfinity);
        double height = 0;
        foreach (var child in children)
        {
            child.Measure(constraint);
            height = Math.Max(height, child.DesiredSize.Height);
        }
        return (columns, new Size(tileWidth, height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var children = GetLayoutChildren();
        LayoutChildCount = children.Length;
        if (children.Length == 0) return finalSize;
        (ColumnCount, ItemSize) = MeasureTiles(children, finalSize.Width);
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
            NavigationDirection.Up => i - ColumnCount,
            NavigationDirection.Down => i + ColumnCount,
            NavigationDirection.Left or NavigationDirection.Previous => i - 1,
            NavigationDirection.Right or NavigationDirection.Next => i + 1,
            _ => -1,
        };
        return next >= 0 && next < cells.Length ? cells[next] : null;
    }

    protected int InsertionSlot(Point point)
    {
        if (LayoutChildCount == 0) return 0;
        var rowPitch = ItemSize.Height + VerticalSpacing;
        if (ColumnCount == 1)
            return Math.Clamp((int)Math.Floor((point.Y + rowPitch / 2) / rowPitch), 0, LayoutChildCount);
        var row = Math.Max(0, (int)Math.Floor(point.Y / rowPitch));
        var colPitch = ItemSize.Width + HorizontalSpacing;
        var gap = Math.Clamp((int)Math.Floor((point.X + colPitch / 2) / colPitch), 0, ColumnCount);
        return Math.Min(row * ColumnCount + gap, LayoutChildCount);
    }

    protected Rect ItemRect(int index) => new(
        (index % ColumnCount) * (ItemSize.Width + HorizontalSpacing),
        (index / ColumnCount) * (ItemSize.Height + VerticalSpacing), ItemSize.Width, ItemSize.Height);
}
