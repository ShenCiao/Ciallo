using DuckDB.NET.Native;
using static DuckDB.NET.Native.NativeMethods;

namespace Ciallo.Data;

internal sealed class ProjectDatabase : IDisposable
{
    private readonly DuckDBDatabase _database;
    private readonly DuckDBNativeConnection _connection;

    public static ProjectDatabase OpenRead(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Project file not found.", path);
        return new(path);
    }

    // Saving attaches a fresh staging file to a private in-memory database.
    public static ProjectDatabase InMemory() => new(null);

    private ProjectDatabase(string? path)
    {
        if (!Configuration.DuckDBCreateConfig(out var config).IsSuccess())
            throw new IOException("Could not create DuckDB configuration.");
        using (config)
        {
            if (path is not null)
            {
                Set("access_mode", "READ_ONLY");
                Set("enable_external_access", "false");
                Set("autoinstall_known_extensions", "false");
                Set("autoload_known_extensions", "false");
                Set("allow_community_extensions", "false");
                Set("lock_configuration", "true");
            }
            if (!Startup.DuckDBOpen(path, out _database, config, out var error).IsSuccess())
                throw new IOException(error);
        }
        if (!Startup.DuckDBConnect(_database, out _connection).IsSuccess())
        {
            _database.Dispose();
            throw new IOException("Could not connect to the project database.");
        }

        void Set(string option, string value)
        {
            if (!Configuration.DuckDBSetConfig(config, option, value).IsSuccess())
                throw new IOException($"Could not set DuckDB option {option}.");
        }
    }

    public DuckDbBatchAppender CreateBatchAppender(string table) => new(_connection, table);

    public void Execute(string sql, Action<ProjectChunk>? read = null)
    {
        var status = Query.DuckDBQuery(_connection, sql, out var result);
        try
        {
            if (!status.IsSuccess()) throw new IOException(Query.DuckDBResultError(ref result));
            if (read is null) return;
            while (true)
            {
                using var chunk = Query.DuckDBFetchChunk(result);
                if (chunk.IsInvalid) return;
                read(new ProjectChunk(chunk));
            }
        }
        finally { Query.DuckDBDestroyResult(ref result); }
    }

    public void Dispose()
    {
        _connection.Dispose();
        _database.Dispose();
    }
}

internal readonly ref struct ProjectChunk(DuckDBDataChunk chunk)
{
    public ulong Count { get; } = DataChunks.DuckDBDataChunkGetSize(chunk);
    public ProjectVector this[int column] => new(DataChunks.DuckDBDataChunkGetVector(chunk, column));
}
