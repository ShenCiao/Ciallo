using Avalonia.Controls;
using Ciallo.Localization;
using Ciallo.Tool;
using R3;

namespace Ciallo.GuiControl;

public partial class ToolPanel : UserControl, IDisposable
{
    private readonly Dictionary<ToolId, Button> _buttons = [];
    private readonly IDisposable _selectionBinding;

    public ToolPanel()
    {
        InitializeComponent();
        if (Design.IsDesignMode)
        {
            PaintStrokeButton.Classes.Add("selected");
            _selectionBinding = Disposable.Empty;
            return;
        }
        Connect(SelectButton, ToolId.Select);
        Connect(PaintStrokeButton, ToolId.PaintStroke);
        Connect(PaintFillButton, ToolId.PaintFill);
        Connect(BucketFillButton, ToolId.BucketFill);
        Connect(LiquifyButton, ToolId.Liquify);
        Connect(TopologyRepairButton, ToolId.TopologyRepair);
        _selectionBinding = ToolRouter.ActiveTool.Subscribe(active =>
        {
            foreach (var (id, button) in _buttons) button.Classes.Set("selected", active.Id == id);
            TemporaryButton.IsVisible = active.Temporary != null;
            if (active.Temporary != null) ToolTip.SetTip(TemporaryButton, ToolNames.Get(active.Temporary));
        });
        AppPreference.InputMap.Changed += RefreshTips;
        Localizer.Current.PropertyChanged += OnLanguageChanged;
        RefreshTips();
    }

    private void Connect(Button button, ToolId id)
    {
        _buttons.Add(id, button);
        button.Click += (_, _) => ToolRouter.Select(id);
    }

    private void RefreshTips()
    {
        foreach (var (id, button) in _buttons) ToolTip.SetTip(button, ToolShortcuts.Tip(id));
        if (ToolRouter.ActiveTool.CurrentValue.Temporary is { } temp) ToolTip.SetTip(TemporaryButton, ToolNames.Get(temp));
    }

    private void OnLanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => RefreshTips();

    public void Dispose()
    {
        _selectionBinding.Dispose();
        AppPreference.InputMap.Changed -= RefreshTips;
        Localizer.Current.PropertyChanged -= OnLanguageChanged;
    }
}
