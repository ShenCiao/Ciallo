using Ciallo.Tool;
using System.ComponentModel;
using Ciallo.Localization;

namespace Ciallo.GuiControl;

public enum ToolButtonId { Select, PaintStroke, PaintFill, BucketFill, Liquify, TopologyRepair }

internal sealed record ToolButton(ToolButtonId? Id, string TitleKey, string Icon, params Hotkey[] Shortcuts) : INotifyPropertyChanged
{
    internal Func<InteractionGraph, InteractionScope>? TemporaryScope { get; private init; }
    internal static ToolButton Temporary(string titleKey, Func<InteractionGraph, InteractionScope> scope) =>
        new(null, titleKey, "cog") { TemporaryScope = scope };
    public static readonly ToolButton ResizeDocument = Temporary("Resize document", graph => graph.ResizeDocumentTool);
    public string Title => Localizer.Current[TitleKey];
    public event PropertyChangedEventHandler? PropertyChanged;
    static ToolButton()
    {
        AppPreference.InputMap.Changed += Notify;
        Localizer.Current.PropertyChanged += (_, _) => Notify();
    }
    private static void Notify()
    {
        foreach (var button in All) button.PropertyChanged?.Invoke(button, new(null));
        if (AppPreference.ToolSelection.Temporary.Value is { } temp) temp.PropertyChanged?.Invoke(temp, new(null));
    }
    public string Tip => string.Join("\n", new[] { Title }.Concat(Shortcuts.Where(a => !a.Gestures.IsEmpty)
        .Select(a => Shortcuts.Length == 1 ? a.Display : $"{a.Label}: {a.Display}")));

    internal void Select(Hotkey shortcut)
    {
        var selection = AppPreference.ToolSelection;
        if (shortcut == AppHotkeys.Tools.Trim) selection.Repair.Value = RepairChoice.Trim;
        if (shortcut == AppHotkeys.Tools.GapRepair) selection.Repair.Value = RepairChoice.GapRepair;
        selection.Select(this);
    }
    public static readonly ToolButton[] All = [
        new(ToolButtonId.Select, "Selection", "cursor-default-outline", AppHotkeys.Tools.Select),
        new(ToolButtonId.PaintStroke, "Paint brush", "brush", AppHotkeys.Tools.PaintStroke),
        new(ToolButtonId.PaintFill, "Paint fill", "lasso-fill", AppHotkeys.Tools.PaintFill),
        new(ToolButtonId.BucketFill, "Bucket fill", "bucket-fill-marker", AppHotkeys.Tools.Bucket),
        new(ToolButtonId.Liquify, "Liquify", "water-drop", AppHotkeys.Tools.Liquify),
        new(ToolButtonId.TopologyRepair, "TopologyRepair", "wrench", AppHotkeys.Tools.Trim, AppHotkeys.Tools.GapRepair)];
}
