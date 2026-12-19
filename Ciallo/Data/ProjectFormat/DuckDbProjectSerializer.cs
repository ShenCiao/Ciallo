using System.Collections.Immutable;
using System.Numerics;
using Frent;

namespace Ciallo.Data;

public static class DuckDbProjectSerializer
{
    public const int FormatVersion = 5;
    private const string FormatName = "ciallo-project-duckdb";

    internal static ImmutableArray<Vector4> ReadSwatches(string filePath)
    {
        using var connection = ProjectDatabase.OpenRead(Path.GetFullPath(filePath));
        int version = ReadVersion(connection);
        var tables = CheckTables(connection, ProjectFormatRegistry.Components, version);
        if (!tables.ContainsKey("component_ColorManager")) return []; // Optional only in format 1.

        var context = new ProjectReadContext(version, ImmutableDictionary<int, Entity>.Empty);
        var codec = ProjectCodecs.ImmutableArray(ProjectCodecs.Color);
        ImmutableArray<Vector4> swatches = default;
        connection.Execute("SELECT Swatches FROM component_ColorManager WHERE entity_id = 0;", chunk =>
        {
            if (!swatches.IsDefault || chunk.Count != 1) throw new InvalidDataException("Duplicate document color manager.");
            swatches = codec.Bind(chunk[0], context)(0);
        });
        return swatches.IsDefault ? throw new InvalidDataException("Missing document swatches.") : swatches;
    }

    public static DataWorld Load(string filePath)
    {
        var path = Path.GetFullPath(filePath);
        using var connection = ProjectDatabase.OpenRead(path);
        int version = ReadVersion(connection);
        var descriptors = ProjectFormatRegistry.Components;
        var tables = CheckTables(connection, descriptors, version);
        var ids = ReadIds(connection);
        var data = new DataWorld();
        try
        {
            var entities = new Dictionary<int, Entity>(ids.Length) { [0] = data.Document };
            foreach (int id in ids.AsSpan(1))
            {
                var entity = data.World.Create();
                entity.Tag<ToSerializeTag>();
                entities.Add(id, entity);
            }
            var context = new ProjectReadContext(version, entities);
            bool hasOverrideColor = false;
            foreach (var component in descriptors)
                if (tables.ContainsKey(component.TableName))
                    hasOverrideColor |= ReadComponent(connection, component, context, tables);
            if (version == 1) CompleteVersionOneDocument(connection, context, tables, hasOverrideColor);
            if (version < 4 && !tables.ContainsKey("component_CommonBrushSetting"))
                foreach (var entity in entities.Values)
                    if (entity.Has<StrokeBrushSetting>() || entity.Has<FillBrushSetting>()) entity.Add(new CommonBrushSetting());
            var counts = DocumentDataValidation.Validate(data);
            Serilog.Log.Information("ProjectLoaded {FormatVersion} {Layers} {Strokes} {Fills} {Markers}",
                version, counts.Layers, counts.Strokes, counts.Fills, counts.Markers);
            data.Document.Get<DocumentSetting>().FilePath = path;
            return data;
        }
        catch
        {
            data.Dispose();
            throw;
        }
    }

    public static void Save(DataWorld data, string filePath) => Save(data, filePath, null);

    internal static void Save(DataWorld data, string filePath, DocumentSetting? saveAsSettings)
    {
        var path = Path.GetFullPath(filePath);
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var staging = Path.Combine(directory, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            WriteDatabase(data, staging, saveAsSettings);
            if (File.Exists(path)) File.Replace(staging, path, null);
            else File.Move(staging, path);
        }
        finally
        {
            DeleteStaging(staging);
            DeleteStaging(staging + ".wal");
        }
    }

