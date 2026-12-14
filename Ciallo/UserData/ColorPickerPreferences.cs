using System.Runtime.Serialization;
using R3;

namespace Ciallo.UserData;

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

[GenerateSettings]
internal sealed partial class ColorPickerPreferences : IDisposable
{
    [DataMember] public BindableReactiveProperty<PickerShape> Shape { get; } = new(PickerShape.Rectangle);
    [DataMember] public BindableReactiveProperty<ChannelMode> Mode { get; } = new(ChannelMode.RGB);
    [DataMember] public BindableReactiveProperty<bool> ShowPickerArea { get; } = new(true);
    [DataMember] public BindableReactiveProperty<bool> ShowChannels { get; } = new(true);
    [DataMember] public BindableReactiveProperty<bool> ShowSwatchesAndRecents { get; } = new(true);
    [DataMember] public BindableReactiveProperty<bool> ColorizedSliders { get; } = new(true);
    [DataMember] public BindableReactiveProperty<bool> SwatchesExpanded { get; } = new(false);
    [DataMember] public BindableReactiveProperty<bool> RecentsExpanded { get; } = new(false);

    internal bool IsValid => Enum.IsDefined(Shape.Value) && Enum.IsDefined(Mode.Value);
    public void Dispose() => Disposable.Dispose(Shape, Mode, ShowPickerArea, ShowChannels, ShowSwatchesAndRecents, ColorizedSliders, SwatchesExpanded, RecentsExpanded);
}
