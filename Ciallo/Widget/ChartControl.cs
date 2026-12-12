using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Platform;
using Ciallo.Localization;
using ThemeColor = Avalonia.Media.Color;
using ScottPlot;
using ScottPlot.Avalonia;
using Avalonia.Media;
using SkiaSharp;
using Color = ScottPlot.Color;
using ScottPlot.TickGenerators;

namespace Ciallo.Widget;

/// <summary>ScottPlot host with Avalonia properties and fixed, non-navigable axes.</summary>
public abstract class ChartControl : AvaPlot
{
    public static readonly StyledProperty<ThemeColor> PlotAreaColorProperty = AvaloniaProperty.Register<ChartControl, ThemeColor>(nameof(PlotAreaColor));
    public ThemeColor PlotAreaColor { get => GetValue(PlotAreaColorProperty); set => SetValue(PlotAreaColorProperty, value); }
    public static readonly StyledProperty<ThemeColor> AxisColorProperty = AvaloniaProperty.Register<ChartControl, ThemeColor>(nameof(AxisColor));
    public ThemeColor AxisColor { get => GetValue(AxisColorProperty); set => SetValue(AxisColorProperty, value); }
    public static readonly StyledProperty<ThemeColor> GridLineColorProperty = AvaloniaProperty.Register<ChartControl, ThemeColor>(nameof(GridLineColor));
    public ThemeColor GridLineColor { get => GetValue(GridLineColorProperty); set => SetValue(GridLineColorProperty, value); }

    public static readonly StyledProperty<ThemeColor> CurveColorProperty = AvaloniaProperty.Register<ChartControl, ThemeColor>(nameof(CurveColor));
    public ThemeColor CurveColor { get => GetValue(CurveColorProperty); set => SetValue(CurveColorProperty, value); }
    public static readonly StyledProperty<double> CurveWidthProperty = AvaloniaProperty.Register<ChartControl, double>(nameof(CurveWidth));
    public double CurveWidth { get => GetValue(CurveWidthProperty); set => SetValue(CurveWidthProperty, value); }

    private bool _plotDirty = true;
    protected virtual bool ShowScale => true;
    protected virtual bool Square => false;
    protected abstract AxisLimits DataLimits { get; }

    // ScottPlot normally resolves family names against installed fonts, not Avalonia resources.
    private sealed class AssetFontResolver : IFontResolver
    {
        public SKTypeface? CreateTypeface(string name, ScottPlot.FontWeight weight, FontSlant slant, FontSpacing spacing)
        {
            if (!name.StartsWith(UIFonts.AssetRoot, StringComparison.Ordinal)) return null;
            var face = weight >= ScottPlot.FontWeight.Bold ? "Bold" : weight >= ScottPlot.FontWeight.SemiBold ? "SemiBold" : "Regular";
            return SKTypeface.FromStream(AssetLoader.Open(new Uri(name.Replace("*", face))));
        }

        public SKTypeface? CreateTypeface(string name, bool bold, bool italic) => CreateTypeface(name,
            bold ? ScottPlot.FontWeight.Bold : ScottPlot.FontWeight.Normal,
            italic ? FontSlant.Italic : FontSlant.Upright, FontSpacing.Normal);
    }

    static ChartControl() => Fonts.FontResolvers.Insert(0, new AssetFontResolver());

    protected ChartControl()
    {
        UserInputProcessor.Disable();
        Menu = null;
        HandleMouseWheelEvent = false;
        Plot.Axes.Frame(false);
        Plot.Grid.MinorLineWidth = 0;
        Plot.FigureBackground.Color = ScottPlot.Colors.Transparent;
        Plot.Axes.Left.TickGenerator = PercentTicks();
        Plot.Axes.Bottom.TickGenerator = new CachedTicks();
        foreach (var axis in Plot.Axes.GetAxes())
        {
            axis.MajorTickStyle.Length = axis.MinorTickStyle.Length = 0;
            axis.MajorTickStyle.Width = axis.MinorTickStyle.Width = 0;
        }
        ApplyFont();
    }

    protected static NumericManual PercentTicks() => new([0, .25, .5, .75, 1], ["0%", "25%", "50%", "75%", "100%"]);
    protected static Color ToPlot(ThemeColor c) => new(c.R, c.G, c.B, c.A);

    private void ApplyFont()
    {
        var family = TextElement.GetFontFamily(this);
        var name = family.Key?.Source.AbsoluteUri ?? family.Name;
        lock (Plot.Sync)
        {
            foreach (var axis in Plot.Axes.GetAxes())
            {
                axis.Label.FontName = axis.TickLabelStyle.FontName = name;
                axis.TickLabelStyle.FontSize = (float)TextElement.GetFontSize(this);
            }
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextElement.FontFamilyProperty || change.Property == TextElement.FontSizeProperty)
        {
            ApplyFont();
            InvalidateMeasure();
            InvalidatePlot();
        }
        if (change.Property == BoundsProperty || change.Property == PlotAreaColorProperty ||
            change.Property == AxisColorProperty || change.Property == GridLineColorProperty ||
            change.Property == CurveColorProperty || change.Property == CurveWidthProperty) InvalidatePlot();
    }

