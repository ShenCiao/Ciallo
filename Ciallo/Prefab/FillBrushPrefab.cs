using R3;
using Ciallo.Rendering;
using Ciallo.Data;
using Frent;
using ObservableCollections;

namespace Ciallo.Prefab;

public sealed class FillBrushPrefab(string name = "") : BrushPrefab
{
    protected internal override void CreateRuntime(Entity target, Entity document)
    {
        var settings = target.Get<FillBrushSetting>();
        var material = new FillMaterial(settings);
        target.Add(material);
        var lifetime = new CompositeDisposable();
        var fill = new PolygonFillView(material);
        fill.SetTriangles([new(-128,-48), new(128,-48), new(128,48), new(-128,48)], [0,1,2,0,2,3]);
        document.Get<ColorManager>().CurrentColor.Subscribe(c => fill.ShapeColor = c).AddTo(lifetime);
        AttachSample(target, lifetime, fill, new MarkerSwatch(settings));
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
