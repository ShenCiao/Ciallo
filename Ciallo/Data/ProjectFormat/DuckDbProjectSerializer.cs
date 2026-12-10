using System.Collections.Immutable;
using System.Numerics;
using DuckDB.NET.Data;
using Frent;

namespace Ciallo.Data;

public static class DuckDbProjectSerializer
{
    public const int FormatVersion = 3;
    private const string FormatName = "ciallo-project-duckdb";

    public static DataWorld Load(string filePath) => Diagnostics.AppLog.Operation("Document.Open", () => LoadCore(filePath));

    internal static ImmutableArray<Vector4> ReadSwatches(string filePath)
    {
        using var connection = ReadConnection(Path.GetFullPath(filePath));
        connection.Open();
        int version = ReadVersion(connection);
        var tables = CheckTables(connection, ProjectFormatRegistry.Components, version);
        if (!tables.Contains("component_ColorManager")) return []; // Optional only in format 1.

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Swatches FROM component_ColorManager WHERE entity_id = 0;";
        using var reader = command.ExecuteReader();
        if (!reader.Read() || reader.IsDBNull(0)) throw new InvalidDataException("Missing document swatches.");
        var swatches = ProjectCodecs.ImmutableArray(ProjectCodecs.Color).Read(reader.GetValue(0),
            new(version, ImmutableDictionary<int, Entity>.Empty));
        if (reader.Read()) throw new InvalidDataException("Duplicate document color manager.");
        return swatches;
    }

    private static DuckDBConnection ReadConnection(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Project file not found.", path);
        var options = new DuckDBConnectionStringBuilder { DataSource = path };
        options["ACCESS_MODE"] = "READ_ONLY";
        options["enable_external_access"] = false;
        options["autoinstall_known_extensions"] = false;
        options["autoload_known_extensions"] = false;
        options["allow_community_extensions"] = false;
        options["lock_configuration"] = true;
        return new DuckDBConnection(options.ConnectionString);
    }

