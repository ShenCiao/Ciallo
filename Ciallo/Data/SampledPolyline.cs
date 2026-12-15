using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.Serialization;
using Ciallo.Geometry;
using R3;

namespace Ciallo.Data;

[DataContract, ToSerialize]
public sealed partial class SampledPolyline
{
    [DataMember(Order = 0)] public BindableReactiveProperty<ImmutableArray<Vector2>> Positions { get; } = new([]);
    [DataMember(Order = 1)] public BindableReactiveProperty<ImmutableArray<float>> Radii { get; } = new([]);
    [DataMember(Order = 2)] public BindableReactiveProperty<ImmutableArray<float>> Pressures { get; } = new([]);
    [DataMember(Order = 3)] public BindableReactiveProperty<ImmutableArray<Vector2>> Tilts { get; } = new([]);
    public int Count => Positions.Value.Length;

    internal PolylineSnapshot Snapshot() => new(Positions.Value, Radii.Value, Pressures.Value, Tilts.Value);

    public SampledPolyline CopySamples() => new()
    {
        Positions = { Value = Positions.Value },
        Radii = { Value = Radii.Value },
        Pressures = { Value = Pressures.Value },
        Tilts = { Value = Tilts.Value },
    };
}

