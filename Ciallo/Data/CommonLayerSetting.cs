using System.Numerics;
using System.Runtime.Serialization;
using R3;

namespace Ciallo.Data;

[DataContract, ToSerialize, GenerateSettings(CopyOnly = true)]
public sealed partial class CommonLayerSetting
{
    [DataMember] public BindableReactiveProperty<string> Name { get; } = new("");
    [DataMember] public BindableReactiveProperty<bool> IsVisible { get; } = new(true);
    [DataMember] public BindableReactiveProperty<float> Opacity { get; } = new(1);
    [DataMember] public BindableReactiveProperty<Vector4?> MarkColor { get; } = new();
    [DataMember] public BindableReactiveProperty<bool> IsLocked { get; } = new(false);
    [DataMember] public BindableReactiveProperty<LayerBlendMode> BlendMode { get; } = new();
    [DataMember] public BindableReactiveProperty<bool> ClippingMask { get; } = new(false);

    public CommonLayerSetting CopySettings() => CopySettingsTo(new());
}

public enum LayerBlendMode { Normal, Add, Multiply }

