using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace SourceGeneration;

[Generator]
public sealed class ToolTemplateGenerator : IIncrementalGenerator
{
    private static readonly DiagnosticDescriptor Invalid = new("CIALLO011", "Invalid tool property template",
        "{0}: expected a DataTemplate with a unique qualified DataType and x:Class in Ciallo.GuiControl",
        "ToolPanel", DiagnosticSeverity.Error, true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var templates = context.AdditionalTextsProvider
            .Where(file => file.Path.EndsWith(".ToolProperties.axaml", StringComparison.OrdinalIgnoreCase))
            .Select((file, token) =>
            {
                XName? target = null;
                string? name = null;
                try
                {
                    var root = XElement.Parse(file.GetText(token)!.ToString());
                    var type = ((string?)root.Attribute("DataType"))?.Split(':');
                    if (root.Name.LocalName == "DataTemplate" && type?.Length == 2 &&
                        type[0].Length > 0 && type[1].Length > 0)
                        target = root.GetNamespaceOfPrefix(type[0])?.GetName(type[1]);
                    name = (string?)root.Attribute(XName.Get("Class", "http://schemas.microsoft.com/winfx/2006/xaml"));
                }
                catch (XmlException) { /* Avalonia reports malformed AXAML with line information. */ }
                return (File: Path.GetFileName(file.Path), Target: target, Class: name);
            });

        context.RegisterSourceOutput(templates.Collect(), (ctx, items) =>
        {
            const string prefix = "Ciallo.GuiControl.";
            var targets = new HashSet<XName>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            var source = new StringBuilder("""
                using Avalonia.Controls.Templates;
                using Avalonia.Markup.Xaml;
                using Avalonia.Markup.Xaml.Templates;
                namespace Ciallo.GuiControl;
                internal static class ToolPropertyTemplates
                {
                    internal static void Register(DataTemplates templates)
                    {
                """).AppendLine();
            var classes = new StringBuilder();
            foreach (var item in items.OrderBy(t => t.Class, StringComparer.Ordinal))
            {
                var name = item.Class?.StartsWith(prefix, StringComparison.Ordinal) == true
                    ? item.Class.Substring(prefix.Length) : null;
                if (name == null || !SyntaxFacts.IsValidIdentifier(name) || !names.Add(name) ||
                    item.Target == null || !targets.Add(item.Target))
                {
                    ctx.ReportDiagnostic(Diagnostic.Create(Invalid, Location.None, item.File));
                    continue;
                }
                source.AppendLine($"        templates.Add(new {name}());");
                classes.AppendLine($$"""
                    internal sealed partial class {{name}} : DataTemplate
                    {
                        public {{name}}() => AvaloniaXamlLoader.Load(this);
                    }
                    """);
            }
            source.AppendLine("    }").AppendLine("}").Append(classes);
            ctx.AddSource("ToolPropertyTemplates.g.cs", SourceText.From(source.ToString(), Encoding.UTF8));
        });
    }
}
