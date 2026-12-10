using System.Runtime.Serialization;
using Frent;
using R3;

namespace Ciallo.Data;

[DataContract, ToSerialize]
public sealed partial class FilledPolygonSetting
{
    // Inner contours remain connected into the sampled outer ring by bridge edges.
    [DataMember] public BindableReactiveProperty<Entity> BrushE { get; } = new(Entity.Null);
}

