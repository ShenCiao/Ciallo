using System.Collections.Immutable;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Ciallo.Data;
using Ciallo.GuiControl;
using Ciallo.Localization;

namespace Ciallo.Widget;

internal sealed partial class PickerSwatches : UserControl
{
    private ImmutableArray<Vector4> _colors,
        _recents = [];
    internal Vector4 CurrentColor { get; set; }
    public bool ChoosingFile { get; private set; }
    private int _generation;
    private Vector4? _selected;
    private bool _visuallyReordered;
    internal event Action<Vector4>? Selected;
    public static readonly DirectProperty<PickerSwatches, ImmutableArray<Vector4>> PaletteProperty =
        AvaloniaProperty.RegisterDirect<PickerSwatches, ImmutableArray<Vector4>>(nameof(Palette), p => p.Palette,
            (p, value) => p.Palette = value, unsetValue: [], defaultBindingMode: BindingMode.TwoWay);

    public ImmutableArray<Vector4> Palette
    {
        get => _colors;
        set
        {
            SetStatus(null);
            if (SetAndRaise(PaletteProperty, ref _colors, value) || _visuallyReordered)
                RefreshPalette();
        }
    }

    public PickerSwatches()
    {
        InitializeComponent();
        Palette = [];
    }

    private void OpenOptions(object? sender, RoutedEventArgs e) => this.CreateMenu("SwatchOptions", this).Open((Button)sender!);
    private async void ImportPalette(object? sender, RoutedEventArgs e) => await ChooseProject();
    private void ClearPalette(object? sender, RoutedEventArgs e)
    {
        Edit([]);
        AppPreference.ColorPicker.SwatchesExpanded.Value = false;
    }

    internal void InvalidateOwner()
    {
        _generation++;
    }

    internal void ResetDocument()
    {
        _generation++;
        _recents = [];
        _selected = null;
        Recent.Children.Clear();
        Palette = [];
    }

    private void AddCurrentColor(object? sender, RoutedEventArgs e) => Edit(_colors.Remove(CurrentColor).Add(CurrentColor));

    private void RefreshPalette()
    {
        _visuallyReordered = false;
        Saved.Children.RemoveRange(1, Saved.Children.Count - 1);
        foreach (var c in _colors)
            Saved.Children.Add(Chip(c, true));
    }

    internal void Remember(Vector4 c, bool move = false)
    {
        if (_selected != c)
        {
            foreach (var chip in Saved.Children.Concat(Recent.Children).OfType<Button>())
                if (chip.Tag is Vector4 value) chip.Classes.Set("selected", value == c);
            _selected = c;
        }
        if (_recents.Contains(c) && !move)
            return;
        _recents = _recents.Remove(c).Insert(0, c);
        if (_recents.Length > 9)
            _recents = _recents.RemoveAt(9);
        Recent.Children.Clear();
        foreach (var color in _recents)
            Recent.Children.Add(Chip(color, false));
    }

    private void Edit(ImmutableArray<Vector4> next)
    {
        if (_colors.SequenceEqual(next))
            return;
        Palette = next;
    }

    private Button Chip(Vector4 c, bool saved)
    {
        var sample = new ColorSample();
        sample.Show(c);
        var chip = new Button
        {
            Classes = { "colorChip" },
            Content = sample,
            Tag = c,
            ClickMode = saved ? ClickMode.Press : ClickMode.Release,
        };
        chip.Classes.Set("selected", c == _selected);
        ToolTip.SetTip(chip, PickerColorMath.ToHtml(c));
        chip.Click += (_, _) =>
        {
            Selected?.Invoke(c);
            Remember(c, !saved);
        };
        if (saved)
        {
            chip.AddHandler(
                PointerPressedEvent,
                (_, e) =>
                {
                    if (e.GetCurrentPoint(chip).Properties.IsRightButtonPressed)
                    {
                        Edit(_colors.Remove(c));
                        e.Handled = true;
                    }
                },
                RoutingStrategies.Tunnel
            );
            chip.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Delete)
                {
                    var previous = Saved.Children.IndexOf(chip) - 1;
                    Edit(_colors.Remove(c));
                    Saved.Children[previous].Focus();
                    e.Handled = true;
                }
            };
            // The engine moves the visible chip, not the stored palette. Reopening resynchronizes it.
            chip.AddHandler(
                PointerReleasedEvent,
                (_, e) =>
                {
                    if (e.InitialPressMouseButton != MouseButton.Left)
                        return;
                    var p = e.GetPosition(Saved);
                    var target = Saved
                        .Children.Skip(1)
                        .FirstOrDefault(other => other.Bounds.Contains(p));
                    if (target != null && target != chip)
                    {
                        _visuallyReordered = true;
                        Saved.Children.Move(
                            Saved.Children.IndexOf(chip),
                            Saved.Children.IndexOf(target)
                        );
                    }
                },
                RoutingStrategies.Tunnel,
                true
            );
        }
        return chip;
    }

    private void SetStatus(string? message)
    {
        StatusMessage.Text = message;
        StatusMessage.IsVisible = !string.IsNullOrEmpty(message);
    }

    private async Task ChooseProject()
    {
        var provider = TopLevel.GetTopLevel(this)!.StorageProvider;
        var generation = _generation;
        ImmutableArray<Vector4> colors;
        ChoosingFile = true;
        try
        {
            using var file = (await provider.OpenFilePickerAsync(new()
            {
                Title = Localizer.Current["Import swatches from project…"],
                FileTypeFilter = [EditorShortcuts.Project],
            })).SingleOrDefault();
            if (file == null || generation != _generation) return;
            var path = file.TryGetLocalPath() ?? throw new NotSupportedException(Localizer.Current["Select a local project file."]);
            colors = await Task.Run(() => DuckDbProjectSerializer.ReadSwatches(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
            or NotSupportedException or InvalidCastException or FormatException or OverflowException or KeyNotFoundException)
        {
            Diagnostics.AppLog.Failed(error, "Swatches.Import");
            if (generation == _generation) SetStatus(error.Message);
            return;
        }
        finally { ChoosingFile = false; }
        if (generation == _generation) ImportSwatches(colors);
    }

    internal void ImportSwatches(ImmutableArray<Vector4> colors)
    {
        if (colors.IsEmpty)
        {
            SetStatus(Localizer.Current["This project has no swatches."]);
            return;
        }
        SetStatus(null);
        Edit(colors);
        AppPreference.ColorPicker.SwatchesExpanded.Value = true;
    }
}
