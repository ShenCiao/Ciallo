using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Ciallo.UserData;

// Node numbers refer to this snapshot's containment order, not Dock.Id: floating a pane can copy its Id.
internal sealed record WorkspaceLayoutSnapshot(JsonElement Dock, Dictionary<int, double> Collapsed,
    Dictionary<string, int> ReturnTo, bool[] OpenWindows);

internal static class WorkspaceLayoutFile
{
    internal static WorkspaceLayoutSnapshot? Load(string path)
    {
        if (!File.Exists(path)) return null;
        return JsonSerializer.Deserialize(File.ReadAllBytes(path), AppJson.Default.WorkspaceLayoutSnapshot)
            ?? throw new JsonException();
    }

    internal static void Save(string path, WorkspaceLayoutSnapshot snapshot, DateTime changed)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(snapshot, AppJson.Default.WorkspaceLayoutSnapshot);
        // A slow debounce/closing flush must not supersede a later edit in another process.
        var key = OperatingSystem.IsWindows() ? path.ToUpperInvariant() : path;
        using var mutex = new Mutex(false, "Ciallo.Workspace." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))));
        try { mutex.WaitOne(); } catch (AbandonedMutexException) { /* The previous writer exited with the lock. */ }
        try
        {
            if (File.GetLastWriteTimeUtc(path) <= changed) UserDataFiles.WriteAtomic(path, bytes, changed);
        }
        finally { mutex.ReleaseMutex(); }
    }
}
