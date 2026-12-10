using Newtonsoft.Json;
using R3;

namespace Ciallo;

/// <summary>Stores only Value and preserves existing Avalonia bindings when populating preferences.</summary>
public sealed class ReactivePropertyConverter : JsonConverter
{
    public static readonly ReactivePropertyConverter Instance = new();

    public override bool CanConvert(Type objectType) => objectType.IsGenericType &&
        objectType.GetGenericTypeDefinition() == typeof(BindableReactiveProperty<>);

    public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer)
    {
        if (value is null) { writer.WriteNull(); return; }
        serializer.Serialize(writer, value.GetType().GetProperty("Value")!.GetValue(value));
    }

    public override object ReadJson(JsonReader reader, Type objectType, object? existingValue,
        JsonSerializer serializer)
    {
        var value = serializer.Deserialize(reader, objectType.GenericTypeArguments[0]);
        var property = existingValue ?? Activator.CreateInstance(objectType)!;
        objectType.GetProperty("Value")!.SetValue(property, value);
        return property;
    }
}
