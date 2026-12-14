using System.Collections.Immutable;
using Avalonia.Input;

namespace Ciallo.Input;

internal sealed record ShortcutProfile(string Name, Dictionary<string, string[]> Bindings);
internal sealed record ShortcutSettingsData(string Active, ShortcutProfile[] Profiles);

internal sealed class InputMap
{
    private Dictionary<string, Dictionary<Hotkey, ImmutableArray<KeyGesture>>> _profiles = new(StringComparer.OrdinalIgnoreCase) { ["Default"] = [] };
    public string Active { get; private set; } = "Default";
    public IEnumerable<string> Profiles => _profiles.Keys;
    public event Action? Changed;
    public ImmutableArray<KeyGesture> this[Hotkey action] => _profiles[Active].GetValueOrDefault(action, action.Defaults);
    public ImmutableArray<Hotkey> Match(KeyEventArgs e) => [.. AppHotkeys.All.Where(a => this[a].Any(g => g.Matches(e)))];
    public void Bind(Hotkey action, IEnumerable<KeyGesture> gestures)
    {
        var keys = gestures.Distinct().ToImmutableArray();
        if (keys.SequenceEqual(action.Defaults)) _profiles[Active].Remove(action);
        else _profiles[Active][action] = keys;
        Changed?.Invoke();
    }
    public void Select(string name) { Active = name; Changed?.Invoke(); }
    public void Duplicate(string name) { _profiles.Add(name, new(_profiles[Active])); Select(name); }
    public void Rename(string name) { var profile = _profiles[Active]; _profiles.Remove(Active); _profiles.Add(name, profile); Select(name); }
    public void Delete() { _profiles.Remove(Active); Select(_profiles.Keys.First()); }
    public void Reset() { _profiles[Active].Clear(); Changed?.Invoke(); }
    private ShortcutProfile Export(string name) => new(name, _profiles[name].ToDictionary(p => p.Key.Id,
        p => p.Value.Select(g => g.ToString()).ToArray()));
    public ShortcutProfile Export() => Export(Active);
    private static Dictionary<Hotkey, ImmutableArray<KeyGesture>> Decode(ShortcutProfile profile)
    {
        if (profile is null || string.IsNullOrWhiteSpace(profile.Name) || profile.Bindings is null)
            throw new InvalidDataException("Invalid shortcut profile.");
        var result = new Dictionary<Hotkey, ImmutableArray<KeyGesture>>();
        foreach (var (id, values) in profile.Bindings)
        {
            var action = AppHotkeys.All.FirstOrDefault(a => a.Id == id) ?? throw new InvalidDataException($"Unknown action: {id}");
            if (values is null || values.Any(string.IsNullOrWhiteSpace)) throw new InvalidDataException($"Invalid binding for {id}");
            var gestures = values.Select(KeyGesture.Parse).Distinct().ToImmutableArray();
            if (gestures.Any(g => !Enum.IsDefined(g.Key) || g.Key == Key.None ||
                (g.KeyModifiers & ~(KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Alt | KeyModifiers.Meta)) != 0))
                throw new InvalidDataException($"Invalid key for {id}");
            result.Add(action, gestures);
        }
        return result;
    }
    public void Import(ShortcutProfile profile)
    {
        var decoded = Decode(profile);
        if (!_profiles.TryAdd(profile.Name, decoded)) throw new InvalidDataException($"Profile already exists: {profile.Name}");
        Select(profile.Name);
    }
    public ShortcutSettingsData Snapshot() => new(Active, [.. Profiles.Select(Export)]);
    public void Restore(ShortcutSettingsData data)
    {
        if (data?.Profiles is null || string.IsNullOrWhiteSpace(data.Active)) throw new InvalidDataException("Invalid shortcut settings.");
        var profiles = new Dictionary<string, Dictionary<Hotkey, ImmutableArray<KeyGesture>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in data.Profiles)
        {
            var bindings = Decode(profile);
            if (!profiles.TryAdd(profile.Name, bindings)) throw new InvalidDataException($"Duplicate profile: {profile.Name}");
        }
        if (!profiles.ContainsKey(data.Active)) throw new InvalidDataException("Missing active shortcut profile.");
        _profiles = profiles;
        Select(data.Active);
    }
}
