using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Ciallo.Widget;

[TemplatePart("PART_Slider", typeof(Slider), IsRequired = true)]
[TemplatePart("PART_Number", typeof(NumericUpDown), IsRequired = true)]
public class NumberSlider : TemplatedControl
{
    public static readonly StyledProperty<string?> UnitProperty =
        AvaloniaProperty.Register<NumberSlider, string?>(nameof(Unit));
    public static readonly StyledProperty<IBrush?> TrackBrushProperty =
        AvaloniaProperty.Register<NumberSlider, IBrush?>(nameof(TrackBrush));
    public static readonly StyledProperty<double> MinimumProperty =
        AvaloniaProperty.Register<NumberSlider, double>(nameof(Minimum), 0, validate: IsSupportedNumber);
    public static readonly StyledProperty<double> MaximumProperty =
        AvaloniaProperty.Register<NumberSlider, double>(nameof(Maximum), 100, validate: IsSupportedNumber,
            coerce: (owner, value) => Math.Max(((NumberSlider)owner).Minimum, value));
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<NumberSlider, double>(nameof(Value), 0, defaultBindingMode: BindingMode.TwoWay,
            validate: IsSupportedNumber);
    public static readonly StyledProperty<double> IncrementProperty =
        AvaloniaProperty.Register<NumberSlider, double>(nameof(Increment), 1,
            validate: value => IsSupportedNumber(value) && value >= 0);
    public static readonly StyledProperty<bool> SnapInputToIncrementProperty =
        AvaloniaProperty.Register<NumberSlider, bool>(nameof(SnapInputToIncrement));
    public static readonly StyledProperty<double?> SpinIncrementProperty =
        AvaloniaProperty.Register<NumberSlider, double?>(nameof(SpinIncrement),
            validate: value => value is null || (IsSupportedNumber(value.Value) && value > 0));
    public static readonly StyledProperty<string> FormatStringProperty = NumericUpDown.FormatStringProperty.AddOwner<NumberSlider>();
    public static readonly StyledProperty<bool> IsExponentialProperty =
        AvaloniaProperty.Register<NumberSlider, bool>(nameof(IsExponential));
    public static readonly StyledProperty<double?> InputMinimumProperty =
        AvaloniaProperty.Register<NumberSlider, double?>(nameof(InputMinimum), validate: v => v is null || IsSupportedNumber(v.Value));
    public static readonly StyledProperty<double?> InputMaximumProperty =
        AvaloniaProperty.Register<NumberSlider, double?>(nameof(InputMaximum), validate: v => v is null || IsSupportedNumber(v.Value));
    public static readonly StyledProperty<bool> AllowBelowMinimumProperty =
        AvaloniaProperty.Register<NumberSlider, bool>(nameof(AllowBelowMinimum));
    public static readonly StyledProperty<bool> AllowAboveMaximumProperty =
        AvaloniaProperty.Register<NumberSlider, bool>(nameof(AllowAboveMaximum));
    public static readonly StyledProperty<bool> IsIntegerProperty =
        AvaloniaProperty.Register<NumberSlider, bool>(nameof(IsInteger));
    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<NumberSlider, bool>(nameof(IsReadOnly));

    public static readonly DirectProperty<NumberSlider, double> NumberTextWidthProperty =
        AvaloniaProperty.RegisterDirect<NumberSlider, double>(nameof(NumberTextWidth), x => x.NumberTextWidth);
    private double _numberTextWidth;
    public double NumberTextWidth => _numberTextWidth;

    private Slider? _slider;
    // The numeric editor owns the draft, not the bound document value.
    private NumericUpDown? _number;
    private string? _textBeforeBlur;
    private bool _positioningSlider;
    private bool _editingFromTrack;
    private decimal _decimalMinimum, _decimalIncrement;

