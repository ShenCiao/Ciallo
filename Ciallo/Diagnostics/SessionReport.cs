using System.Text.Json;

namespace Ciallo.Diagnostics;

internal static class SessionReport
{
    // Called only on explicit copy, off the UI thread. Project just the public fields;
    // in particular, exception messages in the same record can contain private paths.
    internal static string Previous(string directory, string current)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(directory, "ciallo-*.clef").OrderDescending(StringComparer.Ordinal))
            {
                string? latest = null;
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                while (reader.ReadLine() is { } line)
                {
                    if (!line.Contains("\"Lifecycle\":", StringComparison.Ordinal)) continue;
                    try
                    {
                        using var json = JsonDocument.Parse(line);
                        var entry = json.RootElement;
                        if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty("Session", out var session) || !Guid.TryParseExact(session.ToString(), "N", out var id) || id.ToString("N") == current) continue;
                        if (!entry.TryGetProperty("Lifecycle", out var lifecycle)) continue;
                        var status = lifecycle.ToString() switch {
                            "Start" => "started (no later status recorded)", "End" => "exited", "Crash" => "crashed", _ => null };
                        if (status != null) latest = $"{id:N}: {status}";
                    }
                    catch (JsonException) { /* Last line may still be in flight or cut short by process termination. */ }
                }
                if (latest != null) return latest;
            }
            return "None retained";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return $"Unavailable ({e.GetType().Name})"; }
    }
}
