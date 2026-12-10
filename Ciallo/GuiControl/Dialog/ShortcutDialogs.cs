using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Ciallo.Localization;

namespace Ciallo.GuiControl;

internal static class ShortcutDialogs
{
    private static string T(string key) => Localizer.Current[key];
    private static (EditorDialog Window, StackPanel Body, WrapPanel Buttons) Dialog(string title)
    {
        var body = new StackPanel { Classes = { "dialogBody" } };
        var buttons = new WrapPanel { Classes = { "actions" }, HorizontalAlignment = HorizontalAlignment.Right };
        var window = new EditorDialog { Title = title, Width = 420, SizeToContent = SizeToContent.Height,
            CanResize = false, Content = body };
        return (window, body, buttons);
    }
    private static Button ActionButton(string text, Action click)
    {
        var button = new Button { Content = T(text) }; button.Click += (_, _) => click(); return button;
    }

    internal static void AddActions(Window window, WrapPanel buttons, Button primary, Button? secondary = null, bool destructive = false)
    {
        var cancel = ActionButton("Cancel", window.Close);
        cancel.IsCancel = true;
        cancel.IsDefault = destructive;
        primary.IsDefault = !destructive;
        if (destructive) window.Opened += (_, _) => cancel.Focus();

        bool primaryFirst = OperatingSystem.IsWindows();
        if (primaryFirst) buttons.Children.Add(primary);
        if (secondary != null) buttons.Children.Add(secondary);
        buttons.Children.Add(cancel);
        if (!primaryFirst) buttons.Children.Add(primary);
    }

    public static Task<KeyGesture?> Record(Window owner, Hotkey action)
    {
        var (w, body, buttons) = Dialog(action.Label);
        body.Children.Add(new TextBlock { Text = T("Press the new shortcut. Esc and Enter can also be assigned."), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        buttons.Children.Add(ActionButton("Cancel", w.Close)); body.Children.Add(buttons);
        KeyGesture? recorded = null;
        w.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            e.Handled = true;
            if (e.Key is Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin) return;
            recorded ??= new KeyGesture(e.Key, e.KeyModifiers);
        }, RoutingStrategies.Tunnel);
        w.AddHandler(InputElement.KeyUpEvent, (_, e) =>
        {
            e.Handled = true;
            if (recorded?.Key == e.Key) w.Close(recorded);
        }, RoutingStrategies.Tunnel);
        return w.ShowFor<KeyGesture?>(owner);
    }
    public static Task<string?> Name(Window owner, string initial)
    {
        var (w, body, buttons) = Dialog(T("Profile name"));
        var entry = new TextBox { Text = initial }; body.Children.Add(entry);
        AddActions(w, buttons, ActionButton("OK", () => w.Close(entry.Text))); body.Children.Add(buttons);
        w.Opened += (_, _) => { entry.Focus(); entry.SelectAll(); };
        return w.ShowFor<string?>(owner);
    }
    public static Task<bool> Confirm(Window owner, string question, string accept)
    {
        var (w, body, buttons) = Dialog(T(accept));
        body.Children.Add(new TextBlock { Text = question, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        AddActions(w, buttons, ActionButton(accept, () => w.Close(true)), destructive: true); body.Children.Add(buttons);
        return w.ShowFor<bool>(owner);
    }
    internal enum CloseChoice { Cancel, Discard, Save }
    internal static Task<CloseChoice> Unsaved(Window owner)
    {
        var (w, body, buttons) = Dialog(T("Save changes?"));
        body.Children.Add(new TextBlock { Text = T("Save changes?") });
        var save = ActionButton("Save", () => w.Close(CloseChoice.Save));
        AddActions(w, buttons, save, ActionButton("Discard", () => w.Close(CloseChoice.Discard)));
        w.Opened += (_, _) => save.Focus();
        body.Children.Add(buttons);
        return w.ShowFor<CloseChoice>(owner);
    }
    public static Task Message(Window owner, string message)
    {
        var (w, body, buttons) = Dialog("Ciallo");
        body.Children.Add(new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        buttons.Children.Add(ActionButton("OK", w.Close)); body.Children.Add(buttons);
        return w.ShowFor(owner);
    }
}
