using System.Runtime.Serialization;
using Frent;
using R3;

namespace Ciallo.Data;

[DataContract, ToSerialize]
public sealed partial class VectorFillMarkerSetting
{
    [DataMember] public BindableReactiveProperty<Entity> BrushE { get; } = new(Entity.Null);
}

