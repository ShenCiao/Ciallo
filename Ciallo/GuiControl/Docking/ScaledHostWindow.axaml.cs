using Avalonia.Markup.Xaml;
using Dock.Avalonia.Controls;
using Dock.Model.Core;

namespace Ciallo.GuiControl;

public partial class ScaledHostWindow : HostWindow
{
    protected override Type StyleKeyOverride => typeof(HostWindow);
    public ScaledHostWindow() => AvaloniaXamlLoader.Load(this);

    protected override void OnClosedCore(EventArgs e, IDockWindow? closingWindow)
    {
        // A direct window close hides its tools; Dock itself also retires hosts during moves and resets.
        if (IsTracked && closingWindow is { Factory: ScaledDockFactory factory })
            factory.HideWindowContents(closingWindow);
        base.OnClosedCore(e, closingWindow);
    }
}
