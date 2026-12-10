using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Ciallo.Localization;
using Ciallo.Widget;
using Newtonsoft.Json;

namespace Ciallo.GuiControl;

public partial class ShortcutSettingsWindow : EditorDialog
{
    private readonly InputMap _map;
    private static readonly FilePickerFileType Json = new("JSON") { Patterns = ["*.json"] };
    private static string T(string text) => Localizer.Current[text];
    public ShortcutSettingsWindow() : this(AppPreference.InputMap) { }
    internal ShortcutSettingsWindow(InputMap map)
    {
        _map = map;
        InitializeComponent();
        Refresh();
        _map.Changed += Refresh;
        Closed += (_, _) => _map.Changed -= Refresh;
    }
    private void Refresh()
    {
        Profiles.ItemsSource = _map.Profiles.ToArray();
        Profiles.SelectedItem = _map.Active;
        DeleteProfile.IsEnabled = Profiles.ItemCount > 1;
        ShowRows();
    }
    private void ProfileSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (Profiles.SelectedItem is string name && name != _map.Active) _map.Select(name);
    }
    private void FilterChanged(object? sender, TextChangedEventArgs e) => ShowRows();
    private void ShowRows()
    {
        Rows.Children.Clear();
        var filter = Filter.Text?.Trim() ?? "";
        string? section = null;
        foreach (var action in AppHotkeys.All)
        {
            var keys = _map[action];
            if (!action.Label.Contains(filter, StringComparison.CurrentCultureIgnoreCase) &&
                !action.Id.Contains(filter, StringComparison.OrdinalIgnoreCase) &&
                !keys.Any(k => k.ToString().Contains(filter, StringComparison.OrdinalIgnoreCase))) continue;
            var group = action.Id.Split('.')[1];
            if (group != section)
            {
                section = group;
                Rows.Children.Add(new TextBlock { Text = T(group), FontWeight = Avalonia.Media.FontWeight.SemiBold });
            }
            var bindings = new WrapPanel { Classes = { "actions" } };
            foreach (var key in keys)
            {
                var chip = new Grid { ColumnDefinitions = new("*,Auto") };
                var replace = new Button { Content = key.ToString("p", null) };
                replace.Click += async (_, _) => { if (await ShortcutDialogs.Record(this, action) is { } next) _map.Bind(action, keys.Replace(key, next)); };
                var remove = new Button { Content = "×" };
                ToolTip.SetTip(remove, T("Remove binding"));
                remove.Click += (_, _) => _map.Bind(action, keys.Remove(key));
                Grid.SetColumn(remove, 1); chip.Children.Add(replace); chip.Children.Add(remove); bindings.Children.Add(chip);
            }
            var add = new Button { Content = "+" };
            ToolTip.SetTip(add, T("Add binding"));
            add.Click += async (_, _) => { if (await ShortcutDialogs.Record(this, action) is { } next) _map.Bind(action, keys.Add(next)); };
            bindings.Children.Add(add);
            Rows.Children.Add(new PropertyRow { Header = action.Label, Content = bindings });
        }
        if (Rows.Children.Count == 0) Rows.Children.Add(new TextBlock { Text = T("No matching actions") });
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
            using var writer = new StreamWriter(stream);
            await writer.WriteAsync(JsonConvert.SerializeObject(_map.Export(), Formatting.Indented));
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
            using var reader = new StreamReader(stream);
            var profile = JsonConvert.DeserializeObject<ShortcutProfile>(await reader.ReadToEndAsync()) ?? throw new InvalidDataException(T("Invalid shortcut profile."));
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
