using System.Text.Json;

namespace Ciallo.Data;

/// <summary>Generate JSON and in-memory transfers for the model's DataMember fields and properties.</summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class GenerateSettingsAttribute : Attribute
{
    public bool CopyOnly { get; init; }
    public bool RequireAll { get; init; }
}

internal readonly struct SettingsReader(JsonElement data, bool requireAll)
{
    private readonly JsonElement _object = data.ValueKind == JsonValueKind.Object
        ? data : throw new JsonException("Expected a settings object.");

    // Missing preferences leave live bindings alone. Explicit null clears nullable values.
    internal bool TryGet(string name, out JsonElement value, bool allowNull = false)
    {
        if (_object.TryGetProperty(name, out value) && (allowNull || value.ValueKind != JsonValueKind.Null))
            return true;
        if (requireAll) throw new JsonException($"Expected a value for {name}.");
        return false;
    }
}
