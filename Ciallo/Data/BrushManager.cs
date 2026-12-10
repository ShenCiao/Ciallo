using System.Runtime.Serialization;
using Frent;
using ObservableCollections;
using R3;

namespace Ciallo.Data;

[DataContract, ToSerialize]
public sealed partial class BrushManager
{
    public const float DefaultStrokeRadius = 5.5f;
    [DataMember] public BindableReactiveProperty<float> CurrentStrokeRadius { get; } = new(DefaultStrokeRadius);
    [DataMember] public readonly ObservableList<Entity> StrokeBrushes = [];
    [DataMember(Name = "VectorFillBrushes")] public readonly ObservableList<Entity> FillBrushes = [];
}

