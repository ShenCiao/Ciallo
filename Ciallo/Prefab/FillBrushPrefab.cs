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
    private static readonly PixelSize SampleFrame = new(2, 1);

    protected internal override void CreateRuntime(Entity target, Entity document)
    {
        var settings = target.Get<FillBrushSetting>();
        target.Add(new FillMaterial(settings) { Shared = new MaterialState(target.Get<CommonBrushSetting>()).AddTo(target) });

        // A swatch background has no contour. Polygon AA would fade its outermost texels.
        var halfSize = new Vector2(SampleFrame.Width, SampleFrame.Height) / 2;
        var fill = new ColorRectView { Min = -halfSize, Max = halfSize };
        settings.ObserveResolvedColor(document.Get<ColorManager>().CurrentColor)
            .Subscribe(color => fill.Color = color).AddTo(target);
        AttachSample(target, SampleFrame, fill);
    }

    private static readonly Lazy<ImageTexture> DefaultMarker = new(() =>
    {
        using var stream = typeof(FillBrushPrefab).Assembly.GetManifestResourceStream("Ciallo.Brushes.Bullseye0_0.png")!;
        return ImageTexture.Load(stream);
    });

    protected override void AddBrushSetting(Entity target, Entity copyEntity)
    {
        var brush = copyEntity.IsNull
            ? new FillBrushSetting { Name = { Value = name }, MarkerTexture = { Value = DefaultMarker.Value } }
            : copyEntity.Get<FillBrushSetting>().CopySettings();
        target.Add(brush);
    }

    protected override ObservableList<Entity> Brushes(BrushManager manager) => manager.FillBrushes;
}
