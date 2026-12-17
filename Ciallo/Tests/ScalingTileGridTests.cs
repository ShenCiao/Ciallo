using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Ciallo.Widget;

namespace Ciallo.Tests;

public class ScalingTileGridTests
{
    // A scroll presenter can reserve a little more space in measure than in arrange.
    private sealed class NarrowMeasureHost : Decorator
    {
        protected override Size MeasureOverride(Size availableSize) =>
            base.MeasureOverride(availableSize.WithWidth(availableSize.Width - 1));
    }

    private sealed class ProportionalTile : Control
    {
        public int Measurements { get; private set; }

        protected override Size MeasureOverride(Size availableSize)
        {
            Measurements++;
            return new Size(availableSize.Width, availableSize.Width / 2);
        }
    }

    [AvaloniaFact]
    public void FractionalScaleLayoutSettlesWhenArrangeIsWiderThanMeasure()
    {
        var tile = new ProportionalTile();
        var grid = new ScalingTileGrid { ColumnWidthAtWrapEms = 20, Children = { tile } };
        var host = new NarrowMeasureHost { Child = grid };
        var window = new Window { Width = 200, Height = 160, Content = host };
        try
        {
            window.Show();
            window.SetRenderScaling(1.5);
            Dispatcher.UIThread.RunJobs();
            Assert.True(tile.Bounds.Width > tile.DesiredSize.Width);
            var settled = tile.Measurements;

            // The parent needs another layout pass, but the tile's width constraint is unchanged.
            window.Height += 20;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(settled, tile.Measurements);
        }
        finally { window.Close(); }
    }
}
