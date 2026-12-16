using Avalonia;
using Ciallo.Rendering;
using Ciallo.Geometry;
using Ciallo.Data;
using Frent;
using R3;
using System.Numerics;
using ObservableCollections;

namespace Ciallo.Prefab;

public sealed class StrokeBrushPrefab(string name = "", StrokeBrushSetting? source = null) : BrushPrefab
{
    internal static readonly PixelSize SampleFrame = new(256, 96);

    protected internal override void CreateRuntime(Entity target, Entity document)
    {
        var settings = target.Get<StrokeBrushSetting>();
        target.Add(new StrokeMaterial(settings) { Shared = new MaterialState(target.Get<CommonBrushSetting>()).AddTo(target) });
        AttachSample(target, settings, document.Get<ColorManager>().CurrentColor, document.Get<BrushManager>().CurrentStrokeRadius);
    }

    internal static void AttachSample(Entity target, StrokeBrushSetting settings, Observable<Vector4> color, Observable<float> radius)
    {
        var material = new StrokeMaterial(settings).AddTo(target);
        var x = SampleFrame.Width / 2f;
        var y = SampleFrame.Height / 2f;
        const int sampleCount = 128;
        var radiusSource = radius;
        var stroke = new StrokeView(material);
        color.Subscribe(c => stroke.ShapeColor = c).AddTo(target);
        var pressures = new float[sampleCount]; var points = new Vector2[sampleCount]; var radii = new float[sampleCount];
        for(int i=0; i<sampleCount; i++) pressures[i] = MathF.Max(0,MathF.Sin(MathF.PI*i/(sampleCount-1)));
        settings.IndependentRadius.CombineLatest(radiusSource, (own,global) => own ?? global)
            .CombineLatest(settings.Pressure2RadiusCurve,settings.ActiveBrushFlags.Select(f => f.HasFlag(BrushFlags.Pressure2Radius)).DistinctUntilChanged(),
                (radius,curve,pressure) => (radius,curve,pressure)).Subscribe(v =>
            {
                float ratio = v.radius/BrushManager.DefaultStrokeRadius;
                float sampleRadius = 1 + 35*ratio*ratio/(ratio*ratio+23f/12);
                var curve = v.pressure ? new NaturalCubicSpline(v.curve) : null;
                for (int i=0; i<sampleCount; i++) radii[i] = sampleRadius*(curve?.Sample(pressures[i]) ?? 1);
                float margin = radii.Max() + 2;
                float halfWidth = x - MathF.Max(16, margin);
                float amplitude = MathF.Min(y / 2, y - margin);
                for (int i=0; i<sampleCount; i++) { float t=2f*i/(sampleCount-1)-1; points[i]=new(t*halfWidth,amplitude*MathF.Sin(t*MathF.PI)); }
                stroke.SetGeometry((IReadOnlyList<Vector2>)points,radii,pressures);
            }).AddTo(target);
        BrushPrefab.AttachSample(target, SampleFrame,
            new ColorRectView { Min = new(-x, -y), Max = new(0, y), Color = Vector4.One },
            new ColorRectView { Min = new(0, -y), Max = new(x, y), Color = new(.5f,.5f,.5f,1) }, stroke);
    }

    protected override void AddBrushSetting(Entity target, Entity copyEntity)
    {
        var brush = copyEntity.IsNull
            ? source?.CopySettings() ?? new StrokeBrushSetting { Name = { Value = name } }
            : copyEntity.Get<StrokeBrushSetting>().CopySettings();
        target.Add(brush);
    }

    protected override ObservableList<Entity> Brushes(BrushManager manager) => manager.StrokeBrushes;
}
