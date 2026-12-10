using Avalonia;

namespace Ciallo.Widget;

/// <summary>A themed SVG from the application's Icon directory.</summary>
public sealed class AppIcon : Avalonia.Svg.Svg
{
    private static readonly Uri IconDirectory = new("avares://Ciallo/Icon/");

    public static readonly StyledProperty<string?> GlyphProperty =
        AvaloniaProperty.Register<AppIcon, string?>(nameof(Glyph));

    public AppIcon() : base(IconDirectory) { }

    public string? Glyph
    {
        get => GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    // The host reserves the space. The SVG viewport describes artwork, not a minimum layout size.
    protected override Size MeasureOverride(Size availableSize) => default;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == GlyphProperty)
            Path = Glyph is { } name ? $"{name}.svg" : null;
    }
}
