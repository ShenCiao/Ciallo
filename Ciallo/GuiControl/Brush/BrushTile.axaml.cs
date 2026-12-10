using Avalonia.Controls;
using Ciallo.Prefab;

namespace Ciallo.GuiControl;

internal partial class BrushTile : Border
{
    public BrushTile()
    {
        InitializeComponent();
        MaxWidth = BrushPrefab.SampleSize.Width;
        MaxHeight = BrushPrefab.SampleSize.Height;
    }
}
