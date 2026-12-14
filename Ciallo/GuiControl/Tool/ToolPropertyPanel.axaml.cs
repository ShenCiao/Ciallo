using Frent;
using Ciallo.Localization;
using Avalonia.Controls;
using Ciallo.Tool;

namespace Ciallo.GuiControl;

public partial class ToolPropertyPanel : UserControl, IDisposable
{
    private readonly Entity _document;
    private readonly Dictionary<bool, DocumentBrushOptions> _brushes = [];

    public ToolPropertyPanel() : this(ToolRouter.CurrentCanvas?.Document ?? Entity.Null) { }

    internal ToolPropertyPanel(Entity document)
    {
        _document = document;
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
        bool hasInput = ToolRouter.CurrentCanvas?.Document == _document;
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
    internal DocumentBrushOptions BrushOptions(bool stroke)
    {
        if (!_brushes.TryGetValue(stroke, out var options))
            _brushes.Add(stroke, options = new DocumentBrushOptions(_document, stroke));
        return options;
    }

    public void Dispose()
    {
        Localizer.Current.PropertyChanged -= OnLanguageChanged;
        AppPreference.InputMap.Changed -= Refresh;
        InteractionManager.StateChanged -= Refresh;
        Options.ClearPages();
        foreach (var options in _brushes.Values) options.Dispose();
        _brushes.Clear();
    }
}
