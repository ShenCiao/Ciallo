using Avalonia.Input;
using Ciallo.Command;
using Ciallo.Data;
using Frent;
using Serilog;

namespace Ciallo.Diagnostics;

internal static partial class AppLog
{
    // Only property coalescing means repeated samples of the same edit. Group and Latest
    // can append different operations (for example selecting a layer) to one undo entry.
    private sealed class PropertyEdit(long id, string? name, int? frame)
    {
        internal readonly long HistoryId = id;
        internal readonly string? Command = name;
        internal readonly int? Frame = frame;
        internal long Version;
        internal int Updates;
    }
    private static PropertyEdit? _edit;
    private static readonly Timer EditTimer = new(_ => FlushHistory());

    internal static void History(string action, string? command, long historyId, long version, Entity document,
        bool joined = false, CommitMode mode = CommitMode.Separate)
    {
        if (!_started) return;
        // Independent histories (for instance the brush library) have no timeline. The timer
        // only sees these copied values, never live document entities.
        int? frame = document.IsNull ? null : document.Get<SelectionManager>().CurrentFrame.Value;
        lock (Recent)
        {
            if (mode == CommitMode.Coalesce && joined && _edit is { } edit &&
                edit.HistoryId == historyId && edit.Command == command && edit.Frame == frame)
            {
                edit.Version = version;
                ++edit.Updates;
                return;
            }
            FlushHistory();
            WriteHistory(action, command, historyId, version, frame, joined, 1);
            if (mode == CommitMode.Coalesce)
            {
                _edit = new(historyId, command, frame);
                EditTimer.Change(1000, Timeout.Infinite);
            }
        }
    }

    internal static void FlushHistory()
    {
        lock (Recent)
        {
            if (_edit is { Updates: > 0 } edit)
                WriteHistory("Commit", edit.Command, edit.HistoryId, edit.Version, edit.Frame, true, edit.Updates);
            _edit = null;
        }
    }

    private static void WriteHistory(string action, string? command, long historyId, long version, int? frame, bool joined, int updates)
    {
        Log.Information("HistoryChanged {Action} {Command} {HistoryId} {Version} {Frame} {Merged} {Updates}",
            action, command, historyId, version, frame, joined, updates);
        // Unlike the local log, the clipboard report must not include arbitrary caller-supplied labels.
        var label = command switch
        {
            "Paint stroke" or "Paint fill" or "Bucket fill" or "Trim" or "Liquify" or "Transform image"
                or "Transform selection" or "Deform selection" or "Rename Layer" or "Move Layers" or "Layer Opacity"
                or "Layer Visibility" or "Select Layer" or "Select Layers" or "Import image layer" or "Set Current Frame"
                or "New Animation Cel" or "Resize document" or "Set brush color" => command,
            _ => "Edit"
        };
        Remember($"{action}: {label} (history {historyId}, version {version}, merged {joined}, updates {updates})");
    }

    private static PointerType? _input;
    internal static void Input(PointerType input)
    {
        if (!_started || input == _input) return;
        _input = input;
        Log.Information("InputChanged {Device}", input);
        Remember($"Input: {input}");
    }

    internal static void ToolChanged(string tool)
    {
        if (!_started) return;
        FlushHistory();
        Log.Information("ToolChanged {Tool}", tool);
        Remember($"Tool: {tool}");
    }

    internal static void GestureStarted(string gesture, Entity document, PointerType device)
    {
        if (!_started) return;
        FlushHistory();
        var selection = document.Get<SelectionManager>();
        var layer = selection.PrimaryLayer;
        string kind = layer.IsNull ? "None" : layer.Has<ShapeLayerSetting>() ? "Shape" :
            layer.Has<VectorFillLayerSetting>() ? "VectorFill" : layer.Has<ImageLayerSetting>() ? "Image" :
            layer.IsTrack() ? "Track" : "Folder";
        int frame = selection.CurrentFrame.Value;
        Log.Information("GestureStarted {Gesture} {HistoryId} {Device} {Frame} {LayerKind}",
            gesture, document.Get<CommandManager>().HistoryId, device, frame, kind);
        Remember($"Start {gesture} ({device}, frame {frame}, {kind})");
    }

    internal static void GestureEnded(string gesture, bool canceled, string reason)
    {
        if (!_started) return;
        Log.Information("GestureEnded {Gesture} {Canceled} {Reason}", gesture, canceled, reason);
        Remember($"{(canceled ? "Cancel" : "End")} {gesture}: {reason}");
    }
}
