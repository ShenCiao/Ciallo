using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Avalonia.Controls;
using Ciallo.Geometry;
using Ciallo.GuiControl;
using Ciallo.Tool;
using ObservableCollections;
using R3;

namespace Ciallo.Data;

public sealed class Preference : IDisposable
{
    public const double MinimumUIScale = 0.1;
    public static readonly ImmutableArray<string> SupportedLanguages =
        ["en", "fr", "de", "ja", "ko", "zh-CN", "zh-TW"];

    public BindableReactiveProperty<float> MouseWheelZoomFactor { get; } = new(0.1f);
    public BindableReactiveProperty<float> MouseWheelRotateFactor { get; } = new(MathF.PI / 36);

    internal InputMap InputMap { get; } = new();
    public ToolSelection ToolSelection { get; } = new();
    internal ToolPreferences Tools { get; } = new();
    internal ColorPickerPreferences ColorPicker { get; } = new();
    internal MainWindowSettings MainWindow { get; } = new();
    public double TimelineTrackHeaderFraction { get; set; } = 1d / 3;
    public BindableReactiveProperty<string> Language { get; } = new("en");
    public BindableReactiveProperty<double> UIScale { get; } = new(1);
    public ObservableList<string> RecentFiles { get; } = [];
    internal void RememberProject(string path)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        for (int i = RecentFiles.Count - 1; i >= 0; i--)
            if (string.Equals(RecentFiles[i], path, comparison)) RecentFiles.RemoveAt(i);
        RecentFiles.Insert(0, path);
    }

    public BindableReactiveProperty<int> CommandHistoryLimit { get; } = new(50);
    public BindableReactiveProperty<TimeSpan> RecoverySnapshotInterval { get; } = new(TimeSpan.FromMinutes(5));
    public BindableReactiveProperty<int> RecoverySnapshotLimitPerDocument { get; } = new(24);
    public BindableReactiveProperty<int> RecoverySnapshotAccountFileLimit { get; } = new(256);
    public BindableReactiveProperty<long> RecoverySnapshotAccountByteLimit { get; } = new(2L * 1024 * 1024 * 1024);
    public float StrokeWireframeRadius { get; set; } = 2;
    public float StrokeDotRadius { get; set; } = 12;
    public BindableReactiveProperty<ImmutableArray<Vector2>> PenPressureRemapCurve { get; } = new(MappingCurveFactory.Linear());

    public bool TryLoad(string? path = null)
    {
        path ??= AppPaths.PreferenceFile;
        try
        {
            if (!File.Exists(path)) return false;
            PopulateFromJson(File.ReadAllText(path));
            return true;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or FormatException or OverflowException)
        {
            Serilog.Log.Error(error, "PreferencesLoadFailed");
            return false;
        }
    }

    public void PopulateFromJson(string content)
    {
        var settings = JsonSerializer.Deserialize(content, AppJson.Default.PreferenceSnapshot)
            ?? throw new InvalidDataException("Expected preferences.");
        // Validate the merged values before notifying any live tool or UI subscriber.
        using var candidate = new Preference();
        PreferenceSnapshot.Capture(this).Apply(candidate);
        settings.Apply(candidate);
        candidate.Validate();
        settings.Apply(this);
    }

    public void Save(string? path = null)
    {
        Validate();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(PreferenceSnapshot.Capture(this), AppJson.Default.PreferenceSnapshot);
        UserDataFiles.WriteAtomic(path ?? AppPaths.PreferenceFile, bytes);
    }

    private void Validate()
    {
        if (!ToolSelection.IsValid || !Tools.IsValid || !SupportedLanguages.Contains(Language.Value) ||
            !double.IsFinite(UIScale.Value) || UIScale.Value is < MinimumUIScale or > 2 ||
            !MainWindow.IsValid || !ColorPicker.IsValid || TimelineTrackHeaderFraction is not (> 0 and < 1) ||
            RecentFiles.Any(string.IsNullOrWhiteSpace) || CommandHistoryLimit.Value < 0 ||
            RecoverySnapshotInterval.Value <= TimeSpan.Zero || RecoverySnapshotLimitPerDocument.Value < 1 ||
            RecoverySnapshotAccountFileLimit.Value < 1 || RecoverySnapshotAccountByteLimit.Value < 1 ||
            !float.IsFinite(StrokeWireframeRadius) || StrokeWireframeRadius < 0 ||
            !float.IsFinite(StrokeDotRadius) || StrokeDotRadius < 0 ||
            !NaturalCubicSpline.IsValidMapping(PenPressureRemapCurve.Value))
            throw new InvalidDataException("Preferences contain invalid settings.");
    }

    public static string DetectLanguage()
    {
        var culture = CultureInfo.CurrentUICulture;
        while (culture.Name.Length > 0)
        {
            if (SupportedLanguages.Contains(culture.Name)) return culture.Name;
            if (culture.Name == "zh-Hans") return "zh-CN";
            if (culture.Name == "zh-Hant") return "zh-TW";
            culture = culture.Parent;
        }
        return "en";
    }

    public void Dispose() => Disposable.Dispose(ToolSelection, Tools, ColorPicker, MouseWheelZoomFactor, MouseWheelRotateFactor, Language,
        UIScale, CommandHistoryLimit, RecoverySnapshotInterval, RecoverySnapshotLimitPerDocument,
        RecoverySnapshotAccountFileLimit, RecoverySnapshotAccountByteLimit, PenPressureRemapCurve);
}

internal sealed class MainWindowSettings
{
    public SavedWindowBounds? NormalBounds { get; set; }
    public WindowState State { get; set; }

    internal bool IsValid => Enum.IsDefined(State) && (NormalBounds == null || NormalBounds is { Width: > 0 and <= 100_000, Height: > 0 and <= 100_000 });
}

// X/Y are desktop pixels; Width/Height are the normal client size in logical units.
internal sealed record SavedWindowBounds(int X, int Y, double Width, double Height);