    private static void WriteDatabase(DataWorld data, string path, DocumentSetting? saveAsSettings)
    {
        var ids = new Dictionary<Entity, int> { [data.Document] = 0 };
        foreach (var entity in data.World.CreateQuery().Tagged<ToSerializeTag>().Build().EnumerateWithEntities())
            if (entity != data.Document) ids.Add(entity, ids.Count);
        var context = new ProjectWriteContext(ids);
        using var connection = ProjectDatabase.InMemory();
        connection.Execute($"ATTACH '{path.Replace("'", "''")}' AS project (BLOCK_SIZE 65536, STORAGE_VERSION 'v1.5.0');");
        connection.Execute("USE project;");
        connection.Execute("BEGIN TRANSACTION;");
        connection.Execute("CREATE TABLE metadata (key VARCHAR PRIMARY KEY, value VARCHAR NOT NULL);");
        connection.Execute($"""
            INSERT INTO metadata VALUES ('format', '{FormatName}'), ('format_version', '{FormatVersion}'),
                                        ('created_by', 'Ciallo'), ('ciallo_version', '{AppVersion.Release}');
            """);
        connection.Execute("CREATE TABLE entities (id INTEGER PRIMARY KEY);");
        connection.Execute($"INSERT INTO entities SELECT CAST(range AS INTEGER) FROM range({ids.Count});");
        foreach (var component in ProjectFormatRegistry.Components)
        {
            var fields = component.Columns.Select(c => Quote(c.Name) + " " + c.SqlType).Prepend("entity_id INTEGER PRIMARY KEY");
            connection.Execute($"CREATE TABLE {Quote(component.TableName)} ({string.Join(", ", fields)});");
            using var appender = connection.CreateBatchAppender(component.TableName);
            if (saveAsSettings is not null && component is ComponentDescriptor<DocumentSetting> document)
            {
                var row = appender.CreateRow();
                row.AppendValue(0);
                document.Write(saveAsSettings, row, context);
                row.EndRow();
                continue;
            }
            component.WriteRows(data.World, appender, context);
        }
        connection.Execute("COMMIT;");
        connection.Execute("CHECKPOINT project;");
        connection.Execute("USE memory;");
        connection.Execute("DETACH project;");
    }

    private static int ReadVersion(ProjectDatabase connection)
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal);
        connection.Execute("SELECT key, value FROM metadata;", chunk =>
        {
            var keys = chunk[0];
            var values = chunk[1];
            for (ulong row = 0; row < chunk.Count; row++)
                if (!metadata.TryAdd(keys.String(row), values.String(row)))
                    throw new InvalidDataException("Duplicate project metadata key.");
        });
        if (metadata.GetValueOrDefault("format") != FormatName ||
            !int.TryParse(metadata.GetValueOrDefault("format_version"), out int version) ||
            version is < 1 or > FormatVersion)
            throw new InvalidDataException("Unsupported Ciallo project format.");
        return version;
    }

    private static int[] ReadIds(ProjectDatabase connection)
    {
        var ids = new List<int>();
        connection.Execute("SELECT id FROM entities ORDER BY id;", chunk =>
        {
            var column = chunk[0];
            for (ulong row = 0; row < chunk.Count; row++)
            {
                int id = column.Int32(row);
                if (id < 0 || (ids.Count > 0 && id <= ids[^1]))
                    throw new InvalidDataException("Invalid or duplicate entity id.");
                ids.Add(id);
            }
        });
        if (ids.Count == 0 || ids[0] != 0) throw new InvalidDataException("Missing document entity id 0.");
        return ids.ToArray();
    }

    private static Dictionary<string, HashSet<string>> CheckTables(ProjectDatabase connection,
        IReadOnlyList<ComponentDescriptor> components, int version)
    {
        var expected = components.Select(c => c.TableName).Append("metadata").Append("entities").ToHashSet(StringComparer.Ordinal);
        var found = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        connection.Execute("SELECT table_name, column_name FROM information_schema.columns WHERE table_schema = 'main';", chunk =>
        {
            var tables = chunk[0];
            var columns = chunk[1];
            for (ulong row = 0; row < chunk.Count; row++)
            {
                var table = tables.String(row);
                if (!found.TryGetValue(table, out var fields)) found.Add(table, fields = new(StringComparer.Ordinal));
                fields.Add(columns.String(row));
            }
        });
        var unsupported = found.Keys.Except(expected).ToArray();
        if (version == 1)
            expected.ExceptWith(["component_ColorManager", "component_ShapeSetting"]);
        if (version < 5) expected.Remove("component_LayerMaskSetting");
        if (version < 4) expected.Remove("component_CommonBrushSetting");
        if (unsupported.Length != 0 || !expected.IsSubsetOf(found.Keys))
            throw new InvalidDataException($"Project tables differ. Missing: {string.Join(", ", expected.Except(found.Keys))}; unsupported: {string.Join(", ", unsupported)}.");
        return found;
    }

    private static bool ReadComponent(ProjectDatabase connection, ComponentDescriptor component, ProjectReadContext context,
        IReadOnlyDictionary<string, HashSet<string>> tables)
    {
        var columns = component.Columns.Select(c => c.Name).ToArray();
        var actual = tables[component.TableName];
        bool legacyPaper = context.Version < 3 && component.Name == nameof(DocumentSetting);
        bool hasOverrideColor = context.Version == 1 && component.Name == nameof(StrokeSetting) &&
            !tables.ContainsKey("component_ShapeSetting") && actual.Contains("OverrideColor");
        var expected = columns.Append("entity_id").ToHashSet(StringComparer.Ordinal);
        bool legacyLayer = context.Version < 5 && component.Name == nameof(CommonLayerSetting) && !actual.Contains(nameof(CommonLayerSetting.Mask));
        if (legacyLayer) expected.Remove(nameof(CommonLayerSetting.Mask));
        if (legacyPaper) { expected.Remove(nameof(DocumentSetting.ArtboardBounds)); expected.Add("ReferenceSize"); }
        if (hasOverrideColor) expected.Add("OverrideColor");
        var missing = expected.Except(actual).Where(c => context.Version != 1 || VersionOneFieldDefault(component.Name, c) is null).ToArray();
        // For a marker, row membership is the entire payload.
        var unsupported = columns.Length == 0 ? [] : actual.Except(expected).ToArray();
        if (missing.Length != 0 || unsupported.Length != 0)
            throw new InvalidDataException($"Fields differ in {component.TableName}. Missing: {string.Join(", ", missing)}; unsupported: {string.Join(", ", unsupported)}.");

        var projection = columns.Select(c => legacyLayer && c == nameof(CommonLayerSetting.Mask) ? "NULL::INTEGER" :
            legacyPaper && c == nameof(DocumentSetting.ArtboardBounds)
            ? "{x0: -ReferenceSize.x/2, y0: -ReferenceSize.y/2, x1: ReferenceSize.x/2, y1: ReferenceSize.y/2}::" + ProjectCodecs.Bounds.SqlType
            : actual.Contains(c) ? Quote(c) : VersionOneFieldDefault(component.Name, c)!);
        var sql = $"SELECT {string.Join(", ", projection.Prepend("entity_id"))} FROM {Quote(component.TableName)};";
        connection.Execute(sql, chunk => component.ReadRows(chunk, context));
        return hasOverrideColor;
    }

    private static string? VersionOneFieldDefault(string component, string column) => (component, column) switch
    {
        (nameof(BrushManager), nameof(BrushManager.CurrentStrokeRadius)) =>
            BrushManager.DefaultStrokeRadius.ToString(System.Globalization.CultureInfo.InvariantCulture) + "::FLOAT",
        (nameof(FillBrushSetting), nameof(FillBrushSetting.ActiveBrushFlags)) => "0::INTEGER",
        _ => null,
    };

    private static void CompleteVersionOneDocument(ProjectDatabase connection, ProjectReadContext context,
        IReadOnlyDictionary<string, HashSet<string>> tables, bool hasOverrideColor)
    {
        if (!tables.ContainsKey("component_ColorManager")) context.Entities[0].Add(new ColorManager());
        if (!tables.ContainsKey("component_ShapeSetting"))
            foreach (var entity in context.Entities.Values)
                if (entity.Has<StrokeSetting>() || entity.Has<FilledPolygonSetting>() || entity.Has<VectorFillMarkerSetting>())
                    entity.Add(new ShapeSetting());

        if (!hasOverrideColor) return;
        connection.Execute("SELECT entity_id, OverrideColor FROM component_StrokeSetting WHERE OverrideColor IS NOT NULL;", chunk =>
        {
            // Preserve the old color without enabling shape-color brush flags.
            var ids = chunk[0];
            var color = ProjectCodecs.Color.Bind(chunk[1], context);
            for (ulong row = 0; row < chunk.Count; row++)
                context.Resolve(ids.Int32(row)).Get<ShapeSetting>().Color.Value = color(row);
        });
    }

    private static string Quote(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";
    private static void DeleteStaging(string path)
    {
        try { File.Delete(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Diagnostics.AppLog.Failed(error, "Document.Cleanup");
        }
    }
}
