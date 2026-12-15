using Frent;
using Ciallo.Localization;
using Avalonia.Controls;
using Ciallo.Tool;

namespace Ciallo.GuiControl;

public partial class ToolPropertyPanel : UserControl, IDisposable
{
    private readonly ToolEditorContext? _standalone;
    internal ToolEditorContext Editors { get; }

    public ToolPropertyPanel() : this(ToolRouter.CurrentCanvas?.Document ?? Entity.Null) { }

    internal ToolPropertyPanel(Entity document) : this(new ToolEditorContext(document)) => _standalone = Editors;

    internal ToolPropertyPanel(ToolEditorContext editors)
    {
        Editors = editors;
        InitializeComponent();
        ToolPropertyTemplates.Register(Options.DataTemplates);
        if (Design.IsDesignMode)
        {
            ToolTitle.Text = ToolNames.Get(ToolId.PaintStroke);
            Selector.IsVisible = false;
            Status.IsVisible = HintSection.IsVisible = false;
            Options.Show(new PaintStrokeTool());
            return;
        }
        AppPreference.InputMap.Changed += Refresh;
        Localizer.Current.PropertyChanged += OnLanguageChanged;
        InteractionManager.StateChanged += Refresh;
        Refresh();
    }
    private void Refresh()
    {
        bool hasInput = ToolRouter.CurrentCanvas?.Document == Editors.Document;
        IsEnabled = hasInput && !ToolRouter.IsPlayingOrScrubbing;
        if (!hasInput) Options.Show(null);
        else if (IsEnabled) ShowProperties();
    }
    private void ShowProperties()
    {
        var active = ToolRouter.ActiveTool.CurrentValue;
        ToolTitle.Text = ToolNames.Get(active.Temporary is { } temp ? temp : active.Id!.Value);
        Selector.DataContext = active.Id;
        var current = InteractionManager.CurrentTool;
        Options.Show(current);
        Status.Text = current == null ? Localizer.Current["Not available on the selected layers."] : null;
        Status.IsVisible = Status.Text != null;
        var hints = ToolShortcuts.Hints();
        Hints.ItemsSource = hints;
        HintSection.IsVisible = hints.Length != 0;
    }
    private void OnLanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Refresh();
    public void Dispose()
    {
        Localizer.Current.PropertyChanged -= OnLanguageChanged;
        AppPreference.InputMap.Changed -= Refresh;
        InteractionManager.StateChanged -= Refresh;
        Options.ClearPages();
        _standalone?.Dispose();
    }
}
