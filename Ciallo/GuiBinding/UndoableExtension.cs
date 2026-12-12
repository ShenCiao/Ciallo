using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Core;
using Avalonia.Data.Converters;
using Avalonia.Markup.Xaml;
using Avalonia.Metadata;
using Ciallo.Command;
using Ciallo.Data;
using R3;
using static Avalonia.Markup.Xaml.MarkupExtensions.CompiledBindings.PropertyInfoAccessorFactory;

[assembly: XmlnsDefinition("https://github.com/avaloniaui", "Ciallo.GuiBinding")]

namespace Ciallo.GuiBinding;

public sealed class EditScope : AvaloniaObject
{
    public static readonly AttachedProperty<CommandManager?> HistoryProperty =
        AvaloniaProperty.RegisterAttached<EditScope, Control, CommandManager?>("History", inherits: true);
    public static CommandManager? GetHistory(Control control) => control.GetValue(HistoryProperty);
    public static void SetHistory(Control control, CommandManager? value) => control.SetValue(HistoryProperty, value);
}

// {Undoable {Binding DashLength}} binds to the field so we can supply its undo-aware Value setter.
// With {Binding DashLength.Value}, Avalonia exposes no public hook to wrap the compiled path's final setter.
// In {Undoable DashLength}, the argument would be a string; the nested binding checks the path at build time.
public sealed class UndoableExtension(CompiledBinding field) : MarkupExtension
{
    public string? Label { get; set; }
    public CommitPolicy? Policy { get; set; }
    public IValueConverter? Converter { get; set; }
    public UndoPart? Part { get; set; }

    // Each use has its own source, even when multiple properties on one control use Undoable.
    private sealed class Site(Control owner, IValueConverter? converter) : StyledElement, IValueConverter
    {
        internal static readonly StyledProperty<IBindableReactiveProperty?> FieldProperty =
            AvaloniaProperty.Register<Site, IBindableReactiveProperty?>("Field", defaultBindingMode: BindingMode.OneWay);
        // An editor without a field has no target value; an existing nullable field may actually contain null.
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            GetValue(FieldProperty) is null ? AvaloniaProperty.UnsetValue :
            converter is null ? value : converter.Convert(value, targetType, parameter, culture);
        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            converter is null ? value : converter.ConvertBack(value, targetType, parameter, culture);

        internal CommandManager History() => EditScope.GetHistory(owner)
            ?? throw new InvalidOperationException("An undo binding requires EditScope.History on the editor or an ancestor.");
    }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var target = (IProvideValueTarget)serviceProvider.GetService(typeof(IProvideValueTarget))!;
        var control = (Control)target.TargetObject!;
        var site = new Site(control, Converter);
        site.Bind(StyledElement.DataContextProperty, control.GetObservable(StyledElement.DataContextProperty));
        site.Bind(Site.FieldProperty, field);

        // Avalonia follows Field -> Value, owning conversion, weak INPC subscriptions and rebinding.
        // Only the leaf setter differs from an ordinary compiled binding.
        var label = Label ?? field.Path?.ToString() ?? "Edit value";
        var path = new CompiledBindingPathBuilder().Property(Site.FieldProperty, CreateAvaloniaPropertyAccessor)
            .Property(ValueMember, (source, _) =>
            {
                source.TryGetTarget(out var p);
                var member = Part?.Member(site.History, label, Policy) ?? WholeField(p!, site, label, Policy);
                return CreateInpcPropertyAccessor(source, member);
            }, acceptsNull: true).Build();
        return new CompiledBinding(path) { Source = site, Mode = BindingMode.TwoWay, Converter = site };
    }

    private static readonly ClrPropertyInfo ValueMember = new("Value", null, null, typeof(object));

    // The compiled path yields the property object. Keep the command and Avalonia conversion typed,
    // even for an empty image field, where inspecting the current value would lose its type.
    private static IPropertyInfo WholeField(object property, Site site, string label, CommitPolicy? policy)
    {
        IPropertyInfo Member<T>() => UndoField.Member<T, T>(site.History, label, v => v, (_, v) => v, policy);
        return property switch
        {
            BindableReactiveProperty<float> => Member<float>(),
            BindableReactiveProperty<string> => Member<string>(),
            BindableReactiveProperty<Vector4> => Member<Vector4>(),
            BindableReactiveProperty<ImmutableArray<Vector2>> => Member<ImmutableArray<Vector2>>(),
            BindableReactiveProperty<ImageTexture?> => Member<ImageTexture?>(),
            BindableReactiveProperty<BrushRenderingType> => Member<BrushRenderingType>(),
            BindableReactiveProperty<BlendMode> => Member<BlendMode>(),
            _ => throw new NotSupportedException($"No undo binding for {property.GetType()}.")
        };
    }
}
