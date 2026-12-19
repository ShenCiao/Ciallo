namespace Ciallo;

/// <summary>Generate JSON and in-memory transfers for the model's DataMember fields and properties.</summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class GenerateSettingsAttribute : Attribute
{
    public bool CopyOnly { get; init; }
    public bool RequireAll { get; init; }
}

[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
internal sealed class IgnoreSettingsCopyAttribute : Attribute;
