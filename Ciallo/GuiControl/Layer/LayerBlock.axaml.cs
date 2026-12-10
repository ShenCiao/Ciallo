using Avalonia.Controls;
using Ciallo.Widget;

namespace Ciallo.GuiControl;

public sealed partial class LayerBlock : Border
{
    public LayerBlock()
    {
        InitializeComponent();
        if (Design.IsDesignMode)
        {
            Label.Text = "Walk cycle";
            Kind.Glyph = "folder-animation";
            ((AppIcon)Eye.Content!).Glyph = "eye";
            ClipIcon.IsVisible = false;
        }
    }
}
