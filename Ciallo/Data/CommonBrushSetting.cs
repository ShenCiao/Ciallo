using System.Runtime.Serialization;
using Frent;
using R3;

namespace Ciallo.Data;

// Document presentation belongs to the brush entity, not to a reusable library preset.
[DataContract, ToSerialize]
public sealed partial class CommonBrushSetting
{
    [DataMember] public BindableReactiveProperty<bool> IsVisible { get; } = new(true);
}

internal static class ShapeBrush
{
    internal static ReactiveProperty<Entity> BrushOf(this Entity shape) =>
        shape.Has<StrokeSetting>() ? shape.Get<StrokeSetting>().Brush
        : shape.Has<FilledPolygonSetting>() ? shape.Get<FilledPolygonSetting>().BrushE
        : shape.Get<VectorFillMarkerSetting>().BrushE;

    internal static bool HasVisibleBrush(this Entity shape)
    {
        var brush = shape.BrushOf().Value;
        return brush.IsNull || brush.Get<CommonBrushSetting>().IsVisible.Value;
    }
}
