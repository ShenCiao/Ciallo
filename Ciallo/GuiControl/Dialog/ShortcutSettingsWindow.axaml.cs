using System.Text.Json;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Ciallo.Data;
using Ciallo.Input;
using Ciallo.Localization;

namespace Ciallo.GuiControl;

internal sealed record ShortcutSection(string Title, ShortcutRow[] Rows);

internal sealed record ShortcutRow(Hotkey Action, ShortcutSlot[] Bindings, bool Modified)
{
    public ShortcutSlot Add { get; } = new(Action);
    public bool IsBound => Bindings.Length != 0;
    public string RestoreTip => string.Format(Localizer.Current["Restore shortcut: {0}"], Action.Defaults.IsEmpty
        ? Localizer.Current["Unbound shortcuts"]
        : string.Join(Environment.NewLine, Action.Defaults.Select(k => k.ToString("p", null))));
}

// A prompt lives in the slot being edited. No binding changes until the main key is released.
internal sealed class ShortcutSlot(Hotkey? action, KeyGesture? key = null, string? sharedBy = null) : INotifyPropertyChanged
{
    public Hotkey? Action { get; } = action;
    public KeyGesture? Key { get; } = key;
    public string? Display => Key?.ToString("p", null);
    public string Tip => sharedBy ?? Localizer.Current["ShortcutEditingHint"];
    public bool Shared => sharedBy != null;
    public ShortcutPrompt? Prompt
    {
        get;
        set { field = value; PropertyChanged?.Invoke(this, new(nameof(Prompt))); }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

internal sealed record ShortcutPrompt(KeyGesture? Gesture = null, string? Warning = null, bool CanShare = false)
{
    public string Display => Gesture?.ToString("p", null) ?? Localizer.Current["Press shortcut…"];
    public bool HasWarning => Warning != null;
}

public partial class ShortcutSettingsWindow : EditorDialog
{
    private readonly InputMap _map;
    private readonly ShortcutSlot _search = new(null);
    private ShortcutSlot? _recording;
    private KeyGesture? _exactSearch;
    private ILookup<KeyGesture, Hotkey> _byKey = null!;
    private ShortcutRow[] _rows = [];
    private static readonly FilePickerFileType Json = new("JSON") { Patterns = ["*.json"] };
    private static string T(string text) => Localizer.Current[text];

    public ShortcutSettingsWindow() : this(AppPreference.InputMap) { }
    internal ShortcutSettingsWindow(InputMap map)
    {
        _map = map;
        InitializeComponent();
        SearchArea.DataContext = _search;
        Refresh();
        Filter.TextChanged += (_, _) => FilterChanged();
        Scope.SelectionChanged += (_, _) => FilterChanged();
        AddHandler(KeyDownEvent, CaptureDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, CaptureUp, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, DismissOutside, RoutingStrategies.Tunnel);
        Deactivated += (_, _) => StopRecording();
        _map.Changed += Refresh;
        Closed += (_, _) => _map.Changed -= Refresh;
    }

    private void Refresh()
    {
        StopRecording();
        if (!Profiles.Items.Cast<string>().SequenceEqual(_map.Profiles))
            Profiles.ItemsSource = _map.Profiles.ToArray();
        Profiles.SelectedItem = _map.Active;
        DeleteProfile.IsEnabled = Profiles.ItemCount > 1;
        _byKey = AppHotkeys.All.SelectMany(action => _map[action].Select(key => (key, action)))
            .ToLookup(pair => pair.key, pair => pair.action);
        _rows = AppHotkeys.All.Select(action => new ShortcutRow(action,
            [.. _map[action].Select(key => new ShortcutSlot(action, key, SharedBy(action, key)))],
            !_map[action].SequenceEqual(action.Defaults))).ToArray();
        ShowRows();
    }

    private string? SharedBy(Hotkey action, KeyGesture key)
    {
        var others = _byKey[key].Where(other => other != action).Select(other => other.Label).ToArray();
        return others.Length == 0 ? null : string.Format(T("Also used by: {0}"), string.Join(", ", others));
    }

    private void ProfileSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (Profiles.SelectedItem is string name && name != _map.Active) _map.Select(name);
    }

    private void ClearSearch(object? sender, RoutedEventArgs e)
    {
        Filter.Text = string.Empty;
        Filter.Focus();
    }

    private void FilterChanged()
    {
        if (_exactSearch?.ToString("p", null) != Filter.Text) _exactSearch = null;
        ShowRows();
        ListViewport.Offset = default;
    }

    private void ShowRows()
    {
        string text = Filter.Text?.Trim() ?? "";
        string keys = text.Replace(" ", "");
        bool Matches(ShortcutRow row)
        {
            if (_exactSearch != null) return row.Bindings.Any(b => _exactSearch.Equals(b.Key));
            return row.Action.Label.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || row.Action.Id.Contains(text, StringComparison.OrdinalIgnoreCase)
                || row.Bindings.Any(b => b.Display!.Replace(" ", "").Contains(keys, StringComparison.OrdinalIgnoreCase)
                    || b.Key!.ToString().Contains(keys, StringComparison.OrdinalIgnoreCase));
        }
        bool InScope(ShortcutRow row) => Scope.SelectedIndex switch
        {
            1 => row.Modified,
            2 => !row.IsBound,
            3 => row.Bindings.Any(b => b.Shared),
            _ => true
        };
        Sections.ItemsSource = _rows.Where(InScope).Where(Matches).GroupBy(row => row.Action.Id.Split('.')[1])
            .Select(group => new ShortcutSection(T(group.Key), group.ToArray())).ToArray();
    }

    private void Record(object? sender, RoutedEventArgs e) => StartRecording((ShortcutSlot)((Button)sender!).DataContext!);
    private void AddBinding(object? sender, RoutedEventArgs e) => StartRecording(((ShortcutRow)((Button)sender!).DataContext!).Add);
    private void RecordAgain(object? sender, RoutedEventArgs e) => StartRecording(_recording!);
    private void CancelRecording(object? sender, RoutedEventArgs e) => StopRecording();
    private void UseAnyway(object? sender, RoutedEventArgs e) => Apply(_recording!, _recording!.Prompt!.Gesture!);

    private void StartRecording(ShortcutSlot slot)
    {
        StopRecording();
        _recording = slot;
        slot.Prompt = new();
    }

    private void StopRecording()
    {
        if (_recording == null) return;
        _recording.Prompt = null;
        _recording = null;
    }

    private void PromptLoaded(object? sender, RoutedEventArgs e) => ((Control)sender!).Focus();
    private void PromptResized(object? sender, SizeChangedEventArgs e) => ((Control)sender!).BringIntoView();

    private void DismissOutside(object? sender, PointerPressedEventArgs e)
    {
        if (_recording?.Prompt is not { } prompt) return;
        var path = ((Visual)e.Source!).GetSelfAndVisualAncestors().OfType<Control>();
        if (!path.Any(c => ReferenceEquals(c.DataContext, prompt))) StopRecording();
    }

    private void CaptureDown(object? sender, KeyEventArgs e)
    {
        if (_recording?.Prompt is not { } prompt) return;
        if (prompt.HasWarning)
        {
            if (e.Key != Key.Escape) return;
            StopRecording();
            e.Handled = true;
            return;
        }
        e.Handled = true;
        if (prompt.Gesture != null || e.Key is Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
            or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin) return;
        _recording.Prompt = new(new KeyGesture(e.Key, e.KeyModifiers));
    }

    private void CaptureUp(object? sender, KeyEventArgs e)
    {
        if (_recording?.Prompt is not { HasWarning: false } prompt) return;
        e.Handled = true;
        if (prompt.Gesture is not { } next || next.Key != e.Key) return;
        var slot = _recording;
        if (slot == _search)
        {
            StopRecording();
            _exactSearch = next;
            if (Filter.Text == prompt.Display) FilterChanged();
            else Filter.Text = prompt.Display;
            Filter.Focus();
            Filter.SelectAll();
        }
        else if (next.Equals(slot.Key)) StopRecording();
        else if (_map[slot.Action!].Contains(next)) slot.Prompt = new(next, T("Already assigned here."));
        else if (SharedBy(slot.Action!, next) is { } warning) slot.Prompt = new(next, warning, CanShare: true);
        else Apply(slot, next);
    }

    private void Apply(ShortcutSlot slot, KeyGesture next)
    {
        var keys = _map[slot.Action!];
        _map.Bind(slot.Action!, slot.Key is { } old ? keys.Replace(old, next) : keys.Add(next));
    }

    private void RemoveBinding(object? sender, RoutedEventArgs e)
    {
        var slot = (ShortcutSlot)((Button)sender!).DataContext!;
        _map.Bind(slot.Action!, _map[slot.Action!].Remove(slot.Key!));
    }

    private void RestoreBinding(object? sender, RoutedEventArgs e)
    {
        var action = ((ShortcutRow)((Button)sender!).DataContext!).Action;
        _map.Bind(action, action.Defaults);
    }

    private async void Duplicate(object? sender, RoutedEventArgs e)
    {
        if (await ProfileName(_map.Active + " (2)") is { } name) _map.Duplicate(name);
    }
    private async void Rename(object? sender, RoutedEventArgs e)
    {
        if (await ProfileName(_map.Active) is { } name) _map.Rename(name);
    }
    private async Task<string?> ProfileName(string suggestion)
    {
        var name = (await ShortcutDialogs.Name(this, suggestion))?.Trim();
        if (name == null) return null;
        if (name.Length > 0 && !_map.Profiles.Contains(name, StringComparer.OrdinalIgnoreCase)) return name;
        await ShortcutDialogs.Message(this, T("Choose a nonempty, unused profile name."));
        return null;
    }
    private async void Delete(object? sender, RoutedEventArgs e)
    {
        if (await ShortcutDialogs.Confirm(this, string.Format(T("Delete profile {0}?"), _map.Active), "Delete")) _map.Delete();
    }
    private async void Reset(object? sender, RoutedEventArgs e)
    {
        if (await ShortcutDialogs.Confirm(this, T("Restore default bindings for this profile?"), "Reset")) _map.Reset();
    }
    private async void Export(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new() { FileTypeChoices = [Json], SuggestedFileName = "shortcuts.json", DefaultExtension = "json" });
        if (file == null) return;
        try
        {
            await using var stream = await file.OpenWriteAsync();
            stream.SetLength(0);
            await JsonSerializer.SerializeAsync(stream, _map.Export(), AppJson.Default.ShortcutProfile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { await ShortcutDialogs.Message(this, ex.Message); }
    }
    private async void Import(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new() { FileTypeFilter = [Json] });
        if (files.Count == 0) return;
        try
        {
            await using var stream = await files[0].OpenReadAsync();
            var profile = await JsonSerializer.DeserializeAsync(stream, AppJson.Default.ShortcutProfile)
                ?? throw new InvalidDataException(T("Invalid shortcut profile."));
            if (_map.Profiles.Contains(profile.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (await ProfileName(profile.Name + " (2)") is not { } name) return;
                profile = profile with { Name = name };
            }
            _map.Import(profile);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or FormatException or OverflowException)
        { await ShortcutDialogs.Message(this, ex.Message); }
    }
    private void Done(object? sender, RoutedEventArgs e) => Close();
}
