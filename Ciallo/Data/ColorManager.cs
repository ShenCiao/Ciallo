using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.Serialization;
using R3;

namespace Ciallo.Data;

[DataContract, ToSerialize]
public sealed partial class ColorManager
{
    [DataMember] public BindableReactiveProperty<Vector4> CurrentColor { get; } = new(new(0, 0, 0, 1));
    [DataMember] public BindableReactiveProperty<ImmutableArray<Vector4>> Swatches { get; } = new([]);
}

