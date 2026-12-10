using System.Runtime.Serialization;
using Frent;
using R3;

namespace Ciallo.Data;

[DataContract, ToSerialize]
public sealed partial class StrokeSetting
{
    [DataMember] public BindableReactiveProperty<Entity> Brush { get; } = new(Entity.Null);
}

