using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;

namespace Ciallo.Widget;

/// <summary>Fit as many equal columns as the row allows, then share the remaining width.
/// A partial row keeps its empty slots so adding a tile never resizes its neighbours.
/// Children own their aspect ratio and padding.</summary>
/// <remarks>In a ScrollViewer, reserve vertical scrollbar space with VerticalScrollBarVisibility=Visible
/// to prevent width/height oscillation at the overflow threshold.</remarks>
public class ScalingTileGrid : Panel, INavigableContainer
{
    // The host sets the density once; grids inside its item templates inherit it.
    public static readonly AttachedProperty<double> ColumnWidthAtWrapEmsProperty =
        AvaloniaProperty.RegisterAttached<ScalingTileGrid, Control, double>(nameof(ColumnWidthAtWrapEms), 12,
            inherits: true, validate: value => double.IsFinite(value) && value > 0);
    public static double GetColumnWidthAtWrapEms(Control control) => control.GetValue(ColumnWidthAtWrapEmsProperty);
    public static void SetColumnWidthAtWrapEms(Control control, double value) => control.SetValue(ColumnWidthAtWrapEmsProperty, value);

    public static readonly StyledProperty<double> HorizontalSpacingProperty =
        AvaloniaProperty.Register<ScalingTileGrid, double>(nameof(HorizontalSpacing),
            validate: value => double.IsFinite(value) && value >= 0);
    public static readonly StyledProperty<double> VerticalSpacingProperty =
        AvaloniaProperty.Register<ScalingTileGrid, double>(nameof(VerticalSpacing),
            validate: value => double.IsFinite(value) && value >= 0);

    static ScalingTileGrid() => AffectsMeasure<ScalingTileGrid>(ColumnWidthAtWrapEmsProperty,
        TextElement.FontSizeProperty, HorizontalSpacingProperty, VerticalSpacingProperty);

    /// <summary>Width needed per column in ems, including tile padding but excluding gaps.
    /// One column can shrink below this width to fit a narrow host.</summary>
    public double ColumnWidthAtWrapEms { get => GetValue(ColumnWidthAtWrapEmsProperty); set => SetValue(ColumnWidthAtWrapEmsProperty, value); }
    public double HorizontalSpacing { get => GetValue(HorizontalSpacingProperty); set => SetValue(HorizontalSpacingProperty, value); }
    public double VerticalSpacing { get => GetValue(VerticalSpacingProperty); set => SetValue(VerticalSpacingProperty, value); }

    private double ColumnWidthAtWrap => ColumnWidthAtWrapEms * TextElement.GetFontSize(this);

    // The widest slot occurs just before the first split. Later splits have narrower slots.
    internal double MaximumTileWidth => 2 * ColumnWidthAtWrap + HorizontalSpacing;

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
        var (columns, tileWidth) = FitColumns(width, ColumnWidthAtWrap, gap, children.Length);
        var constraint = new Size(tileWidth, double.PositiveInfinity);
        double height = 0;
        foreach (var child in children)
        {
            child.Measure(constraint);
            height = Math.Max(height, child.DesiredSize.Height);
        }
        return (columns, new Size(tileWidth, height));
    }

    private static (int Columns, double Width) FitColumns(double width, double minimum, double gap, int count)
    {
        // Without a wrapping constraint, report one natural row at the minimum width.
        if (double.IsPositiveInfinity(width)) return (count, minimum);
        var columns = Math.Max(1, (int)Math.Floor((width + gap) / (minimum + gap)));
        return (columns, (width - (columns - 1) * gap) / columns);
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
