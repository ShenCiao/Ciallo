using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Editor;
using Ciallo.GuiControl;
using Ciallo.Input;
using Ciallo.Tool;
using Ciallo.UserData;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class ShortcutTests
{
    [Fact]
    public void ReleaseBelongsToThePressEvenIfModifiersAndBindingsHaveChanged()
    {
        var map = new InputMap(); var keyboard = new ShortcutKeyboard(map);
        var undo = AppHotkeys.Edit.Undo;
        map.Bind(undo, [new(Key.Z, KeyModifiers.Control)]);
        var down = KeyEvent(Key.Z, true, KeyModifiers.Control);
        Assert.True(keyboard.Read(down).Pressed(undo));
        Assert.True(keyboard.Read(down).Pressed(undo)); // The same routed event reaches multiple consumers.
        Assert.True(keyboard.IsDown(undo));
        Assert.False(keyboard.Read(KeyEvent(Key.Z, true, KeyModifiers.Control)).Pressed(undo));
        map.Bind(undo, [new(Key.F8)]);
        Assert.True(keyboard.Read(KeyEvent(Key.Z, false)).Released(undo));
        Assert.False(keyboard.IsDown(undo));
        Assert.True(keyboard.Read(KeyEvent(Key.F8, true)).Pressed(undo));
        keyboard.Clear();
        Assert.False(keyboard.IsDown(undo));
    }

    [Fact]
    public void SavedProfilesPreserveAlternatesAndIntentionallyUnboundActions()
    {
        using var prefs = new Preference();
        prefs.InputMap.Duplicate("Tablet");
        prefs.InputMap.Bind(AppHotkeys.Edit.Undo, [new(Key.F8), new(Key.OemPlus, KeyModifiers.Shift)]);
        prefs.InputMap.Bind(AppHotkeys.Edit.Redo, []);
        using var restored = new Preference();
        restored.PopulateFromJson(Encoding.UTF8.GetString(prefs.Encode()));
        var map = restored.InputMap;
        Assert.Equal("Tablet", map.Active);
        Assert.Equal([new KeyGesture(Key.F8), new KeyGesture(Key.OemPlus, KeyModifiers.Shift)], map[AppHotkeys.Edit.Undo]);
        Assert.Empty(map[AppHotkeys.Edit.Redo]);
        map.Select("Default");
        Assert.Equal(AppHotkeys.Edit.Redo.Defaults, map[AppHotkeys.Edit.Redo]);
        Assert.Contains(AppHotkeys.File.SaveAs, map.Match(KeyEvent(Key.S, true, AppHotkeys.File.SaveAs.Defaults[0].KeyModifiers)));
        Assert.DoesNotContain(AppHotkeys.File.Save, map.Match(KeyEvent(Key.S, true, AppHotkeys.File.SaveAs.Defaults[0].KeyModifiers)));
    }

    [AvaloniaFact]
    public void FloatingPanelRoutesToActiveToolBeforeDocumentButDoesNotStealFromText()
    {
        var prefs = Global.AppPreference; var map = prefs.InputMap; var saved = map.Snapshot();
        var previousTool = prefs.ToolSelection.Selected.Value;
        prefs.ToolSelection.Selected.Value = ToolButtonId.PaintStroke;
        var doc = AppDocumentManager.Create("Shortcuts");
        var history = doc.Get<CommandManager>();
        var frame = doc.Get<SelectionManager>().CurrentFrame;
        var original = frame.Value;
        CommandBuffer.Begin(doc, "Set frame").Set(frame, original + 1).Commit();
        var main = new MainWindow();
        Window? floating = null;
        var brush = InteractionManager.States.PaintStrokeTool; bool snap = brush.SnapEnabled.Value;
        try
        {
            main.Show(); Dispatcher.UIThread.RunJobs();
            main.DockHost.Factory!.FloatDockable(main.DockHost.Tool("Layers"));
            Dispatcher.UIThread.RunJobs();
            var panel = Assert.IsType<LayerPanel>(((ContentControl)main.DockHost.Tool("Layers").Content!).Content);
            floating = Assert.IsType<ScaledHostWindow>(TopLevel.GetTopLevel(panel));
            var target = panel.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled);
            var text = new TextBox(); var scratch = new Window { Content = text };
            EditorShortcuts.Attach(scratch, main);
            scratch.Show();
            Assert.Same(brush, InteractionManager.CurrentTool);
            map.Bind(AppHotkeys.Edit.Undo, [new(Key.F8)]);
            map.Bind(AppHotkeys.Edit.Copy, [new(Key.F8)]); // Inactive tool must not shadow the brush.
            map.Bind(AppHotkeys.Brush.Snapping, [new(Key.F8)]);
            try { Tap(text, Key.F8); } finally { scratch.Close(); }
            Assert.Equal(snap, brush.SnapEnabled.Value); Assert.Equal(original + 1, frame.Value);
            Tap(target, Key.F8);
            Assert.Equal(!snap, brush.SnapEnabled.Value); Assert.Equal(original + 1, frame.Value);
            map.Bind(AppHotkeys.Brush.Snapping, []);
            Tap(target, Key.F8);
            Assert.Equal(original, frame.Value); // No matching active tool action; document fallback now wins.
            var edit = ((NativeMenuItem)NativeMenu.GetMenu(main)!.Items[1]).Menu!;
            var undo = (NativeMenuItem)edit.Items[0]; var redo = (NativeMenuItem)edit.Items[1];
            Assert.False(undo.IsEnabled); Assert.True(redo.IsEnabled);
            map.Bind(AppHotkeys.Edit.Redo, [new(Key.F8)]);
            Tap(target, Key.F8); // Disabled Undo must not block Redo on the same gesture.
            Assert.Equal(original + 1, frame.Value);
            Assert.True(undo.IsEnabled); Assert.False(redo.IsEnabled);
        }
        finally
        {
            floating?.Close(); AppDocumentManager.Close(); main.Close(); map.Restore(saved);
            prefs.ToolSelection.Selected.Value = previousTool; brush.SnapEnabled.Value = snap;
        }
    }

    private static void Tap(Control control, Key key)
    {
        control.Focus(); control.RaiseEvent(KeyEvent(key, true)); control.RaiseEvent(KeyEvent(key, false));
    }
    private static KeyEventArgs KeyEvent(Key key, bool down, KeyModifiers modifiers = KeyModifiers.None) =>
        new() { Key = key, KeyModifiers = modifiers, RoutedEvent = down ? InputElement.KeyDownEvent : InputElement.KeyUpEvent };
}
