using System.Collections.Immutable;
using Avalonia.Input;
using Ciallo.Localization;

namespace Ciallo.Input;

internal sealed class Hotkey(string id, string label, params KeyGesture[] defaults)
{
    public string Id { get; } = id;
    public string Label => Localizer.Current[label];
    public ImmutableArray<KeyGesture> Defaults { get; } = [.. defaults];
    public ImmutableArray<KeyGesture> Gestures => ShortcutKeyboard.Current.Bindings[this];
    public KeyGesture? MenuGesture => Gestures.FirstOrDefault();
    public string Display => string.Join(" / ", Gestures.Select(k => k.ToString("p", null)));
    public bool IsPressed => ShortcutKeyboard.Current.IsDown(this);
    public bool IsPressedBy(KeyEventArgs e, bool allowEcho = false) => ShortcutKeyboard.Current.Read(e).Pressed(this, allowEcho);
    public bool IsReleasedBy(KeyEventArgs e) => ShortcutKeyboard.Current.Read(e).Released(this);
    public override string ToString() => Id;
}

internal static class AppHotkeys
{
    private static KeyGesture Primary(Key key, KeyModifiers extra = KeyModifiers.None) =>
        new(key, (OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control) | extra);

    internal static class File
    {
        public static readonly Hotkey New = new("Global.File.NewDocument", "NewDocument", Primary(Key.N)),
            Open = new("Global.File.OpenDocument", "OpenDocument", Primary(Key.O)),
            Save = new("Global.File.Save", "Save", Primary(Key.S)),
            SaveAs = new("Global.File.SaveAs", "Save as…", Primary(Key.S, KeyModifiers.Shift));
    }
    internal static class Edit
    {
        public static readonly Hotkey Undo = new("Global.Edit.Undo", "Undo", Primary(Key.Z)),
            Redo = new("Global.Edit.Redo", "Redo", Primary(Key.Z, KeyModifiers.Shift), Primary(Key.Y)),
            Copy = new("Global.Edit.Copy", "Copy", Primary(Key.C)), Cut = new("Global.Edit.Cut", "Cut", Primary(Key.X)),
            Paste = new("Global.Edit.Paste", "Paste", Primary(Key.V)), SelectAll = new("Global.Edit.SelectAll", "Select all", Primary(Key.A)),
            Deselect = new("Global.Edit.Deselect", "DeselectShapes", Primary(Key.D)),
            Delete = new("Global.Edit.Delete", "Delete", new KeyGesture(Key.Delete), new KeyGesture(Key.Back));
    }
    internal static class Interaction
    {
        public static readonly Hotkey Cancel = new("Global.Interaction.Cancel", "Cancel", new KeyGesture(Key.Escape)),
            Confirm = new("Global.Interaction.Confirm", "Confirm", new KeyGesture(Key.Enter)),
            PanCanvas = new("Global.Interaction.PanCanvas", "Hold to pan canvas", new KeyGesture(Key.Space));
    }
    internal static class Tools
    {
        public static readonly Hotkey Select = new("Global.Tool.Selection", "Selection", new KeyGesture(Key.V)),
            PaintStroke = new("Global.Tool.PaintBrush", "Paint brush", new KeyGesture(Key.B)),
            PaintFill = new("Global.Tool.PaintFill", "Paint fill", new KeyGesture(Key.F)),
            Bucket = new("Global.Tool.BucketFill", "Bucket fill"), Liquify = new("Global.Tool.Liquify", "Liquify"),
            Trim = new("Global.Tool.Trim", "Trim"), GapRepair = new("Global.Tool.GapBridge", "GapRepair");
    }
    internal static class Brush
    {
        public static readonly Hotkey Snapping = new("Tool.PaintStroke.ToggleSnapping", "Toggle snapping", new KeyGesture(Key.S)),
            StartTaper = new("Tool.PaintStroke.ToggleStartPressureTaper", "Toggle start taper", new KeyGesture(Key.I)),
            EndTaper = new("Tool.PaintStroke.ToggleEndPressureTaper", "Toggle end taper", new KeyGesture(Key.O));
    }
    public static ImmutableArray<Hotkey> All => Catalog.Actions;
    private static class Catalog
    {
        internal static readonly ImmutableArray<Hotkey> Actions = [File.New, File.Open, File.Save, File.SaveAs, Edit.Undo, Edit.Redo, Edit.Copy,
            Edit.Cut, Edit.Paste, Edit.Delete, Edit.SelectAll, Edit.Deselect, Interaction.Cancel, Interaction.Confirm, Interaction.PanCanvas, Tools.Select, Tools.PaintStroke,
            Tools.PaintFill, Tools.Bucket, Tools.Liquify, Tools.Trim, Tools.GapRepair, Brush.Snapping, Brush.StartTaper, Brush.EndTaper];
    }
}
