using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.VisualTree;
using R3;
using Ciallo.UserData;

namespace Ciallo.Widget;

public sealed partial class ColorPicker : UserControl
{
    private readonly PickerEditSession _state = new();
    private ChannelMode _mode;
    private static ColorPickerPreferences Settings => AppPreference.ColorPicker;
    private IDisposable? _displayChanges;
    private readonly PickerChannel[] _rows;
    private readonly (ChannelMode, Vector3)?[] _gradientKeys = new (ChannelMode, Vector3)?[3];

    private string _shownHex = "";
    private bool _refreshing;
    private Vector4? _opening;
    private bool _openingEnabled;
    private Vector4? _gestureOrigin;
    private bool _sampling;
    private int _generation;
    internal bool ModalOperation => _sampling || Swatches.ChoosingFile;

    internal void InvalidateOwner()
    {
        _generation++;
        Swatches.InvalidateOwner();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _displayChanges = Disposable.Combine(
            Settings.Mode.Subscribe(SelectMode),
            Settings.Shape.Subscribe(_ => Refresh()),
            Settings.ColorizedSliders.Skip(1).Subscribe(_ => Refresh()));
    }

    private void SelectMode(ChannelMode mode) =>
        Modes.SelectedItem = Modes.Items.Cast<TabStripItem>().Single(item => (ChannelMode)item.Tag! == mode);

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _displayChanges!.Dispose();
        InvalidateOwner();
        base.OnDetachedFromVisualTree(e);
    }

    public static readonly StyledProperty<Vector4> ColorProperty = AvaloniaProperty.Register<ColorPicker, Vector4>(
        nameof(Color), Vector4.One, defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<bool> EditAlphaProperty = AvaloniaProperty.Register<ColorPicker, bool>(nameof(EditAlpha), true);

    public Vector4 Color { get => GetValue(ColorProperty); set => SetValue(ColorProperty, value); }
    public bool EditAlpha { get => GetValue(EditAlphaProperty); set => SetValue(EditAlphaProperty, value); }
    public bool Deferred { get; set; }
    internal Vector4 Working => _state.Color;
    public event Action<Vector4>? Edited;

    public ColorPicker()
    {
        InitializeComponent();
        _rows = [Channel0, Channel1, Channel2, AlphaChannel];
        foreach (var part in new[] { ColorPlane, ColorStrip })
        {
            part.Model = _state;
            part.Started += StartGesture;
            part.Canceled += CancelGesture;
            part.Edited += Gesture;
        }
        DropperButton.IsVisible = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() || OperatingSystem.IsLinux();
        SelectMode(Settings.Mode.Value);
        Modes.SelectionChanged += (_, _) =>
        {
            ConfigureChannels();
            Settings.Mode.Value = _mode;
        };
        for (int i = 0; i < _rows.Length; i++) WireChannel(_rows[i], i);
        ColorText.LostFocus += (_, _) => SubmitText();
        Swatches.Selected += SelectColor;
        ConfigureChannels();
    }

    private async void CopyText(object? sender, RoutedEventArgs e) =>
        await TopLevel.GetTopLevel(this)!.Clipboard!.SetTextAsync(ColorText.Text);

    private async void SampleScreen(object? sender, RoutedEventArgs e)
    {
        var generation = _generation;
        _sampling = true;
        try
        {
            SampleError.IsVisible = false;
            var result = await ScreenColorSampler.Pick(this, c => CurrentSample.Show(c));
            if (generation == _generation && result is { } c)
            {
                SelectColor(c);
                Swatches.Remember(Working, move: true);
            }
            else
                Refresh();
        }
        catch (Exception error)
            when (error
                    is IOException
                        or Tmds.DBus.Protocol.DBusExceptionBase
                        or System.ComponentModel.Win32Exception
            )
        {
            Diagnostics.AppLog.Failed(error, "ScreenColor.Sample");
            SampleError.Text = error.Message;
            SampleError.IsVisible = true;
            Refresh();
        }
        finally
        {
            _sampling = false;
        }
    }

    public bool CanRestoreOriginal => _opening.HasValue;

    private void OpenDisplaySettings(object? sender, RoutedEventArgs e)
    {
        var menu = this.CreateMenu("DisplaySettingsMenu", this);
        foreach (var item in menu.Items.OfType<MenuItem>())
            if (item.Tag is PickerShape shape) item.IsChecked = Settings.Shape.Value == shape;
        menu.Open(SettingsButton);
    }

    private void ChooseShape(object? sender, RoutedEventArgs e)
    {
        Settings.Shape.Value = (PickerShape)((MenuItem)sender!).Tag!;
        Settings.ShowPickerArea.Value = true;
    }
    private void TogglePickerArea(object? sender, RoutedEventArgs e) => Settings.ShowPickerArea.Value = !Settings.ShowPickerArea.Value;
    private void ToggleChannels(object? sender, RoutedEventArgs e) => Settings.ShowChannels.Value = !Settings.ShowChannels.Value;
    private void ToggleSwatches(object? sender, RoutedEventArgs e) => Settings.ShowSwatchesAndRecents.Value = !Settings.ShowSwatchesAndRecents.Value;
    private void RestoreOpeningColor(object? sender, RoutedEventArgs e) => RestoreOriginal();

    private void ConfigureChannels()
    {
        _refreshing = true;
        var mode = _mode = (ChannelMode)((TabStripItem)Modes.SelectedItem!).Tag!;
        RgbMode.Content = EditAlpha ? "RGBA" : "RGB";
        var labels = mode switch { ChannelMode.HSV => "HSVA", ChannelMode.OKHSL => "HSLA", _ => "RGBA" };
        for (int i = 0; i < _rows.Length; i++)
        {
            var row = _rows[i];
            row.Label.Text = labels[i].ToString();
            row.Slider.Maximum = Max(i);
            row.Slider.Increment = mode == ChannelMode.Linear ? .001 : 1;
            row.Slider.SpinIncrement = mode == ChannelMode.Linear ? .01 : null;
            row.Slider.InputMaximum = i < 3 && mode is ChannelMode.RGB or ChannelMode.Linear ? double.PositiveInfinity : null;
            row.Slider.Unit = mode is ChannelMode.HSV or ChannelMode.OKHSL && i < 3 ? (i == 0 ? "°" : "%") : null;
            row.Slider.CancelTextEdit();
        }
        Refresh();
    }

    private void WireChannel(PickerChannel row, int i)
    {
        var slider = row.Slider;
        bool dragging = false;
        slider.AddHandler(
            PointerPressedEvent,
            (_, e) =>
            {
                dragging = e.GetCurrentPoint(slider).Properties.IsLeftButtonPressed &&
                    e.Source is Visual hit && hit.FindAncestorOfType<Slider>(includeSelf: true) is not null;
                if (dragging)
                    StartGesture();
            },
            RoutingStrategies.Tunnel
        );
        slider.AddHandler(
            PointerReleasedEvent,
            (_, _) =>
            {
                if (dragging)
                {
                    dragging = false;
                    Gesture(true);
                }
            },
            RoutingStrategies.Tunnel,
            true
        );
        slider.PointerCaptureLost += (_, _) =>
        {
            if (dragging)
            {
                dragging = false;
                CancelGesture();
            }
        };
        slider.PropertyChanged += (_, e) =>
        {
            if (!_refreshing && e.Property == NumberSlider.ValueProperty)
            {
                EditChannel(i, (float)slider.Value);
                Gesture(!dragging);
            }
        };
    }

    internal void Begin(Vector4 color)
    {
        _opening = color;
        _openingEnabled = ColorEnabled.IsChecked == true;
        SetCurrentValue(ColorProperty, color);
        Synchronize(color);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ColorProperty) Synchronize(Color);
        else if (change.Property == EditAlphaProperty) ConfigureChannels();
    }

    private void Synchronize(Vector4 color)
    {
        if (color == Working) return;
        _gestureOrigin = null;
        _state.SetColor(color);
        Refresh();
    }

    internal void FocusText()
    {
        ColorText.Focus();
        ColorText.SelectAll();
    }

    internal void RestoreOriginal()
    {
        if (_openingEnabled) SelectColor(_opening!.Value);
        else ColorEnabled.IsChecked = false;
    }

    private void Publish()
    {
        var next = Working;
        SetCurrentValue(ColorProperty, next);
        Edited?.Invoke(next);
    }

    private void StartGesture() => _gestureOrigin = Working;

    private void CancelGesture()
    {
        if (Deferred && _gestureOrigin is { } old)
        {
            _state.SetColor(old);
            Refresh();
        }
        _gestureOrigin = null;
    }

    private void Gesture(bool complete)
    {
        if (complete)
            _gestureOrigin = null;
        Refresh();
        if (!Deferred || complete)
            Publish();
        if (complete)
            Swatches.Remember(Working);
    }

    private void SelectColor(Vector4 c)
    {
        var next = EditAlpha ? c : c.WithAlpha(Working.W);
        if (next != Working)
            _state.SetColor(next);
        Refresh();
        Publish();
    }

    private void SubmitText()
    {
        if (ColorText.Text == _shownHex)
            return;
        if (PickerColorMath.ParseHtmlOrExpression(ColorText.Text, Working.W) is { } c)
        {
            SelectColor(c);
            Swatches.Remember(Working);
        }
        else
            Refresh();
    }

    private float Max(int i) => _mode switch
    {
        ChannelMode.Linear => 1,
        ChannelMode.RGB => 255,
        _ => i == 0 ? 359 : i == 3 ? 255 : 100,
    };

    private void EditChannel(int i, float n)
    {
        if (i == 3)
        {
            _state.SetAlpha(Math.Clamp(n / Max(i), 0, 1));
            return;
        }
        if (_mode is ChannelMode.HSV or ChannelMode.OKHSL)
        {
            bool ok = _mode == ChannelMode.OKHSL;
            var v = ok ? _state.Hsl : _state.Hsv;
            v[i] = i == 0 ? n : n / 100;
            _state.SetCylinder(ok, v);
            return;
        }
        var color = Working;
        color[i] = Math.Max(0, _mode == ChannelMode.Linear ? ColorExtensions.Encode(n) : n / 255);
        _state.SetColor(color);
    }

    private void UpdateGradient(int channel)
    {
        var slider = _rows[channel].Slider;
        if (!Settings.ColorizedSliders.Value)
        {
            slider.TrackBrush = null;
            return;
        }
        if (channel == 3)
        {
            var opaque = PickerColorMath.ToAvalonia(Working.WithAlpha(1));
            if (slider.TrackBrush is ILinearGradientBrush ramp && ramp.GradientStops[^1].Color == opaque) return;
            slider.TrackBrush = ChannelGradient([new(0, PickerColorMath.ToAvalonia(Working.WithAlpha(0))), new(1, opaque)]);
            return;
        }
        var rgb = new Vector3(Working.X, Working.Y, Working.Z);
        var axes = _mode switch { ChannelMode.HSV => _state.Hsv, ChannelMode.OKHSL => _state.Hsl, _ => rgb };
        axes[channel] = 0; // This axis varies across the track, not with the slider thumb.
        var key = (_mode, axes);
        if (slider.TrackBrush is not null && _gradientKeys[channel] == key) return;
        _gradientKeys[channel] = key;
        var stops = new ImmutableGradientStop[13];
        for (int step = 0; step <= 12; step++)
        {
            var t = step / 12f;
            var c = Working.WithAlpha(1);
            if (_mode is ChannelMode.HSV or ChannelMode.OKHSL)
            {
                var ok = _mode == ChannelMode.OKHSL;
                var v = ok ? _state.Hsl : _state.Hsv;
                v[channel] = channel == 0 ? t * 360 : t;
                c = PickerEditSession.CylinderColor(ok, v);
            }
            else
                c[channel] = _mode == ChannelMode.Linear ? ColorExtensions.Encode(t) : t;
            stops[step] = new(t, PickerColorMath.ToAvalonia(c));
        }
        slider.TrackBrush = ChannelGradient(stops);
    }

    private static ImmutableLinearGradientBrush ChannelGradient(ImmutableGradientStop[] stops) =>
        new(stops, startPoint: new(0, 0, RelativeUnit.Relative), endPoint: new(1, 0, RelativeUnit.Relative));

    private void Refresh()
    {
        _refreshing = true;
        ColorPlane.Synchronize(Settings.Shape.Value);
        ColorStrip.Synchronize(Settings.Shape.Value);
        ColorStrip.IsVisible = ColorPlane.Shape != PickerShape.Wheel;
        Swatches.CurrentColor = Working;
        CurrentSample.Show(Working);
        var c = _mode == ChannelMode.Linear ? Working.SrgbToLinear() : Working;
        var cylinder = _mode == ChannelMode.OKHSL ? _state.Hsl : _state.Hsv;
        for (int i = 0; i < _rows.Length; i++)
        {
            var row = _rows[i];
            float value =
                i == 3 ? c.W * Max(3)
                : _mode is ChannelMode.HSV or ChannelMode.OKHSL ? cylinder[i] * (i == 0 ? 1 : 100)
                : c[i] * Max(i);
            // The decimal input cannot display arbitrarily large HDR channels. Limit the projection, not the color.
            var maximum = Math.Min(row.Slider.InputMaximum ?? row.Slider.Maximum, Math.BitDecrement((double)decimal.MaxValue));
            row.Slider.Value = Math.Clamp((double)value, 0, maximum);
            UpdateGradient(i);
        }
        var v = Working;
        bool hex = v.X is >= 0 and <= 1 && v.Y is >= 0 and <= 1 && v.Z is >= 0 and <= 1;
        FormatLabel.Text = hex ? "#" : "Expr";
        _shownHex = hex
            ? PickerColorMath.HexRgb(v)
            : "Color(" + PickerColorMath.Number(v) + ")";
        ColorText.Text = _shownHex;
        _refreshing = false;
    }
}
