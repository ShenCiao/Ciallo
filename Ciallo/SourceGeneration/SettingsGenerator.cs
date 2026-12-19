using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace SourceGeneration;

[Generator]
public sealed class SettingsGenerator : IIncrementalGenerator
{
    internal const string DataMember = "System.Runtime.Serialization.DataMemberAttribute";
    private static readonly DiagnosticDescriptor DuplicateName = new("CIALLO012", "Duplicate settings key",
        "{0} already has a setting named '{1}'", "Persistence", DiagnosticSeverity.Error, true);

    private static readonly DiagnosticDescriptor EntityCopy = new("CIALLO013", "Explicit entity copy required",
        "Mark '{0}' with [IgnoreSettingsCopy] and copy its entity relationship explicitly", "Persistence", DiagnosticSeverity.Error, true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var models = context.SyntaxProvider.ForAttributeWithMetadataName("Ciallo.GenerateSettingsAttribute",
            static (node, _) => node is ClassDeclarationSyntax,
            static (ctx, _) => (Type: (INamedTypeSymbol)ctx.TargetSymbol,
                CopyOnly: ctx.Attributes[0].NamedArguments.Any(p => p.Key == "CopyOnly" && p.Value.Value is true),
                RequireAll: ctx.Attributes[0].NamedArguments.Any(p => p.Key == "RequireAll" && p.Value.Value is true)));
        context.RegisterSourceOutput(models, static (ctx, model) => Emit(ctx, model.Type, model.CopyOnly, model.RequireAll));
    }

    internal static void Emit(SourceProductionContext ctx, INamedTypeSymbol type, bool copyOnly = false,
        bool requireAll = false, params string[] generatedGroups)
    {
        var code = new SettingsCode();
        // Roslyn only exposes the handwritten part of the model to other generators.
        var keys = new HashSet<string>(generatedGroups);
        foreach (var member in type.GetMembers())
        {
            var attr = member.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == DataMember);
            if (attr == null) continue;
            var key = attr.NamedArguments.FirstOrDefault(p => p.Key == "Name").Value.Value as string ?? member.Name;
            if (!keys.Add(key))
            {
                ctx.ReportDiagnostic(Diagnostic.Create(DuplicateName, member.Locations[0], type.Name, key));
                return;
            }
            var value = member is IFieldSymbol field ? field.Type : ((IPropertySymbol)member).Type;
            code.CopyMember = !member.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "Ciallo.IgnoreSettingsCopyAttribute");
            if (code.CopyMember && ContainsEntity(value))
            {
                ctx.ReportDiagnostic(Diagnostic.Create(EntityCopy, member.Locations[0], member.Name));
                return;
            }
            var access = SyntaxFacts.GetKeywordKind(member.Name) == SyntaxKind.None ? member.Name : "@" + member.Name;
            if (value is INamedTypeSymbol generic)
            {
                switch (generic.OriginalDefinition.ToDisplayString())
                {
                    case "R3.BindableReactiveProperty<T>":
                        code.Value(key, access + ".Value", generic.TypeArguments[0]);
                        continue;
                    case "ObservableCollections.ObservableList<T>":
                        code.List(key, access, generic.TypeArguments[0]);
                        continue;
                }
            }
            // Read-only groups (including generated ToolPreferences) own their bindings.
            if (member is IPropertySymbol { SetMethod: null } or IFieldSymbol { IsReadOnly: true })
                code.Group(key, access);
            else
                code.Value(key, access, value);
        }
        code.CopyMember = true;
        foreach (var group in generatedGroups) code.Group(group, group);
        code.Emit(ctx, type.ContainingNamespace.ToDisplayString(), type.Name, copyOnly, requireAll);
    }
    private static bool ContainsEntity(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol a => ContainsEntity(a.ElementType),
        INamedTypeSymbol n => n.ToDisplayString() == "Frent.Entity" || n.TypeArguments.Any(ContainsEntity),
        _ => false
    };
}

