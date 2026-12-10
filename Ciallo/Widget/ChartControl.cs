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
using PixelRect = ScottPlot.PixelRect;

namespace Ciallo.Widget;

/// <summary>ScottPlot host with Avalonia properties and fixed, non-navigable axes.</summary>
public abstract class ChartControl : AvaPlot
{
    public static readonly StyledProperty<ThemeColor> FigureColorProperty = AvaloniaProperty.Register<ChartControl, ThemeColor>(nameof(FigureColor));
    public ThemeColor FigureColor { get => GetValue(FigureColorProperty); set => SetValue(FigureColorProperty, value); }
    public static readonly StyledProperty<ThemeColor> PlotAreaColorProperty = AvaloniaProperty.Register<ChartControl, ThemeColor>(nameof(PlotAreaColor));
    public ThemeColor PlotAreaColor { get => GetValue(PlotAreaColorProperty); set => SetValue(PlotAreaColorProperty, value); }
    public static readonly StyledProperty<ThemeColor> AxisColorProperty = AvaloniaProperty.Register<ChartControl, ThemeColor>(nameof(AxisColor));
    public ThemeColor AxisColor { get => GetValue(AxisColorProperty); set => SetValue(AxisColorProperty, value); }
    public static readonly StyledProperty<ThemeColor> GridLineColorProperty = AvaloniaProperty.Register<ChartControl, ThemeColor>(nameof(GridLineColor));
    public ThemeColor GridLineColor { get => GetValue(GridLineColorProperty); set => SetValue(GridLineColorProperty, value); }

    public static readonly StyledProperty<double> AxisTitleSizeProperty =
        AvaloniaProperty.Register<ChartControl, double>(nameof(AxisTitleSize), 13);
    public double AxisTitleSize { get => GetValue(AxisTitleSizeProperty); set => SetValue(AxisTitleSizeProperty, value); }

    private bool _plotDirty = true;
    public static readonly StyledProperty<string> XLabelProperty =
        AvaloniaProperty.Register<ChartControl, string>(nameof(XLabel), "");
    public static readonly StyledProperty<string> YLabelProperty =
        AvaloniaProperty.Register<ChartControl, string>(nameof(YLabel), "");
    public static readonly StyledProperty<double> PlotAspectRatioProperty =
        AvaloniaProperty.Register<ChartControl, double>(nameof(PlotAspectRatio), 0,
            validate: value => double.IsFinite(value) && value >= 0);

    public string XLabel { get => GetValue(XLabelProperty); set => SetValue(XLabelProperty, value); }
    public string YLabel { get => GetValue(YLabelProperty); set => SetValue(YLabelProperty, value); }
    /// <summary>Width / height of the data rectangle. Zero fills available space without changing axis limits.</summary>
    public double PlotAspectRatio { get => GetValue(PlotAspectRatioProperty); set => SetValue(PlotAspectRatioProperty, value); }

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

    private void ApplyFont()
    {
        var family = TextElement.GetFontFamily(this);
        var name = family.Key?.Source.AbsoluteUri ?? family.Name;
        lock (Plot.Sync)
        {
            foreach (var axis in Plot.Axes.GetAxes())
                axis.Label.FontName = axis.TickLabelStyle.FontName = name;
            Plot.Legend.FontName = name;
        }
        InvalidateVisual();
    }

    protected ChartControl()
    {
        UserInputProcessor.Disable();
        Menu = null;
        HandleMouseWheelEvent = false;
        foreach (var axis in Plot.Axes.GetAxes())
            axis.TickGenerator = new CachedTicks();
        PropertyChanged += (_, change) => { if (change.Property == TextElement.FontFamilyProperty) ApplyFont(); };
        ApplyFont();
        PropertyChanged += (_, change) =>
        {
            if (change.Property == FigureColorProperty || change.Property == PlotAreaColorProperty ||
                change.Property == AxisColorProperty || change.Property == GridLineColorProperty) ApplyTheme();
        };
        ApplyTheme();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == XLabelProperty || change.Property == YLabelProperty ||
            change.Property == PlotAspectRatioProperty || change.Property == AxisTitleSizeProperty)
        {
            lock (Plot.Sync)
            {
                Plot.XLabel(XLabel, (float)AxisTitleSize);
                Plot.YLabel(YLabel, (float)AxisTitleSize);
                Plot.Layout.LayoutEngine = PlotAspectRatio > 0
                    ? new AspectRatioLayout((float)PlotAspectRatio)
                    : new ScottPlot.LayoutEngines.Automatic();
            }
            InvalidateVisual();
        }
    }

    private void ApplyTheme()
    {
        static Color ToPlot(ThemeColor c) => new(c.R, c.G, c.B, c.A);
        lock (Plot.Sync)
        {
            Plot.FigureBackground.Color = ToPlot(FigureColor);
            Plot.DataBackground.Color = ToPlot(PlotAreaColor);
            Plot.Axes.Color(ToPlot(AxisColor));
            Plot.Grid.MajorLineColor = ToPlot(GridLineColor);
            Plot.Legend.BackgroundColor = Plot.DataBackground.Color;
            Plot.Legend.FontColor = ToPlot(AxisColor);
        }
        InvalidateVisual();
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
            UpdatePlot();
        }
        base.Render(context);
    }

    // NumericAutomatic measures candidate labels on every regeneration (twice per render).
    // These charts have stable axes while editing; resizing, range or font changes invalidate this cache.
    private sealed class CachedTicks : ITickGenerator
    {
        private readonly ScottPlot.TickGenerators.NumericAutomatic _inner = new();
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

    private sealed class AspectRatioLayout(float ratio) : ILayoutEngine
    {
        private readonly ScottPlot.LayoutEngines.Automatic _automatic = new();

        public Layout GetLayout(PixelRect figureRect, Plot plot, Paint paint)
        {
            var layout = _automatic.GetLayout(figureRect, plot, paint);
            var available = layout.DataRect;
            float width = Math.Min(available.Width, available.Height * ratio);
            float height = width / ratio;
            float left = available.Left + (available.Width - width) / 2;
            float top = available.Top + (available.Height - height) / 2;
            return new(figureRect, new PixelRect(left, left + width, top + height, top),
                layout.PanelSizes, layout.PanelOffsets);
        }
    }
}
