using System.Numerics;
using System.Runtime.Serialization;
using R3;

namespace Ciallo.Data;

[DataContract, ToSerialize]
public sealed partial class ShapeSetting
{
    [DataMember] public BindableReactiveProperty<Vector4> Color { get; } = new(new(0, 0, 0, 1));
}