// Emit direct access to the model, not a DTO that System.Text.Json's generator cannot see.
internal sealed class SettingsCode
{
    private readonly StringBuilder _write = new();
    private readonly StringBuilder _read = new();
    internal bool CopyMember { get; set; } = true;
    private readonly StringBuilder _copy = new();

    // Referencing AppJson's generated properties makes missing value codecs a build error.
    private static string JsonTypeName(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => JsonTypeName(array.ElementType) + "Array",
        INamedTypeSymbol { IsGenericType: true } generic =>
            generic.Name + string.Concat(generic.TypeArguments.Select(JsonTypeName)),
        _ => type.Name
    };

    private void Member(string key, string write, string read, string copy, bool nullable = false)
    {
        var literal = SymbolDisplay.FormatLiteral(key, true);
        _write.AppendLine($"        writer.WritePropertyName({literal});").AppendLine($"        {write}");
        _read.AppendLine($"        if (settings.TryGet({literal}, out value{(nullable ? ", allowNull: true" : "")}))")
            .AppendLine($"            {read}");
        if (CopyMember) _copy.AppendLine($"        {copy}");
    }

    internal void Value(string key, string access, ITypeSymbol type)
    {
        var info = "AppJson.Default." + JsonTypeName(type);
        var nullable = type.NullableAnnotation == NullableAnnotation.Annotated;
        var source = $"model.{access}" + (nullable && type.IsReferenceType ? "!" : "");
        var decoded = $"value.Deserialize({info})" + (!nullable && type.IsReferenceType ? "!" : "");
        Member(key, $"JsonSerializer.Serialize(writer, {source}, {info});",
            $"model.{access} = {decoded};", $"target.{access} = this.{access};", nullable);
    }

    internal void List(string key, string access, ITypeSymbol element)
    {
        var info = "AppJson.Default." + JsonTypeName(element) + "Array";
        Member(key, $"JsonSerializer.Serialize(writer, model.{access}.ToArray(), {info});",
            $"{{ model.{access}.Clear(); model.{access}.AddRange(value.Deserialize({info})!); }}",
            $"target.{access}.Clear(); target.{access}.AddRange(this.{access});");
    }

    internal void Group(string key, string access) => Member(key,
        $"model.{access}.WriteSettings(writer);", $"model.{access}.ApplySettings(value);",
        $"this.{access}.CopySettingsTo(target.{access});");

    internal void Emit(SourceProductionContext ctx, string ns, string name, bool copyOnly = false, bool requireAll = false)
    {
        var copy = $$"""
            // <auto-generated/>
            #nullable enable
            namespace {{ns}};

            partial class {{name}}
            {
                internal {{name}} CopySettingsTo({{name}} target)
                {
            {{_copy.ToString().TrimEnd()}}
                    return target;
                }
            }
            """;
        ctx.AddSource(name + ".Copy.g.cs", SourceText.From(copy, Encoding.UTF8));
        if (copyOnly) return;

        // A document component can also be a user preset. Only the preset codec knows AppJson.
        var type = $"global::{ns}.{name}";
        var json = $$"""
            // <auto-generated/>
            #nullable enable
            using System.Linq;
            using System.Text.Json;
            namespace Ciallo.UserData;

            internal static partial class SettingsJson
            {
                internal static void WriteSettings(this {{type}} model, Utf8JsonWriter writer)
                {
                    writer.WriteStartObject();
            {{_write.ToString().TrimEnd()}}
                    writer.WriteEndObject();
                }

                internal static void ApplySettings(this {{type}} model, JsonElement data)
                {
                    var settings = new SettingsReader(data, requireAll: {{(requireAll ? "true" : "false")}});
                    JsonElement value;
            {{_read.ToString().TrimEnd()}}
                }
            }
            """;
        ctx.AddSource(name + ".Settings.g.cs", SourceText.From(json, Encoding.UTF8));
    }
}
