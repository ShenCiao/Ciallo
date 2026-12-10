using System.ComponentModel;
using System.Globalization;
using System.Resources;

namespace Ciallo.Localization;

/// <summary>Standard .resx lookup with live indexer bindings and ResourceManager culture fallback.</summary>
public sealed class Localizer : INotifyPropertyChanged
{
    public static Localizer Current { get; } = new();
    private readonly ResourceManager _resources = new("Ciallo.Localization.Strings", typeof(Localizer).Assembly);
    public CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en");
    public string this[string key] => _resources.GetString(key, Culture) ?? key;
    public event PropertyChangedEventHandler? PropertyChanged;

    public void SetLanguage(string language)
    {
        Culture = CultureInfo.GetCultureInfo(language);
        // UI language must not silently change numeric input or file serialization conventions.
        CultureInfo.CurrentUICulture = Culture;
        CultureInfo.DefaultThreadCurrentUICulture = Culture;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
    }
}
