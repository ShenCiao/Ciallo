using Avalonia.Controls;
using Ciallo.Tool;

namespace Ciallo.GuiControl;

internal partial class ToolSelectionEditor : UserControl
{
    public ToolPreferences Preferences { get; } = Design.IsDesignMode ? new() : AppPreference.Tools;
    public ToolSelectionEditor() => InitializeComponent();
}
