using System.Numerics;
using System.Runtime.Serialization;
using Frent;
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

    [DataMember, IgnoreSettingsCopy] public BindableReactiveProperty<Entity> Mask { get; } = new(Entity.Null);

    internal void BindMask(Entity owner, DocumentSetting document)
    {
        Entity previous = Entity.Null;
        // The property owns this subscription and is disposed with the layer.
        Mask.Subscribe(next =>
        {
            if (!previous.IsNull) previous.Get<LayerMaskSetting>().Owner = Entity.Null;
            if (!next.IsNull) next.Get<LayerMaskSetting>().Owner = owner;
            var old = previous;
            previous = next;
            if (old != next) document.MaskChanges.OnNext((old, next));
        });
    }

    public CommonLayerSetting CopySettings() => CopySettingsTo(new());
}

public enum LayerBlendMode { Normal, Add, Multiply }

