using System.Numerics;
using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.Diagnostics;
using Serilog;
using Ciallo.Imaging;
using Ciallo.Localization;
using Ciallo.Prefab;
using Frent;
using R3;

namespace Ciallo.Editor;

/// <summary>Owns the one working document. Call from the editor thread.</summary>
public static partial class AppDocumentManager
{
    private static DataWorld? _workingWorld;
    private static readonly ReactiveProperty<Entity> Current = new(Entity.Null);
    public static ReadOnlyReactiveProperty<Entity> WorkingDocument => Current;
    internal static CommandManager WorkingHistory => RequireWorkingWorld().Document.Get<CommandManager>();

    public static Entity Create(string name, Vector2? referenceSize = null, Vector4? backgroundColor = null)
        => AppLog.Operation("Document.New", () => Create(name, referenceSize, backgroundColor, null));

    internal static Entity CreateFromImage(ImportedImage image) =>
        AppLog.Operation("Document.FromImage", () => Create(image.Name, new(image.Texture.Width, image.Texture.Height), Vector4.Zero, image));

    private static Entity Create(string name, Vector2? referenceSize, Vector4? backgroundColor, ImportedImage? initialImage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (referenceSize is { } s && (s.X is not (> 0 and <= DocumentSetting.MaxReferenceDimension) ||
                                       s.Y is not (> 0 and <= DocumentSetting.MaxReferenceDimension)))
            throw new ArgumentOutOfRangeException(nameof(referenceSize), $"Each canvas dimension must be positive and at most {DocumentSetting.MaxReferenceDimension}.");

        return BuildWorkingDocument(document =>
        {
            var settings = document.Get<DocumentSetting>();
            settings.Name.Value = name;
            if (referenceSize is { } size) settings.ArtboardBounds.Value = Bounds2D.Centered(size);
            if (backgroundColor is { } color) settings.BackgroundColor.Value = color;

            Entity layer;
            if (initialImage != null)
            {
                layer = AddObject(document, new ImageLayerPrefab(initialImage.Texture), document);
                layer.Get<CommonLayerSetting>().Name.Value = initialImage.Name;
            }
            else
            {
                var folder = AddObject(document, new FolderLayerPrefab(isCelFolder: true), document);
                var cel = AddObject(document, new FolderLayerPrefab(), folder);
                cel.Get<CommonLayerSetting>().Name.Value = "1";
                layer = AddObject(document, new ShapeLayerPrefab(), cel);
                var track = folder.Get<FolderLayerSetting>();
                track.Exposures!.Add(0, cel);
                track.PreferredNamesForCelSelection.Value = [layer.Get<CommonLayerSetting>().Name.Value];
            }
            var fill = AddObject(document, new FillBrushPrefab(Localizer.Current["DefaultBrush"]));
            fill.Get<FillBrushSetting>().MarkerColor.Value = Vector4.One;
            var selection = document.Get<SelectionManager>();
            selection.SelectedLayers.Value = [layer];
            selection.WorkingFillBrush.Value = fill;
            if (AppStrokeBrushLibrary.Brushes.FirstOrDefault() is {} initial)
                selection.WorkingStrokeBrush.Value = AddObject(document, new StrokeBrushPrefab(source: initial));
        });
    }

    public static Entity Open(string filePath) => AppLog.Operation("Document.Open", () => OpenCore(filePath));
    public static Entity Reload() => AppLog.Operation("Document.Reload", () => OpenCore(WorkingFilePath()));

    private static Entity OpenCore(string filePath)
    {
        using var source = DuckDbProjectSerializer.Load(filePath);
        return CopyDataWorld(source);
    }

    public static void Save() => SaveDocument(null);
    public static void SaveAs(string filePath) => SaveDocument(filePath);

    private static void SaveDocument(string? filePath)
    {
        var world = RequireWorkingWorld();
        var history = world.Document.Get<CommandManager>();
        history.EnsureIdle();
        AppLog.Operation(filePath == null ? "Document.Save" : "Document.SaveAs", () =>
        {
            if (filePath == null) DuckDbProjectSerializer.Save(world, WorkingFilePath());
            else SaveAsCore(world, filePath);
            history.OnSave();
        }, Log.ForContext("HistoryId", history.HistoryId).ForContext("Version", history.Version)
            .ForContext("FormatVersion", DuckDbProjectSerializer.FormatVersion));
    }

    private static void SaveAsCore(DataWorld world, string filePath)
    {
        var settings = world.Document.Get<DocumentSetting>();
        var path = Path.GetFullPath(filePath);
        using var saved = new DocumentSetting
        {
            Name = { Value = Path.GetFileNameWithoutExtension(path) },
            ArtboardBounds = { Value = settings.ArtboardBounds.Value },
            BackgroundColor = { Value = settings.BackgroundColor.Value },
            FilePath = path,
        };
        DuckDbProjectSerializer.Save(world, path, saved);
        settings.CopyFrom(saved);
    }

    public static void Close() => SetWorkingWorld(null);

    private static DataWorld RequireWorkingWorld() => _workingWorld ?? throw new InvalidOperationException("No working document.");

    private static string WorkingFilePath()
    {
        var path = RequireWorkingWorld().Document.Get<DocumentSetting>().FilePath;
        return path.Length != 0 ? path : throw new InvalidOperationException("The document has no file path. Use SaveAs first.");
    }

    private static Entity BuildWorkingDocument(Action<Entity> build)
    {
        var next = DataWorld.CreateEmpty();
        try { build(next.Document); }
        catch { next.Dispose(); throw; }
        var history = new CommandManager(next.Document);
        if (next.Document.Get<DocumentSetting>().FilePath.Length == 0) history.MarkUnsaved();
        next.Document.Add(history);
        next.Document.Add(new Rendering.DocumentView(next.Document));
        SetWorkingWorld(next);
        return next.Document;
    }

    private static void SetWorkingWorld(DataWorld? next)
    {
        var previous = _workingWorld;
        _workingWorld = next;
        if (previous != null)
        {
            AppLog.FlushHistory();
            var history = previous.Document.Get<CommandManager>();
            Log.Information("DocumentClosed {HistoryId} {Version} {Modified}", history.HistoryId, history.Version, history.DocumentModified.CurrentValue);
            AppLog.Remember($"Document closed (history {history.HistoryId}, modified {history.DocumentModified.CurrentValue})");
        }
        if (next != null)
        {
            var size = next.Document.Get<DocumentSetting>().ArtboardBounds.Value.Size;
            Log.Information("DocumentActivated {HistoryId} {Width} {Height} {Frame}", next.Document.Get<CommandManager>().HistoryId,
                size.X, size.Y, next.Document.Get<SelectionManager>().CurrentFrame.Value);
        }
        try { Current.Value = next?.Document ?? Entity.Null; }
        finally
        {
            if (previous is not null)
            {
                // Discard detached entities before Frent tears down the rest of the World.
                try { previous.Document.Get<CommandManager>().Dispose(); }
                finally { previous.Dispose(); }
            }
        }
    }

    private static Entity AddObject(Entity document, EntityPrefab prefab, Entity parent = default,
        Entity copyEntity = default, Func<Entity, Entity>? remapReference = null)
    {
        var target = document.World.Create();
        prefab.Instantiate(target, document, copyEntity, remapReference);
        prefab.EnterDocument(target, document);
        if (!parent.IsNull) parent.Get<LayerTreeNode>().AddChild(target);
        return target;
    }
}
