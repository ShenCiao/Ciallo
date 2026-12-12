using R3;

namespace Ciallo.Data;

internal enum ChannelMode { RGB, HSV, Linear, OKHSL }

internal enum PickerShape
{
    Rectangle,
    Wheel,
    VhsCircle,
    OkhslCircle,
    OkHsRectangle,
    OkHlRectangle,
}

internal sealed class ColorPickerPreferences : IDisposable
{
    public BindableReactiveProperty<PickerShape> Shape { get; } = new(PickerShape.Rectangle);
    public BindableReactiveProperty<ChannelMode> Mode { get; } = new(ChannelMode.RGB);
    public BindableReactiveProperty<bool> ShowPickerArea { get; } = new(true);
    public BindableReactiveProperty<bool> ShowChannels { get; } = new(true);
    public BindableReactiveProperty<bool> ShowSwatchesAndRecents { get; } = new(true);
    public BindableReactiveProperty<bool> ColorizedSliders { get; } = new(true);
    public BindableReactiveProperty<bool> SwatchesExpanded { get; } = new(false);
    public BindableReactiveProperty<bool> RecentsExpanded { get; } = new(false);

    internal bool IsValid => Enum.IsDefined(Shape.Value) && Enum.IsDefined(Mode.Value);
    public void Dispose() => Disposable.Dispose(Shape, Mode, ShowPickerArea, ShowChannels, ShowSwatchesAndRecents, ColorizedSliders, SwatchesExpanded, RecentsExpanded);
}
