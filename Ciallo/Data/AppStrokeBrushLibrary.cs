using Ciallo.Localization;
using System.Numerics;
using System.Text;
using Ciallo.Geometry;
using Ciallo.Prefab;
using Frent;
using R3;
using Newtonsoft.Json;
using ObservableCollections;

namespace Ciallo.Data;

internal static class AppStrokeBrushLibrary
{
    private static ObservableList<StrokeBrushSetting>? _brushes;
    internal static ObservableList<StrokeBrushSetting> Brushes => _brushes ??= new(BuiltIns());
    private static Runtime? _runtime;
    internal static Entity EntityFor(StrokeBrushSetting settings) => (_runtime ??= new(Brushes)).For(settings);

    // Library entries have runtime entities but no document. History stores their editable settings.
    private sealed class Runtime : IDisposable
    {
        private readonly World _world = new();
        private readonly Dictionary<StrokeBrushSetting,Entity> _entities = [];
        private readonly IDisposable _removed;
        private readonly Observable<Vector4> _color = AppDocumentManager.WorkingDocument.Select(doc => doc.IsNull
            ? Observable.Return(new Vector4(0,0,0,1)) : doc.Get<ColorManager>().CurrentColor.AsObservable()).Switch();

        public Runtime(ObservableList<StrokeBrushSetting> brushes) => _removed = brushes.ObserveRemove().Subscribe(e =>
        {
            if (_entities.Remove(e.Value, out var entity)) entity.Delete();
        });

        public Entity For(StrokeBrushSetting settings)
        {
            if (_entities.TryGetValue(settings, out var entity)) return entity;
            // Only runtime components belong to this entity. Removing a library entry must
            // not dispose settings that a history entry can insert again on undo.
            entity = _world.Create();
            StrokeBrushPrefab.AttachRuntime(entity, settings, _color, Observable.Return(BrushManager.DefaultStrokeRadius));
            _entities.Add(settings, entity);
            return entity;
        }

        public void Dispose() { _removed.Dispose(); _world.Dispose(); }
    }

    internal static void Close() { _runtime?.Dispose(); _runtime = null; }
    private static string FilePath => Path.Combine(AppPaths.BrushDirectory, "library.json");
    private static readonly JsonSerializerSettings Format = new()
    {
        Converters = { ReactivePropertyConverter.Instance, new PngConverter() },
    };

    internal static void Load()
    {
        if (File.Exists(FilePath))
        {
            Close();
            _brushes = new(Decode(File.ReadAllText(FilePath)));
        }
    }

    internal static void Save()
    {
        if (_brushes != null)
            UserDataFiles.WriteAtomic(FilePath, Encoding.UTF8.GetBytes(Encode(_brushes)));
    }

    internal static string Encode(IEnumerable<StrokeBrushSetting> brushes) =>
        JsonConvert.SerializeObject(brushes, Format);

    internal static StrokeBrushSetting[] Decode(string json) =>
        JsonConvert.DeserializeObject<StrokeBrushSetting[]>(json, Format)
        ?? throw new InvalidDataException("Expected a brush list.");

    private sealed class PngConverter : JsonConverter<ImageTexture>
    {
        public override void WriteJson(
            JsonWriter writer,
            ImageTexture? value,
            JsonSerializer serializer
        ) => writer.WriteValue(value?.EncodePng());

        public override ImageTexture? ReadJson(
            JsonReader r,
            Type t,
            ImageTexture? existing,
            bool has,
            JsonSerializer serializer
        )
        {
            if (r.TokenType == JsonToken.Null)
                return null;
            using var stream = new MemoryStream(Convert.FromBase64String((string)r.Value!));
            return ImageTexture.Load(stream);
        }
    }