    private static DataWorld LoadCore(string filePath)
    {
        var path = Path.GetFullPath(filePath);
        using var connection = ReadConnection(path);
        connection.Open();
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
                if (tables.Contains(component.TableName))
                    hasOverrideColor |= ReadComponent(connection, component, context, tables);
            if (version == 1) CompleteVersionOneDocument(connection, context, tables, hasOverrideColor);
            DocumentDataValidation.Validate(data);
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

    internal static void Save(DataWorld data, string filePath, DocumentSetting? saveAsSettings) =>
        Diagnostics.AppLog.Operation("Document.Save", () => SaveCore(data, filePath, saveAsSettings));

    private static void SaveCore(DataWorld data, string filePath, DocumentSetting? saveAsSettings)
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
        using var connection = new DuckDBConnection("Data Source=:memory:");
        connection.Open();
        Execute(connection, $"ATTACH '{path.Replace("'", "''")}' AS project (BLOCK_SIZE 65536, STORAGE_VERSION 'v1.5.0');");
        Execute(connection, "USE project;");
        Execute(connection, "BEGIN TRANSACTION;");
        Execute(connection, "CREATE TABLE metadata (key VARCHAR PRIMARY KEY, value VARCHAR NOT NULL);");
        Execute(connection, $"""
            INSERT INTO metadata VALUES ('format', '{FormatName}'), ('format_version', '{FormatVersion}'),
                                        ('created_by', 'Ciallo'), ('ciallo_version', '{AppVersion.Release}');
            """);
        Execute(connection, "CREATE TABLE entities (id INTEGER PRIMARY KEY);");
        Execute(connection, $"INSERT INTO entities SELECT CAST(range AS INTEGER) FROM range({ids.Count});");
        foreach (var component in ProjectFormatRegistry.Components)
        {
            var fields = component.Columns.Select(c => Quote(c.Name) + " " + c.SqlType).Prepend("entity_id INTEGER PRIMARY KEY");
            Execute(connection, $"CREATE TABLE {Quote(component.TableName)} ({string.Join(", ", fields)});");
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
        Execute(connection, "COMMIT;");
        Execute(connection, "CHECKPOINT project;");
        Execute(connection, "USE memory;");
        Execute(connection, "DETACH project;");
    }

    private static int ReadVersion(DuckDBConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT key, value FROM metadata;";
        using var reader = command.ExecuteReader();
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.Read())
            if (!metadata.TryAdd(reader.GetString(0), reader.GetString(1)))
                throw new InvalidDataException("Duplicate project metadata key.");
        if (metadata.GetValueOrDefault("format") != FormatName ||
            !int.TryParse(metadata.GetValueOrDefault("format_version"), out int version) ||
            version is < 1 or > FormatVersion)
            throw new InvalidDataException("Unsupported Ciallo project format.");
        return version;
    }

    private static int[] ReadIds(DuckDBConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id FROM entities ORDER BY id;";
        using var reader = command.ExecuteReader();
        var ids = new List<int>();
        while (reader.Read())
        {
            int id = reader.GetInt32(0);
            if (id < 0 || (ids.Count > 0 && id <= ids[^1]))
                throw new InvalidDataException("Invalid or duplicate entity id.");
            ids.Add(id);
        }
        if (ids.Count == 0 || ids[0] != 0) throw new InvalidDataException("Missing document entity id 0.");
        return ids.ToArray();
    }

    private static HashSet<string> CheckTables(DuckDBConnection connection, IReadOnlyList<ComponentDescriptor> components, int version)
    {
        var expected = components.Select(c => c.TableName).Append("metadata").Append("entities").ToHashSet(StringComparer.Ordinal);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT table_name FROM information_schema.tables WHERE table_schema = 'main';";
        using var reader = command.ExecuteReader();
        var found = new HashSet<string>(StringComparer.Ordinal);
        while (reader.Read()) found.Add(reader.GetString(0));
        var unsupported = found.Except(expected).ToArray();
        if (version == 1)
            expected.ExceptWith(["component_ColorManager", "component_ShapeSetting"]);
        if (unsupported.Length != 0 || !expected.IsSubsetOf(found))
            throw new InvalidDataException($"Project tables differ. Missing: {string.Join(", ", expected.Except(found))}; unsupported: {string.Join(", ", unsupported)}.");
        return found;
    }

    private static bool ReadComponent(DuckDBConnection connection, ComponentDescriptor component, ProjectReadContext context,
        IReadOnlySet<string> tables)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT * FROM {Quote(component.TableName)} LIMIT 0;";
        var columns = component.Columns.Select(c => c.Name).ToArray();
        HashSet<string> actual;
        bool hasOverrideColor;
        bool legacyPaper = context.Version < 3 && component.Name == nameof(DocumentSetting);
        using (var schema = command.ExecuteReader())
        {
            actual = Enumerable.Range(0, schema.FieldCount).Select(schema.GetName).ToHashSet(StringComparer.Ordinal);
            hasOverrideColor = context.Version == 1 && component.Name == nameof(StrokeSetting) &&
                !tables.Contains("component_ShapeSetting") && actual.Contains("OverrideColor");
            var expected = columns.Append("entity_id").ToHashSet(StringComparer.Ordinal);
            if (legacyPaper) { expected.Remove(nameof(DocumentSetting.ArtboardBounds)); expected.Add("ReferenceSize"); }
            if (hasOverrideColor) expected.Add("OverrideColor");
            var missing = expected.Except(actual).Where(c => context.Version != 1 || VersionOneFieldDefault(component.Name, c) is null).ToArray();
            // For a marker, row membership is the entire payload.
            var unsupported = columns.Length == 0 ? [] : actual.Except(expected).ToArray();
            if (missing.Length != 0 || unsupported.Length != 0)
                throw new InvalidDataException($"Fields differ in {component.TableName}. Missing: {string.Join(", ", missing)}; unsupported: {string.Join(", ", unsupported)}.");
        }
        var projection = columns.Select(c => legacyPaper && c == nameof(DocumentSetting.ArtboardBounds)
            ? "{x0: -ReferenceSize.x/2, y0: -ReferenceSize.y/2, x1: ReferenceSize.x/2, y1: ReferenceSize.y/2} AS ArtboardBounds"
            : actual.Contains(c) ? Quote(c) : VersionOneFieldDefault(component.Name, c)! + " AS " + Quote(c));
        command.CommandText = $"SELECT {string.Join(", ", projection.Prepend("entity_id"))} FROM {Quote(component.TableName)};";
        if (component is ComponentDescriptor<SampledPolyline> &&
            NativeSampleReader.TryRead(connection, command.CommandText, columns, context)) return hasOverrideColor;
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var entity = context.Resolve(reader.GetValue(0));
            if (component.Has(entity)) throw new InvalidDataException($"Duplicate {component.Name} component.");
            component.Read(entity, reader, context);
        }
        return hasOverrideColor;
    }

    private static string? VersionOneFieldDefault(string component, string column) => (component, column) switch
    {
        (nameof(BrushManager), nameof(BrushManager.CurrentStrokeRadius)) =>
            BrushManager.DefaultStrokeRadius.ToString(System.Globalization.CultureInfo.InvariantCulture) + "::FLOAT",
        (nameof(FillBrushSetting), nameof(FillBrushSetting.ActiveBrushFlags)) => "0::INTEGER",
        _ => null,
    };

    private static void CompleteVersionOneDocument(DuckDBConnection connection, ProjectReadContext context,
        IReadOnlySet<string> tables, bool hasOverrideColor)
    {
        if (!tables.Contains("component_ColorManager")) context.Entities[0].Add(new ColorManager());
        if (!tables.Contains("component_ShapeSetting"))
            foreach (var entity in context.Entities.Values)
                if (entity.Has<StrokeSetting>() || entity.Has<FilledPolygonSetting>() || entity.Has<VectorFillMarkerSetting>())
                    entity.Add(new ShapeSetting());

        if (!hasOverrideColor) return;
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT entity_id, OverrideColor FROM component_StrokeSetting WHERE OverrideColor IS NOT NULL;";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            // This field was stored but unused by the old renderer. Preserve its value without
            // enabling shape-color brush flags, which would change existing strokes' appearance.
            var entity = context.Resolve(reader.GetValue(0));
            entity.Get<ShapeSetting>().Color.Value = ProjectCodecs.Color.Read(reader.GetValue(1), context);
        }
    }

    private static void Execute(DuckDBConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
    private static string Quote(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";
    private static void DeleteStaging(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
