using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ciallo.CommandLine;
using Ciallo.Editor;
using Ciallo.GuiControl;
using Ciallo.Input;
using Ciallo.Localization;
using Ciallo.Rendering;
using Ciallo.UserData;
using R3;

namespace Ciallo;

public partial class App : Application
{
    private readonly StartupOptions _options;

    internal static App Running => (App)Current!;
    internal ScaleTransform WindowContentTransform => (ScaleTransform)Resources[nameof(WindowContentTransform)]!;
    internal DialogPlacements DialogPlacements { get; } = new();
    internal BrushLibraryDialog BrushLibrary { get; private set; } = null!;

    static App()
    {
        // Leave the draft before the destination handles the press (e.g. Dock changes the active panel).
        // The click itself is not consumed, and clicks on the unit or spinner are still inside the field.
        InputElement.PointerPressedEvent.AddClassHandler<TopLevel>((root, e) =>
        {
            if (root.FocusManager.GetFocusedElement() is not TextBox editor || e.Source is not Visual hit ||
                TopLevel.GetTopLevel(hit) != root || TopLevel.GetTopLevel(editor) != root ||
                e.Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed) return;
            var field = EditField(editor);
            if (hit == field || field.IsVisualAncestorOf(hit)) return;
            FocusableTarget(hit.GetSelfAndVisualAncestors()).Focus(NavigationMethod.Pointer, e.KeyModifiers);
        }, RoutingStrategies.Tunnel);

        // Bubble after the field: NumericUpDown consumes an invalid Enter, and multiline editors own theirs.
        InputElement.KeyDownEvent.AddClassHandler<TopLevel>((_, e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None ||
                e.Source is not TextBox { AcceptsReturn: false, IsFocused: true } editor) return;
            if (editor.FindDescendantOfType<TextPresenter>() is { PreeditText.Length: > 0 }) return;

            // Stay in the same panel/flyout, but outside the whole spinner (which would refocus its text box).
            FocusableTarget(EditField(editor).GetVisualAncestors()).Focus();
            e.Handled = true;
        }, RoutingStrategies.Bubble);
    }

    private static Control EditField(TextBox editor) => editor.TemplatedParent is NumericUpDown number ? number : editor;

    private static InputElement FocusableTarget(IEnumerable<Visual> path) =>
        path.OfType<InputElement>().First(target => target.Focusable && target.IsEffectivelyEnabled);

    public App() : this(new()) { }
    internal App(StartupOptions options) => _options = options;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        Resources.TryGetResource("Canvas.Highlight", ActualThemeVariant, out var highlight);
        StrokeMaterial.SetHighlightColor(Widget.PickerColorMath.FromAvalonia((Color)highlight!));
        Resources["ContentControlThemeFontFamily"] = UIFonts.ForLanguage(Localizer.Current.Culture.Name);
        ShortcutKeyboard.Install(AppPreference.InputMap);
    }

    internal void SetLanguage(string language)
    {
        Resources["ContentControlThemeFontFamily"] = UIFonts.ForLanguage(language);
        Localizer.Current.SetLanguage(language);
    }

    private IDisposable BindWindowContentTransform()
    {
        var transform = WindowContentTransform;
        void Apply(double scale) => transform.ScaleX = transform.ScaleY = scale;
        Apply(AppPreference.UIScale.Value);
        // Do not reflow the window under the pointer on every step of a slider drag.
        return AppPreference.UIScale.Skip(1).Debounce(TimeSpan.FromMilliseconds(750))
            .Subscribe(scale => Dispatcher.UIThread.Post(() => Apply(scale)));
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (!Avalonia.Controls.Design.IsDesignMode && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (!_options.FactoryStartup && !AppPreference.TryLoad())
                AppPreference.Language.Value = Preference.DetectLanguage();
            var savedLanguage = AppPreference.Language.Value;
            if (_options.Language is { } language) AppPreference.Language.Value = language;
            var subscriptions = new CompositeDisposable();
            AppPreference.Language.Subscribe(SetLanguage).AddTo(subscriptions);
            if (!_options.FactoryStartup) AppStrokeBrushLibrary.Load();
            BindWindowContentTransform().AddTo(subscriptions);
            BrushLibrary = new BrushLibraryDialog();
            var window = new MainWindow(_options.WindowSize, _options.NoActivate,
                _options.FactoryStartup ? null : AppPaths.WorkspaceLayoutFile);
            desktop.MainWindow = window;
            window.Closed += (_, _) => BrushLibrary.Close();
            window.Opened += (_, _) => Serilog.Log.Information("WindowOpened {FactoryStartup} {Language} {UIScale} {DisplayScale}",
                _options.FactoryStartup, Localizer.Current.Culture.Name, AppPreference.UIScale.Value, window.RenderScaling);
            if (_options.DocumentPath is { } path) window.OpenDocument(path, window);
            if (_options.DebugInfo)
                desktop.MainWindow.Opened += async (_, _) =>
                {
                    var info = GraphicsBackend.UseWindowsDx11 ? $"D3D11 (Skia/ANGLE) / {GraphicsBackend.WindowsAdapter}" : (await GraphicsBackend.Device).ToString();
                    StartupOutput.PrintDebugInfo(info, _options.FactoryStartup);
                };
            desktop.Exit += (_, _) =>
            {
                string saving = "Preferences.Save";
                try
                {
                    if (!_options.FactoryStartup)
                    {
                        if (_options.Language != null) AppPreference.Language.Value = savedLanguage;
                        AppPreference.Save();
                        saving = "BrushLibrary.Save";
                        AppStrokeBrushLibrary.Save();
                    }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    Diagnostics.AppLog.Failed(error, saving);
                }
                finally
                {
                    AppDocumentManager.Close();
                    AppStrokeBrushLibrary.Close();
                    subscriptions.Dispose();
                    ToolRouter.Dispose();
                    AppPreference.Dispose();
                }
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
