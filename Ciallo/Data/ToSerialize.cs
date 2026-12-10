namespace Ciallo.Data;

/// <summary>Identifies a document component; DataMember selects its stored members.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class ToSerializeAttribute : Attribute;

/// <summary>Marks live document entities included in persistence, excluding undo and temporary entities.</summary>
public struct ToSerializeTag;
