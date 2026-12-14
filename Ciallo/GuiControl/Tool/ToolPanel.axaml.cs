using Avalonia.Controls;
using Ciallo.Tool;
using R3;

namespace Ciallo.GuiControl;

public partial class ToolPanel : UserControl, IDisposable
{
    private readonly ToolSelection _selection = ToolRouting.Selection;
    private readonly IDisposable _selectionBinding;
    private ToolButton? _shownTemporary;
    private bool _refreshing;
    public ToolPanel()
    {
        InitializeComponent();
        DataContext = _selection;
        if (Design.IsDesignMode)
        {
            Buttons.SelectedItem = ToolButton.All.Single(b => b.Id == ToolButtonId.PaintStroke);
            _selectionBinding = Disposable.Empty;
            return;
        }
        Buttons.SelectionChanged += (_, _) =>
        {
            if (_refreshing || Buttons.SelectedItem is not ToolButton button) return;
            _selection.Select(button);
            if (!ReferenceEquals(Buttons.SelectedItem, _selection.ActiveButton)) Refresh();
        };
        _selectionBinding = _selection.ButtonChanged.Subscribe(_ => Refresh());
        Refresh();
    }
    private void Refresh()
    {
        _refreshing = true;
        if (_shownTemporary != _selection.Temporary.Value)
        {
            _shownTemporary = _selection.Temporary.Value;
            Buttons.ItemsSource = _shownTemporary == null ? ToolButton.All : [.. ToolButton.All, _shownTemporary];
        }
        Buttons.SelectedItem = _selection.ActiveButton;
        _refreshing = false;
    }
    public void Dispose() => _selectionBinding.Dispose();
}
