using System.Runtime.Serialization;
using Frent;
using ObservableCollections;

namespace Ciallo.Data;

[DataContract, ToSerialize]
public sealed partial class VectorFillLayerSetting
{
    [DataMember] public readonly ObservableHashSet<Entity> ReferenceLayers = [];
}

