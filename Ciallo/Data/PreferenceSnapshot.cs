using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Avalonia.Controls;
using Ciallo.GuiControl;
using R3;

namespace Ciallo.Data;

// Loading a partial file changes only the supplied values, never the objects that own subscriptions.
internal sealed class PreferenceSnapshot
{
    public ShortcutSettingsData? Shortcuts { get; init; }
    public SelectionSnapshot? ToolSelection { get; init; }
    public ToolSettings? Tools { get; init; }
    public PickerSnapshot? ColorPicker { get; init; }
    public WindowSnapshot? MainWindow { get; init; }
    public double? TimelineTrackHeaderFraction { get; init; }
    public string? Language { get; init; }
    public double? UIScale { get; init; }
    public string[]? RecentFiles { get; init; }
    public int? CommandHistoryLimit { get; init; }
    public TimeSpan? RecoverySnapshotInterval { get; init; }
    public int? RecoverySnapshotLimitPerDocument { get; init; }
    public int? RecoverySnapshotAccountFileLimit { get; init; }
    public long? RecoverySnapshotAccountByteLimit { get; init; }
    public float? StrokeWireframeRadius { get; init; }
    public float? StrokeDotRadius { get; init; }
    public ImmutableArray<Vector2>? PenPressureRemapCurve { get; init; }

    internal static PreferenceSnapshot Capture(Preference p) => new()
    {
        Shortcuts = p.InputMap.Snapshot(),
        ToolSelection = new(p.ToolSelection.Selected.Value, p.ToolSelection.Repair.Value, p.ToolSelection.Bucket.Value),
        Tools = p.Tools.Snapshot(),
        ColorPicker = PickerSnapshot.Capture(p.ColorPicker),
        MainWindow = new(p.MainWindow.NormalBounds, p.MainWindow.State),
        TimelineTrackHeaderFraction = p.TimelineTrackHeaderFraction,
        Language = p.Language.Value,
        UIScale = p.UIScale.Value,
        RecentFiles = p.RecentFiles.ToArray(),
        CommandHistoryLimit = p.CommandHistoryLimit.Value,
        RecoverySnapshotInterval = p.RecoverySnapshotInterval.Value,
        RecoverySnapshotLimitPerDocument = p.RecoverySnapshotLimitPerDocument.Value,
        RecoverySnapshotAccountFileLimit = p.RecoverySnapshotAccountFileLimit.Value,
        RecoverySnapshotAccountByteLimit = p.RecoverySnapshotAccountByteLimit.Value,
        StrokeWireframeRadius = p.StrokeWireframeRadius,
        StrokeDotRadius = p.StrokeDotRadius,
        PenPressureRemapCurve = p.PenPressureRemapCurve.Value,
    };

    internal void Apply(Preference p)
    {
        if (Shortcuts != null) p.InputMap.Restore(Shortcuts);
        if (ToolSelection?.Selected is { } selected) p.ToolSelection.Selected.Value = selected;
        if (ToolSelection?.Repair is { } repair) p.ToolSelection.Repair.Value = repair;
        if (ToolSelection?.Bucket is { } bucket) p.ToolSelection.Bucket.Value = bucket;
        if (Tools != null) p.Tools.Restore(Tools);
        ColorPicker?.Apply(p.ColorPicker);
        if (MainWindow != null)
        {
            p.MainWindow.NormalBounds = MainWindow.NormalBounds;
            p.MainWindow.State = MainWindow.State;
        }
        if (TimelineTrackHeaderFraction is { } fraction) p.TimelineTrackHeaderFraction = fraction;
        if (Language != null) p.Language.Value = Language;
        if (UIScale is { } scale) p.UIScale.Value = scale;
        if (RecentFiles != null)
        {
            p.RecentFiles.Clear();
            p.RecentFiles.AddRange(RecentFiles);
        }
        if (CommandHistoryLimit is { } history) p.CommandHistoryLimit.Value = history;
        if (RecoverySnapshotInterval is { } interval) p.RecoverySnapshotInterval.Value = interval;
        if (RecoverySnapshotLimitPerDocument is { } perDoc) p.RecoverySnapshotLimitPerDocument.Value = perDoc;
        if (RecoverySnapshotAccountFileLimit is { } files) p.RecoverySnapshotAccountFileLimit.Value = files;
        if (RecoverySnapshotAccountByteLimit is { } bytes) p.RecoverySnapshotAccountByteLimit.Value = bytes;
        if (StrokeWireframeRadius is { } wireframe) p.StrokeWireframeRadius = wireframe;
        if (StrokeDotRadius is { } dot) p.StrokeDotRadius = dot;
        if (PenPressureRemapCurve is { } curve) p.PenPressureRemapCurve.Value = curve;
    }
}

internal sealed record WindowSnapshot(SavedWindowBounds? NormalBounds, WindowState State);
internal sealed record SelectionSnapshot(ToolButtonId? Selected = null, RepairChoice? Repair = null, BucketOutput? Bucket = null);

internal sealed record PickerSnapshot(
    PickerShape? Shape = null,
    ChannelMode? Mode = null,
    bool? ShowPickerArea = null,
    bool? ShowChannels = null,
    bool? ShowSwatchesAndRecents = null,
    bool? ColorizedSliders = null,
    bool? SwatchesExpanded = null,
    bool? RecentsExpanded = null)
{
    internal static PickerSnapshot Capture(ColorPickerPreferences picker) => new(
        picker.Shape.Value, picker.Mode.Value, picker.ShowPickerArea.Value, picker.ShowChannels.Value,
        picker.ShowSwatchesAndRecents.Value, picker.ColorizedSliders.Value, picker.SwatchesExpanded.Value,
        picker.RecentsExpanded.Value);

    internal void Apply(ColorPickerPreferences picker)
    {
        if (Shape is { } shape) picker.Shape.Value = shape;
        if (Mode is { } mode) picker.Mode.Value = mode;
        if (ShowPickerArea is { } area) picker.ShowPickerArea.Value = area;
        if (ShowChannels is { } channels) picker.ShowChannels.Value = channels;
        if (ShowSwatchesAndRecents is { } swatches) picker.ShowSwatchesAndRecents.Value = swatches;
        if (ColorizedSliders is { } sliders) picker.ColorizedSliders.Value = sliders;
        if (SwatchesExpanded is { } expanded) picker.SwatchesExpanded.Value = expanded;
        if (RecentsExpanded is { } recents) picker.RecentsExpanded.Value = recents;
    }
}

// The graph generator knows each parameter's actual type. Keep missing values distinct from
// an explicit null (e.g. clearing the vector fill overlay color).
internal sealed class ToolSettings : Dictionary<string, Dictionary<string, JsonElement>>
{
    internal void Write<T>(string tool, string key, T value, JsonTypeInfo<T> type)
    {
        if (!TryGetValue(tool, out var fields)) this[tool] = fields = [];
        fields.Add(key, JsonSerializer.SerializeToElement(value, type));
    }

    internal void Read<T>(string tool, string key, BindableReactiveProperty<T> target, JsonTypeInfo<T> type)
    {
        if (!TryGetValue(tool, out var fields)) return;
        if (fields == null) throw new JsonException($"Expected settings for {tool}.");
        if (fields.TryGetValue(key, out var value)) target.Value = value.Deserialize(type)!;
    }
}
