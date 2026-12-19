using System.Collections.Immutable;
using System.Runtime.Serialization;
using Ciallo.Data;
using Frent;
using R3;

namespace Ciallo.Tool;

public enum CreationStrategy { WithinCurrentCel, WithinAllCels, NewCelFolder }

[DataContract, RegisterState]
internal sealed partial class VectorFillLayerCreationTool : InteractionScope, ILayerDependent
{
    [DataMember] public BindableReactiveProperty<CreationStrategy> Strategy { get; } = new(CreationStrategy.WithinAllCels);

    internal override bool IsValid => Enum.IsDefined(Strategy.Value);

    public static bool CanHandleLayers(ImmutableArray<Entity> layers) =>
        layers[0].Has<ShapeLayerSetting>() && !layers[0].IsMask();
}
