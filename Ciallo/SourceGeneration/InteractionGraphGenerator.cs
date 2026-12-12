using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace SourceGeneration;

[Generator]
public sealed class InteractionGraphGenerator : IIncrementalGenerator
{
    const string Register = "Ciallo.Tool.RegisterStateAttribute", Child = "Ciallo.Tool.SubstateAttribute",
        Access = "Ciallo.Tool.StateAccessAttribute", Persistent = "System.Runtime.Serialization.DataMemberAttribute";
    private static readonly DiagnosticDescriptor Invalid = new("CIALLO010", "Invalid interaction graph", "{0}",
        "Interaction", DiagnosticSeverity.Error, true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var states = context.SyntaxProvider.ForAttributeWithMetadataName(Register, static (n, _) => n is ClassDeclarationSyntax,
            static (ctx, _) => (INamedTypeSymbol)ctx.TargetSymbol).Collect();
        context.RegisterSourceOutput(states, Emit);
    }

    static bool Has(ISymbol s, string attr) => s.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == attr);
    static ITypeSymbol TypeOf(ISymbol m) => m is IFieldSymbol f ? f.Type : ((IPropertySymbol)m).Type;
    static string TypeName(ISymbol s) => s.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    static string PreferenceName(INamedTypeSymbol s) => s.Name.EndsWith("Tool", StringComparison.Ordinal) ? s.Name.Substring(0, s.Name.Length - 4) : s.Name;
    // Match System.Text.Json's generated property names (e.g. ImmutableArrayVector2).
    // A new parameter type without metadata in AppJson fails the build, not a user's save.
    static string JsonTypeName(ITypeSymbol type) => type is INamedTypeSymbol { IsGenericType: true } generic
        ? generic.Name + string.Concat(generic.TypeArguments.Select(JsonTypeName)) : type.Name;

    static void Emit(SourceProductionContext ctx, ImmutableArray<INamedTypeSymbol> input)
    {
        var states = input.OrderBy(s => s.Name, StringComparer.Ordinal).ToArray();
        var duplicate = states.GroupBy(s => s.Name).FirstOrDefault(g => g.Count() > 1);
        if (duplicate != null)
        {
            ctx.ReportDiagnostic(Diagnostic.Create(Invalid, duplicate.Last().Locations[0],
                $"State name '{duplicate.Key}' is not unique in the interaction graph."));
            return;
        }
        var parents = new Dictionary<string, string>();
        var graph = new StringBuilder("#nullable enable\nnamespace Ciallo.Tool;\ninternal sealed partial class InteractionGraph {\n");
        var setup = new StringBuilder();
        var prefs = new StringBuilder("#nullable enable\nusing Ciallo.Data;\nnamespace Ciallo.Tool;\ninternal sealed class ToolPreferences : System.IDisposable {\n");
        var capture = new StringBuilder();
        var restore = new StringBuilder();
        var checks = new List<string>(); var dispose = new StringBuilder();
        foreach (var s in states)
        {
            var type = TypeName(s); var member = PreferenceName(s);
            var props = s.GetMembers().Where(m => Has(m, Persistent)).ToArray();
            graph.AppendLine($" internal {type} {s.Name} {{ get; }}");
            setup.AppendLine(props.Length == 0 ? $" {s.Name} = new {type}();" : $" {s.Name} = preferences.{member};");
            if (s.AllInterfaces.Any(i => i.ToDisplayString() == "Ciallo.Tool.ILayerDependent"))
                setup.AppendLine($" {s.Name}.AcceptsLayers = {type}.CanHandleLayers;");
            if (props.Length == 0) continue;
            if (!Has(s, "System.Runtime.Serialization.DataContractAttribute") || !s.DeclaringSyntaxReferences
                .Any(r => r.GetSyntax() is ClassDeclarationSyntax c && c.Modifiers.Any(m => m.ValueText == "partial")))
            {
                ctx.ReportDiagnostic(Diagnostic.Create(Invalid, s.Locations[0],
                    $"Declare {s.Name} partial and mark it [DataContract] to persist its [DataMember] properties."));
                return;
            }
            prefs.AppendLine($" internal {type} {member} {{ get; }} = new();");
            checks.Add(member + ".IsValid");
            var partial = new StringBuilder($"#nullable enable\nusing R3;\nnamespace {s.ContainingNamespace.ToDisplayString()};\npartial class {s.Name} {{\n");
            foreach (var p in props)
            {
                if (p is not (IPropertySymbol or IFieldSymbol) || TypeOf(p) is not INamedTypeSymbol pt || pt.OriginalDefinition.ToDisplayString() != "R3.BindableReactiveProperty<T>")
                { ctx.ReportDiagnostic(Diagnostic.Create(Invalid, p.Locations.FirstOrDefault(), $"Persistent interaction member {p} must be a BindableReactiveProperty<T>.")); return; }
                var info = "AppJson.Default." + JsonTypeName(pt.TypeArguments[0]);
                capture.AppendLine($"  data.Write(\"{member}\", \"{p.Name}\", {member}.{p.Name}.Value, {info});");
                restore.AppendLine($"  data.Read(\"{member}\", \"{p.Name}\", {member}.{p.Name}, {info});");
            }
            partial.AppendLine(" internal override System.IDisposable WatchParameters(System.Action changed) => Disposable.Combine(");
            partial.AppendLine(string.Join(",\n", props.Select(p => $"  {p.Name}.Skip(1).Subscribe(_ => changed())")) + ");");
            partial.AppendLine(" internal void DisposeOwnedPreferences() {");
            foreach (var p in props) partial.AppendLine($" {p.Name}.Dispose();");
            dispose.AppendLine($" {member}.DisposeOwnedPreferences();");
            ctx.AddSource(s.Name + ".Preferences.g.cs", SourceText.From(partial.AppendLine(" } }").ToString(), Encoding.UTF8));
        }
        foreach (var s in states)
        {
            for (var t = s; t != null; t = t.BaseType)
            foreach (var m in t.GetMembers().Where(m => Has(m, Access) || (SymbolEqualityComparer.Default.Equals(t, s) && Has(m, Child))))
            {
                var target = TypeOf(m);
                if (!states.Any(x => SymbolEqualityComparer.Default.Equals(x, target))) { ctx.ReportDiagnostic(Diagnostic.Create(Invalid, m.Locations.FirstOrDefault(), $"Unregistered interaction {target}.")); return; }
                setup.AppendLine($" {s.Name}.{m.Name} = {target.Name};");
                if (!Has(m, Child)) continue;
                if (parents.ContainsKey(target.Name)) { ctx.ReportDiagnostic(Diagnostic.Create(Invalid, m.Locations.FirstOrDefault(), $"{target} already has a parent. Use [StateAccess] for a non-owning reference.")); return; }
                parents.Add(target.Name, s.Name);
                setup.AppendLine($" {target.Name}.Parent = {s.Name};");
            }
        }
        foreach (var s in states)
        {
            var seen = new HashSet<string>(); var name = s.Name;
            while (parents.TryGetValue(name, out var parent))
            {
                if (!seen.Add(name))
                {
                    ctx.ReportDiagnostic(Diagnostic.Create(Invalid, s.Locations[0], $"Cycle at {name}."));
                    return;
                }
                name = parent;
            }
        }
        graph.AppendLine(" internal InteractionGraph(ToolPreferences preferences) {").Append(setup)
            .AppendLine($" All = [{string.Join(", ", states.Select(s => s.Name))}]; }}");
        graph.AppendLine(" internal InteractionState[] All { get; } }");
        prefs.AppendLine(" internal bool IsValid => " + (checks.Count == 0 ? "true" : string.Join(" && ", checks)) + ";")
            .AppendLine(" internal ToolSettings Snapshot() {")
            .AppendLine("  var data = new ToolSettings();").Append(capture)
            .AppendLine("  return data;").AppendLine(" }")
            .AppendLine(" internal void Restore(ToolSettings data) {").Append(restore).AppendLine(" }")
            .AppendLine(" public void Dispose() {").Append(dispose).AppendLine(" } }");
        ctx.AddSource("InteractionGraph.g.cs", SourceText.From(graph.ToString(), Encoding.UTF8));
        ctx.AddSource("ToolPreferences.g.cs", SourceText.From(prefs.ToString(), Encoding.UTF8));
    }
}
