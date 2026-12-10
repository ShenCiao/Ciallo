using System.Globalization;
using Avalonia;
using Avalonia.Controls;

namespace Ciallo.Widget;

public sealed class NumberEdit : AvaloniaObject
{
    public static readonly AttachedProperty<decimal?> MinWidthSampleProperty =
        AvaloniaProperty.RegisterAttached<NumberEdit, NumericUpDown, decimal?>("MinWidthSample");
    public static readonly AttachedProperty<double> SampleTextWidthProperty =
        AvaloniaProperty.RegisterAttached<NumberEdit, NumericUpDown, double>("SampleTextWidth");

    public static decimal? GetMinWidthSample(NumericUpDown editor) => editor.GetValue(MinWidthSampleProperty);
    public static void SetMinWidthSample(NumericUpDown editor, decimal? value) => editor.SetValue(MinWidthSampleProperty, value);
    public static double GetSampleTextWidth(NumericUpDown editor) => editor.GetValue(SampleTextWidthProperty);

    static NumberEdit() => MinWidthSampleProperty.Changed.AddClassHandler<NumericUpDown>((editor, change) =>
    {
        if (change.GetNewValue<decimal?>() is not { } sample)
        {
            editor.PropertyChanged -= FormatChanged;
            editor.ClearValue(SampleTextWidthProperty);
            return;
        }
        if (change.GetOldValue<decimal?>() is null) editor.PropertyChanged += FormatChanged;
        MeasureSample(editor, sample);
    });

    private static void FormatChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (FieldTextMetrics.IsFontProperty(e.Property) || e.Property == NumericUpDown.FormatStringProperty ||
            e.Property == NumericUpDown.NumberFormatProperty || e.Property == NumericUpDown.TextConverterProperty)
        {
            var editor = (NumericUpDown)sender!;
            MeasureSample(editor, GetMinWidthSample(editor)!.Value);
        }
    }

    private static void MeasureSample(NumericUpDown editor, decimal sample)
    {
        var format = editor.FormatString;
        var text = editor.TextConverter is { } converter
            ? converter.ConvertBack(sample, typeof(string), null, CultureInfo.CurrentCulture)?.ToString() ?? ""
            : format.Contains("{0") ? string.Format(editor.NumberFormat, format, sample) : sample.ToString(format, editor.NumberFormat);
        editor.SetValue(SampleTextWidthProperty, Math.Ceiling(FieldTextMetrics.Width(editor, text)));
    }
}
