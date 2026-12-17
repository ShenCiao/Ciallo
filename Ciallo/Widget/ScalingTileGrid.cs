using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;

namespace Ciallo.Widget;

/// <summary>Fit as many equal columns as the row allows, then share the remaining width.
/// A partial row keeps its empty slots so adding a tile never resizes its neighbours.
/// Children own their aspect ratio and padding.</summary>
/// <remarks>Measure owns wrapping and row height. Arrange only distributes the final width:
/// a scroll presenter can give the two passes slightly different widths at fractional DPI,
/// and measuring again during arrangement can restart layout indefinitely.
/// In a ScrollViewer, reserve vertical scrollbar space with VerticalScrollBarVisibility=Visible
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

    private readonly record struct Measurement(int Columns, double RowHeight, int Count);
    private Measurement _measurement;

    protected readonly record struct TileLayout(int Columns, int Count, Size ItemSize, double HorizontalSpacing, double VerticalSpacing)
    {
        private double ColumnPitch => ItemSize.Width + HorizontalSpacing;
        private double RowPitch => ItemSize.Height + VerticalSpacing;

        public Rect ItemRect(int index) => new(
            (index % Columns) * ColumnPitch, (index / Columns) * RowPitch, ItemSize.Width, ItemSize.Height);

        public int InsertionSlot(Point point)
        {
            if (Count == 0) return 0;
            if (Columns == 1)
                return Math.Clamp((int)Math.Floor((point.Y + RowPitch / 2) / RowPitch), 0, Count);
            var row = Math.Max(0, (int)Math.Floor(point.Y / RowPitch));
            var gap = Math.Clamp((int)Math.Floor((point.X + ColumnPitch / 2) / ColumnPitch), 0, Columns);
            return Math.Min(row * Columns + gap, Count);
        }
    }

    protected TileLayout Layout { get; private set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        var gap = HorizontalSpacing;
        var minimum = ColumnWidthAtWrap;
        var width = availableSize.Width;
        var unbounded = double.IsPositiveInfinity(width);
        var columns = unbounded ? 0 : Math.Max(1, (int)Math.Floor((width + gap) / (minimum + gap)));
        var constraint = new Size(unbounded ? minimum : TileWidth(width, columns), double.PositiveInfinity);
        var count = 0;
        var rowHeight = 0d;
        foreach (var child in Children)
        {
            if (!child.IsVisible) continue;
            child.Measure(constraint);
            rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);
            count++;
        }

        // Without a wrapping constraint, report one natural row at the minimum width.
        if (unbounded)
        {
            columns = count;
            width = count * minimum + (count - 1) * gap;
        }
        _measurement = new(columns, rowHeight, count);
        if (count == 0) return default;
        var rows = (count + columns - 1) / columns;
        return new Size(width, rows * rowHeight + (rows - 1) * VerticalSpacing);
    }

    private double TileWidth(double width, int columns) => (width - (columns - 1) * HorizontalSpacing) / columns;

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (columns, rowHeight, count) = _measurement;
        if (count == 0)
        {
            Layout = default;
            return finalSize;
        }

        var itemSize = new Size(TileWidth(finalSize.Width, columns), rowHeight);
        Layout = new(columns, count, itemSize, HorizontalSpacing, VerticalSpacing);
        var index = 0;
        foreach (var child in Children)
        {
            if (child.IsVisible) child.Arrange(Layout.ItemRect(index++));
        }
        return finalSize;
    }

    IInputElement? INavigableContainer.GetControl(NavigationDirection direction, IInputElement? from, bool wrap)
    {
        var cells = Children.Where(child => child.IsVisible).ToArray();
        var i = Array.IndexOf(cells, from as Control);
        var next = direction switch
        {
            NavigationDirection.First => 0,
            NavigationDirection.Last => cells.Length - 1,
            NavigationDirection.Up => i - Layout.Columns,
            NavigationDirection.Down => i + Layout.Columns,
            NavigationDirection.Left or NavigationDirection.Previous => i - 1,
            NavigationDirection.Right or NavigationDirection.Next => i + 1,
            _ => -1,
        };
        return next >= 0 && next < cells.Length ? cells[next] : null;
    }
}