    // Only numeric ticks belong to ScottPlot. Localized captions are ordinary Avalonia text.
    private PixelPadding ScalePadding()
    {
        if (!ShowScale) return PixelPadding.Zero;
        var em = (float)TextElement.GetFontSize(this);
        return new PixelPadding(3.5f * em, em, 2 * em, 0);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (!Square || !double.IsFinite(availableSize.Width)) return base.MeasureOverride(availableSize);
        var padding = ScalePadding();
        return availableSize.WithHeight(Math.Max(0, availableSize.Width - padding.Horizontal + padding.Vertical));
    }

    private void UpdateViewport()
    {
        Plot.DataBackground.Color = ToPlot(PlotAreaColor);
        Plot.Axes.Color(ToPlot(AxisColor));
        Plot.Grid.MajorLineColor = ToPlot(GridLineColor);
        Plot.Axes.Left.TickLabelStyle.IsVisible = Plot.Axes.Bottom.TickLabelStyle.IsVisible = ShowScale;
        var padding = ScalePadding();
        float width = (float)Bounds.Width - padding.Horizontal, height = (float)Bounds.Height - padding.Vertical;
        if (Square)
        {
            var side = Math.Min(width, height);
            padding = new PixelPadding(padding.Left + (width - side) / 2, padding.Right + (width - side) / 2,
                padding.Bottom + (height - side) / 2, padding.Top + (height - side) / 2);
            width = height = side;
        }
        Plot.Layout.Fixed(padding);
        // Reserve a marker radius in screen space, not a percentage of a possibly very short chart.
        var limits = DataLimits;
        const double rim = 10;
        double x = limits.HorizontalSpan * rim / Math.Max(1, width - 2 * rim);
        double y = limits.VerticalSpan * rim / Math.Max(1, height - 2 * rim);
        Plot.Axes.SetLimits(limits.Left - x, limits.Right + x, limits.Bottom - y, limits.Top + y);
    }

    // Property changes can arrive faster than frames. Keep the newest state and prepare it once
    // when Avalonia records the next draw operation, without queueing a dispatcher job per input.
    protected void InvalidatePlot()
    {
        _plotDirty = true;
        InvalidateVisual();
    }

    protected abstract void UpdatePlot();

    public override void Render(DrawingContext context)
    {
        if (_plotDirty)
        {
            _plotDirty = false;
            lock (Plot.Sync)
            {
                UpdateViewport();
                UpdatePlot();
            }
        }
        base.Render(context);
    }

    // NumericAutomatic measures candidate labels on every regeneration (twice per render).
    // These charts have stable axes while editing; resizing, range or font changes invalidate this cache.
    private sealed class CachedTicks : ITickGenerator
    {
        private readonly NumericAutomatic _inner = new() { TickDensity = .55 };
        private readonly record struct Key(CoordinateRange Range, Edge Edge, float Size, string FontName,
            float FontSize, bool Bold, bool Italic, SKTypeface? Font, string Culture);
        private (Key Key, Tick[] Ticks)? _current, _previous;
        public Tick[] Ticks { get; private set; } = [];
        public int MaxTickCount
        {
            get => _inner.MaxTickCount;
            set { _inner.MaxTickCount = value; _current = _previous = null; }
        }

        public void Regenerate(CoordinateRange range, Edge edge, PixelLength size, Paint paint, LabelStyle labelStyle)
        {
            var key = new Key(range, edge, size.Length, labelStyle.FontName, labelStyle.FontSize,
                labelStyle.Bold, labelStyle.Italic, labelStyle.Font, System.Globalization.CultureInfo.CurrentCulture.Name);
            // Automatic layout first measures against the figure, then regenerates against the data area.
            if (_current is { } current && current.Key == key) { Ticks = current.Ticks; return; }
            if (_previous is { } previous && previous.Key == key) { Ticks = previous.Ticks; return; }
            _inner.Regenerate(range, edge, size, paint, labelStyle);
            Ticks = _inner.Ticks;
            _previous = _current;
            _current = (key, Ticks);
        }
    }

    // AvaPlot otherwise captures the pointer even when its input processor is disabled.
    protected override void OnPointerPressed(PointerPressedEventArgs e) { }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { }
    protected override void OnPointerMoved(PointerEventArgs e) { }
    protected override void OnKeyDown(KeyEventArgs e) { }
    protected override void OnKeyUp(KeyEventArgs e) { }
}
