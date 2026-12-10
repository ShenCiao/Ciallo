using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;

namespace Ciallo.Widget;

/// <summary>A property editor with a text header, or a CheckBox header that gates the editor.</summary>
public class PropertyRow : HeaderedContentControl
{
    public static readonly StyledProperty<string?> DescriptionProperty =
        AvaloniaProperty.Register<PropertyRow, string?>(nameof(Description));

    public string? Description { get => GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != HeaderProperty) return;
        if (change.OldValue is CheckBox previous) previous.IsCheckedChanged -= GateChanged;
        if (Header is CheckBox current) current.IsCheckedChanged += GateChanged;
        UpdateGate();
    }

    private void GateChanged(object? sender, RoutedEventArgs args) => UpdateGate();
    private void UpdateGate() => PseudoClasses.Set(":off", Header is CheckBox { IsChecked: not true });
}