    internal static List<StrokeBrushSetting> BuiltIns()
    {
        static ImageTexture Texture(string name)
        {
            using var s = typeof(AppStrokeBrushLibrary).Assembly.GetManifestResourceStream(
                $"Ciallo.Brushes.{name}.png"
            )!;
            return ImageTexture.Load(s);
        }
        List<StrokeBrushSetting> result = [];
        StrokeBrushSetting Add(string name, BrushRenderingType type, BrushFlags flags)
        {
            var s = new StrokeBrushSetting
            {
                Name = { Value = Localizer.Current[name] },
                RenderingType = { Value = type },
                ActiveBrushFlags = { Value = flags | BrushFlags.UseShapeRgb },
                Labels = { BrushLabel.BuiltIn },
            };
            result.Add(s);
            return s;
        }
        const BrushFlags pressure = BrushFlags.Pressure2Radius;
        var basic = Add("Default brush", BrushRenderingType.Vanilla, pressure);
        basic.Pressure2RadiusCurve.Value = MappingCurveFactory.Linear();
        var pencil = Add("Pencil", BrushRenderingType.Stamp, pressure);
        pencil.StampTexture.Value = Texture("StampPencil");
        pencil.MaskTexture.Value = Texture("FBMNoise");
        pencil.StampInterval.Value = .25f;
        pencil.ActiveStampFlags.Value =
            StampFlags.StampTexture | StampFlags.MaskTexture | StampFlags.RotationNoise;
        pencil.RotationNoiseAmplitude.Value = 8 * MathF.PI;
        foreach (string name in new[] { "G-pen", "Mapping pen" })
        {
            var pen = Add(name, BrushRenderingType.Airbrush, pressure | BrushFlags.Pressure2Flow);
            pen.AlphaDensity.Value = 8;
            pen.FalloffCurve.Value = [new(0, 1), new(1, 1)];
            pen.Pressure2RadiusCurve.Value =
            [
                new(0f, 0.1f),
                new(0.07723f, 0.163223f),
                new(0.807292f, 0.949164f),
                new(1f, 1f),
            ];
            pen.Pressure2FlowCurve.Value =
                name == "G-pen"
                    ?
                    [
                        new(0f, 0.1f),
                        new(0.247253f, 0.265891f),
                        new(0.502747f, 0.834109f),
                        new(0.75f, 1f),
                    ]
                    :
                    [
                        new(0.4f, 0.1f),
                        new(0.681669f, 0.753986f),
                        new(0.709127f, 0.928869f),
                        new(0.75f, 1f),
                    ];
        }
        var rubber = Add("Eraser", BrushRenderingType.Vanilla, pressure);
        rubber.BlendMode.Value = BlendMode.Erase;
        rubber.IndependentRadius.Value = 12;
        rubber.Pressure2RadiusCurve.Value =
        [
            new(0f, 0.8f),
            new(0.146566f, 0.80889f),
            new(0.853434f, 0.991111f),
            new(1f, 1f),
        ];
        foreach (var name in new[] { "Soft eraser", "Soft airbrush", "Hard airbrush" })
        {
            var s = Add(name, BrushRenderingType.Airbrush, pressure | BrushFlags.Pressure2Flow);
            s.Color.Value = new(0, 0, 0, name == "Hard airbrush" ? .9f : .4f);
            s.Pressure2FlowCurve.Value =
            [
                new(0f, 0f),
                new(0.146566f, 0.044447f),
                new(0.853434f, 0.955553f),
                new(1f, 1f),
            ];
            s.FalloffCurve.Value =
                name == "Hard airbrush"
                    ?
                    [
                        new(0f, 1f),
                        new(0.882162f, 0.378728f),
                        new(0.947917f, 0.220753f),
                        new(1f, 0f),
                    ]
                    :
                    [
                        new(0f, 1f),
                        new(0.395833f, 0.786403f),
                        new(0.925944f, 0.039077f),
                        new(1f, 0f),
                    ];
            if (name == "Soft eraser")
            {
                s.IndependentRadius.Value = 12;
                s.BlendMode.Value = BlendMode.Erase;
            }
        }
        var splatter = Add("Splatter", BrushRenderingType.Stamp, pressure);
        splatter.ActiveStampFlags.Value = StampFlags.StampTexture | StampFlags.RotationNoise;
        splatter.StampTexture.Value = Texture("StampSplatter");
        splatter.RotationNoiseAmplitude.Value = MathF.PI;
        return result;
    }
}
