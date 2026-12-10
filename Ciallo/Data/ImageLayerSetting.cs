using System.Numerics;
using System.Runtime.Serialization;
using R3;

namespace Ciallo.Data;

[DataContract, ToSerialize]
public sealed partial class ImageLayerSetting
{
    [DataMember] public BindableReactiveProperty<ImageTexture?> Texture { get; } = new();
    [DataMember] public BindableReactiveProperty<Matrix3x2> ImageTransform { get; } = new(Matrix3x2.Identity);
}