    public string? Unit { get => GetValue(UnitProperty); set => SetValue(UnitProperty, value); }
    public IBrush? TrackBrush { get => GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }
    public double Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    /// <summary>Value-space step, anchored at Minimum. Zero allows continuous values.</summary>
    public double Increment { get => GetValue(IncrementProperty); set => SetValue(IncrementProperty, value); }
    public bool SnapInputToIncrement { get => GetValue(SnapInputToIncrementProperty); set => SetValue(SnapInputToIncrementProperty, value); }
    public double? SpinIncrement { get => GetValue(SpinIncrementProperty); set => SetValue(SpinIncrementProperty, value); }
    /// <summary>Unfocused display format; does not limit the precision of a typed value.</summary>
    public string FormatString { get => GetValue(FormatStringProperty); set => SetValue(FormatStringProperty, value); }
    public bool IsExponential { get => GetValue(IsExponentialProperty); set => SetValue(IsExponentialProperty, value); }
    /// <summary>Lower limit for numeric input when it differs from the start of the track.</summary>
    public double? InputMinimum { get => GetValue(InputMinimumProperty); set => SetValue(InputMinimumProperty, value); }
    /// <summary>Upper limit for numeric input when it differs from the end of the track.</summary>
    public double? InputMaximum { get => GetValue(InputMaximumProperty); set => SetValue(InputMaximumProperty, value); }
    public bool AllowBelowMinimum { get => GetValue(AllowBelowMinimumProperty); set => SetValue(AllowBelowMinimumProperty, value); }
    public bool AllowAboveMaximum { get => GetValue(AllowAboveMaximumProperty); set => SetValue(AllowAboveMaximumProperty, value); }
    public bool IsInteger { get => GetValue(IsIntegerProperty); set => SetValue(IsIntegerProperty, value); }
    public bool IsReadOnly { get => GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        if (_slider is not null)
        {
            _slider.ValueChanged -= SliderChanged;
            _slider.RemoveHandler(KeyDownEvent, SliderKeyDown);
        }
        if (_number is not null)
        {
            _number.PropertyChanged -= NumberPropertyChanged;
            _number.Spinned -= NumberSpinned;
            _number.LosingFocus -= NumberLosingFocus;
            _number.LostFocus -= NumberLostFocus;
            _number.RemoveHandler(KeyDownEvent, NumberKeyDown);
        }

        base.OnApplyTemplate(e);
        _slider = e.NameScope.Get<Slider>("PART_Slider");
        _number = e.NameScope.Get<NumericUpDown>("PART_Number");
        _slider.ValueChanged += SliderChanged;
        _slider.AddHandler(KeyDownEvent, SliderKeyDown, RoutingStrategies.Tunnel);
        _number.PropertyChanged += NumberPropertyChanged;
        _number.Spinned += NumberSpinned;
        _number.LosingFocus += NumberLosingFocus;
        _number.LostFocus += NumberLostFocus;
        _number.AddHandler(KeyDownEvent, NumberKeyDown, RoutingStrategies.Tunnel);
        ConfigureEditors();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == MinimumProperty)
            CoerceValue(MaximumProperty);
        if (_slider is null) return; // The template has not been applied yet.
        if (change.Property == ValueProperty && _editingFromTrack)
            CancelTextEdit(); // Keep the pointer position, not the position of the rounded value.
        else if (change.Property == ValueProperty || change.Property == DataContextProperty)
            SyncValue();
        else if (change.Property == MinimumProperty || change.Property == MaximumProperty ||
            change.Property == IsIntegerProperty || change.Property == IsExponentialProperty || change.Property == IsReadOnlyProperty ||
            change.Property == IncrementProperty || change.Property == SpinIncrementProperty ||
            change.Property == FormatStringProperty)
            ConfigureEditors();
    }

    private static bool IsSupportedNumber(double value) =>
        double.IsFinite(value) && Math.Abs(value) < (double)decimal.MaxValue;

    // Keep the round-trip decimal spelling (e.g. 0.05), not the exact binary fraction.
    private static decimal AsDecimal(double value)
    {
        Span<char> text = stackalloc char[32]; // Enough for 17 digits, sign, decimal point and exponent.
        value.TryFormat(text, out var length, "R", CultureInfo.InvariantCulture);
        return decimal.Parse(text[..length], NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    private double SnapToIncrement(double value)
    {
        if (_decimalIncrement == 0) return value;
        var steps = (value - Minimum) / Increment;
        // A finer step can no longer change this double.
        if (Math.Abs(steps) >= 1e15) return value;
        var nearest = SnapInputToIncrement
            ? decimal.Floor(((decimal)value - _decimalMinimum) / _decimalIncrement + 0.5m)
            : (decimal)Math.Round(steps, MidpointRounding.AwayFromZero);
        return (double)(_decimalMinimum + nearest * _decimalIncrement);
    }

    // The range constrains edits, not model updates (including binding and undo).
    private bool SetEditedValue(double value)
    {
        if (SnapInputToIncrement) value = SnapToIncrement(value);
        if (IsInteger)
            value = Math.Round(value, MidpointRounding.AwayFromZero);
        value = Math.Max(InputMinimum ?? (AllowBelowMinimum ? double.NegativeInfinity : Minimum), value);
        value = Math.Min(value, InputMaximum ?? (AllowAboveMaximum ? double.PositiveInfinity : Maximum));
        if (value == Value) return false;
        SetCurrentValue(ValueProperty, value);
        return true;
    }

    // Godot Range.exp_edit uses exponent 0 (value 1) at the left edge of a zero-based range.
    // The number field can still hold 0; both 0 and 1 put the thumb at the left edge.
    private double ExponentialStart => Minimum == 0 ? 1 : Minimum;
    private bool HasExponentialTrack => IsExponential && Minimum >= 0 && Maximum > ExponentialStart;

    private double ToPosition(double value)
    {
        if (Maximum == Minimum) return 0;
        value = Math.Clamp(value, Minimum, Maximum);
        if (!HasExponentialTrack) return (value - Minimum) / (Maximum - Minimum);
        var start = Math.Log2(ExponentialStart);
        return (Math.Log2(Math.Max(value, ExponentialStart)) - start) / (Math.Log2(Maximum) - start);
    }

    private double FromPosition(double position)
    {
        if (position >= 1) return Maximum;
        if (!HasExponentialTrack) return Minimum + position * (Maximum - Minimum);
        if (position <= 0) return ExponentialStart;
        return Math.Pow(2, double.Lerp(Math.Log2(ExponentialStart), Math.Log2(Maximum), position));
    }

    private void ConfigureEditors()
    {
        _decimalMinimum = AsDecimal(Minimum);
        _decimalIncrement = AsDecimal(Increment);
        UpdateNumberFormat();
        _number!.NumberFormat = CultureInfo.CurrentCulture.NumberFormat;
        MeasureNumberText();
        _number.ParsingNumberStyle = NumberStyles.Float | NumberStyles.AllowThousands;
        _number.Increment = AsDecimal(Math.Max(SpinIncrement ?? (Increment > 0 ? Increment : 1), IsInteger ? 1 : 0));
        _slider!.IsEnabled = !IsReadOnly && Maximum > Minimum;
        SyncValue();
    }

    private void SyncValue()
    {
        PositionSlider();
        CancelTextEdit();
    }

    private void PositionSlider()
    {
        _positioningSlider = true;
        _slider!.SetCurrentValue(RangeBase.ValueProperty, ToPosition(Value));
        _positioningSlider = false;
    }

    private void NumberPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == IsKeyboardFocusWithinProperty) UpdateNumberFormat();
        else if (FieldTextMetrics.IsFontProperty(change.Property)) MeasureNumberText();
    }

    private string DisplayFormat => !string.IsNullOrEmpty(FormatString) ? FormatString :
        $"F{(IsInteger ? 0 : Increment == 0 ? 2 : _decimalIncrement.Scale)}";

    private void UpdateNumberFormat() =>
        // Edit the value itself, not its rounded caption (100.4 must be editable back to 100).
        _number!.FormatString = _number.IsKeyboardFocusWithin && !IsReadOnly ? "G" : DisplayFormat;

    private void MeasureNumberText()
    {
        // General formats omit trailing zeroes: include stepped values just inside the ends as well.
        double[] samples = [Minimum, Maximum, Math.Min(Maximum, Minimum + Increment), Math.Max(Minimum, Maximum - Increment)];
        var lines = samples.Select(v => AsDecimal(v).ToString(DisplayFormat, _number!.NumberFormat)).Distinct();
        SetAndRaise(NumberTextWidthProperty, ref _numberTextWidth,
            Math.Ceiling(FieldTextMetrics.Width(_number!, string.Join('\n', lines))));
    }

    private string ValueText => AsDecimal(Value).ToString(_number!.FormatString, _number.NumberFormat);

    internal void CancelTextEdit()
    {
        if (_number is null) return; // No editor until the template is applied.
        _number.Value = AsDecimal(Value); // Step from the full value, not its rounded display.
        _number.Text = ValueText;
    }

    private void SliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_positioningSlider || IsReadOnly) return;
        var value = FromPosition(e.NewValue);
        if (!SnapInputToIncrement && e.NewValue is > 0 and < 1)
            value = Math.Clamp(SnapToIncrement(value), Minimum, Maximum);
        _editingFromTrack = true;
        SetEditedValue(value);
        _editingFromTrack = false;
    }

    private void SliderKeyDown(object? sender, KeyEventArgs e)
    {
        if (IsReadOnly || e.KeyModifiers != KeyModifiers.None) return;
        var step = Increment > 0 ? Math.Max(Increment, IsInteger ? 1 : 0)
            : IsInteger ? 1 : (Maximum - Minimum) / 100;
        double? next = e.Key switch
        {
            Key.Left or Key.Down => Value - step,
            Key.Right or Key.Up => Value + step,
            Key.PageDown => Value - step * 10,
            Key.PageUp => Value + step * 10,
            Key.Home => Minimum,
            Key.End => Maximum,
            _ => null
        };
        if (next is null) return;
        SetEditedValue(SnapInputToIncrement ? next.Value : Math.Clamp(next.Value, Minimum, Maximum));
        e.Handled = true;
    }

    private void NumberKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _number!.Text != ValueText)
        {
            CancelTextEdit();
            e.Handled = true;
        }
    }

    // NumericUpDown reformats its text on LostFocus. Capture the actual input before that,
    // but don't commit if the focus change is cancelled.
    private void NumberLosingFocus(object? sender, FocusChangingEventArgs e) =>
        _textBeforeBlur = (e.OldFocusedElement as TextBox)?.Text;

    private void NumberLostFocus(object? sender, FocusChangedEventArgs e)
    {
        var draft = _textBeforeBlur;
        _textBeforeBlur = null;
        if (!_number!.IsKeyboardFocusWithin && e.OldFocusedElement is TextBox) CommitNumber(draft);
    }

    private void CommitNumber(string? text)
    {
        if (!IsReadOnly && IsEffectivelyVisible &&
            decimal.TryParse(text, _number!.ParsingNumberStyle, _number.NumberFormat, out var value) &&
            value != AsDecimal(Value) && IsSupportedNumber((double)value) && SetEditedValue((double)value)) return;
        CancelTextEdit();
    }

    private void NumberSpinned(object? sender, SpinEventArgs e)
    {
        if (!SetEditedValue((double)_number!.Value!.Value))
            CancelTextEdit();
    }
}
