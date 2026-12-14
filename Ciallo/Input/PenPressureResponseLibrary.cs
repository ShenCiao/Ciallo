using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json;

namespace Ciallo.Input;

/// <summary>Measured (physical pressure in grams, digital pressure normalized to 0..1) samples.</summary>
public sealed record PenPressureEntry(string Brand, string PenEntityId, string TabletEntityId,
    string Date, ImmutableArray<Vector2> Records)
{
    public static string ShortName(string entityId) => entityId[(entityId.LastIndexOf('.') + 1)..];
}

public static class PenPressureResponseLibrary
{
    private static readonly Lazy<ImmutableArray<PenPressureEntry>> Cache = new(Load);
    public static ImmutableArray<PenPressureEntry> Entries => Cache.Value;

    private static ImmutableArray<PenPressureEntry> Load()
    {
        var entries = ImmutableArray.CreateBuilder<PenPressureEntry>();
        var assembly = typeof(PenPressureResponseLibrary).Assembly;
        foreach (var name in assembly.GetManifestResourceNames()
                     .Where(n => n.StartsWith("Ciallo.PressureResponse.", StringComparison.Ordinal)).Order())
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var json = JsonDocument.Parse(stream);
            foreach (var entry in json.RootElement.GetProperty("PressureResponse").EnumerateArray())
            {
                if (!entry.TryGetProperty("Records", out var records) || records.ValueKind != JsonValueKind.Array)
                    continue;
                var samples = records.EnumerateArray()
                    .Select(r => new Vector2(r[0].GetSingle(), r[1].GetSingle() / 100f)).ToImmutableArray();
                entries.Add(new(entry.GetProperty("Brand").GetString()!,
                    entry.GetProperty("PenEntityId").GetString()!, entry.GetProperty("TabletEntityId").GetString()!,
                    entry.GetProperty("Date").GetString()!, samples));
            }
        }
        return entries.ToImmutable();
    }

    public static IReadOnlyList<string> Brands() => Entries.Select(e => e.Brand).Distinct().Order().ToImmutableArray();
    public static IReadOnlyList<string> PensOf(string brand) => Entries.Where(e => e.Brand == brand)
        .Select(e => e.PenEntityId).Distinct().Order().ToImmutableArray();
    public static IReadOnlyList<string> TabletsOf(string brand, string pen) =>
        Entries.Where(e => e.Brand == brand && e.PenEntityId == pen)
            .Select(e => e.TabletEntityId).Distinct().Order().ToImmutableArray();
    public static IReadOnlyList<PenPressureEntry> Match(string brand, string pen, string tablet) =>
        Entries.Where(e => e.Brand == brand && e.PenEntityId == pen && e.TabletEntityId == tablet).ToImmutableArray();
    public static PenPressureEntry? MatchLatest(string brand, string pen, string tablet) =>
        Match(brand, pen, tablet).MaxBy(e => e.Date, StringComparer.Ordinal);
}
