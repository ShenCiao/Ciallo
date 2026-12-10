using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace SourceGeneration;

[Generator]
public sealed class ToolTemplateGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var files = context.AdditionalTextsProvider.Where(f => f.Path.EndsWith(".ToolProperties.axaml", StringComparison.OrdinalIgnoreCase))
            .Combine(context.AnalyzerConfigOptionsProvider).Select((pair, ct) => {
                var file = pair.Left;
                pair.Right.GlobalOptions.TryGetValue("build_property.ProjectDir", out var rootPath);
                var path = rootPath == null ? null : new Uri(rootPath).MakeRelativeUri(new Uri(file.Path)).ToString();
                string? target = null;
                try
                {
                    var root = XDocument.Parse(file.GetText(ct)!.ToString()).Root!;
                    var name = ((string?)root.Attribute("DataType"))?.Split(':');
                    if (root.Name.LocalName == "DataTemplate" && name?.Length == 2)
                        target = root.GetNamespaceOfPrefix(name[0])?.NamespaceName + ":" + name[1];
                }
                catch (System.Xml.XmlException) { /* Avalonia reports the XML parse error with line information. */ }
                return (Path: path, Target: target);
            }).Collect();
        context.RegisterSourceOutput(files, (ctx, items) => {
            var seen = new HashSet<string>();
            var uris = new List<string>();
            foreach (var item in items.OrderBy(i => i.Path, StringComparer.Ordinal))
            {
                if (item.Target == null || string.IsNullOrEmpty(item.Path) || !seen.Add(item.Target))
                {
                    ctx.ReportDiagnostic(Diagnostic.Create(new DiagnosticDescriptor("CIALLO011", "Invalid tool property template",
                        "{0}: expected a standalone DataTemplate with a unique qualified DataType (found '{1}')", "ToolPanel", DiagnosticSeverity.Error, true),
                        Location.None, item.Path, item.Target));
                    continue;
                }
                uris.Add(SymbolDisplay.FormatLiteral("avares://Ciallo/" + item.Path!.Replace('\\', '/'), true));
            }
            ctx.AddSource("ToolPropertyTemplates.g.cs", SourceText.From("namespace Ciallo.GuiControl; internal static partial class ToolPropertyTemplates { private static string[] Sources => [" + string.Join(",", uris) + "]; }", Encoding.UTF8));
        });
    }
}
