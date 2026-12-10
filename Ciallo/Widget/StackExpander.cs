using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Metadata;

namespace Ciallo.Widget;

/// <summary>A themed expander with reversible vertical content.</summary>
public class StackExpander : Expander
{
    public static readonly StyledProperty<Control?> TitleProperty =
        AvaloniaProperty.Register<StackExpander, Control?>(nameof(Title));
    public static readonly StyledProperty<bool> ReverseOrderProperty =
        ReversibleStackPanel.ReverseOrderProperty.AddOwner<StackExpander>();
    public static readonly StyledProperty<double> SpacingProperty =
        ReversibleStackPanel.SpacingProperty.AddOwner<StackExpander>();

    private readonly ReversibleStackPanel _content = new() { Orientation = Orientation.Vertical };

    static StackExpander() => IsExpandedProperty.OverrideDefaultValue<StackExpander>(true);

    public StackExpander()
    {
        Content = _content;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        this.Bind(HeaderProperty, CompiledBinding.Create(
            (StackExpander source) => source.Title, source: this, mode: BindingMode.OneWay));
        _content.Bind(ReversibleStackPanel.ReverseOrderProperty, CompiledBinding.Create(
            (StackExpander source) => source.ReverseOrder, source: this, mode: BindingMode.OneWay));
        _content.Bind(ReversibleStackPanel.SpacingProperty, CompiledBinding.Create(
            (StackExpander source) => source.Spacing, source: this, mode: BindingMode.OneWay));
    }

    // Inherit the framework's theme, header interaction and collapsed-content visibility.
    protected override Type StyleKeyOverride => typeof(Expander);

    [Content]
    public Controls Children => _content.Children;

    public Control? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public bool ReverseOrder { get => GetValue(ReverseOrderProperty); set => SetValue(ReverseOrderProperty, value); }
    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }
}
