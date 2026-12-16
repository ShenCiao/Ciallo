using System.Numerics;
using Avalonia;
using R3;
using Ciallo.Rendering;
using Ciallo.Data;
using Frent;
using ObservableCollections;

namespace Ciallo.Prefab;

public sealed class FillBrushPrefab(string name = "") : BrushPrefab
{
    private static readonly PixelSize SampleSize = new(48, 24);

    protected internal override void CreateRuntime(Entity target, Entity document)
    {
        var settings = target.Get<FillBrushSetting>();
        target.Add(new FillMaterial(settings));

        // A swatch background has no contour. Polygon AA would fade its outermost texels.
        var halfSize = new Vector2(SampleSize.Width, SampleSize.Height) / 2;
        var fill = new ColorRectView { Min = -halfSize, Max = halfSize };
        settings.ObserveResolvedColor(document.Get<ColorManager>().CurrentColor)
            .Subscribe(color => fill.Color = color).AddTo(target);
        AttachSample(target, SampleSize, fill);
    }

    private static readonly Lazy<ImageTexture> DefaultMarker = new(() =>
    {
        using var stream = typeof(FillBrushPrefab).Assembly.GetManifestResourceStream("Ciallo.Brushes.Bullseye0_0.png")!;
        return ImageTexture.Load(stream);
    });

    public override void CreateData(Entity target, Entity copyEntity = default, Func<Entity, Entity>? remapReference = null)
    {
        var brush = copyEntity.IsNull
            ? new FillBrushSetting { Name = { Value = name }, MarkerTexture = { Value = DefaultMarker.Value } }
            : copyEntity.Get<FillBrushSetting>().CopySettings();
        target.Add(brush);
    }

    protected override ObservableList<Entity> Brushes(BrushManager manager) => manager.FillBrushes;
}
