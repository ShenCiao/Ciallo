using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ciallo.GuiControl;
using Ciallo.Widget;

namespace Ciallo.Tests;

public sealed class UISkinTests
{
    [AvaloniaFact]
    public void ApplicationPaletteUpdatesOpenWindowsAndNewControls()
    {
        var layers = new LayerPanel();
        var outside = new Button();
        var first = new Window { Content = layers };
        var second = new Window { Content = outside };
        var app = Application.Current!.Resources;
        try
        {
            first.Show(); second.Show();
            var original = ((ISolidColorBrush)outside.Background!).Color;
            app["UI.AccentColor"] = Colors.Coral;
            app["UI.SurfaceColor"] = Colors.DarkSlateGray;
            app["UI.InteractionColor"] = Colors.Indigo;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, ((ISolidColorBrush)layers.NewShape.Background!).Color.A);
            var editor = layers.OpacitySlider.GetVisualDescendants().OfType<TextBox>().Single();
            var fieldSurface = editor.GetVisualAncestors().OfType<Border>().First(b => b.TemplatedParent is ButtonSpinner);
            Assert.Equal(Colors.Indigo, ((ISolidColorBrush)fieldSurface.Background!).Color);
            Assert.Equal(Colors.Indigo, ((ISolidColorBrush)outside.Background!).Color);
            Assert.Equal(Colors.DarkSlateGray, ((ISolidColorBrush)second.Background!).Color);
            Assert.True(first.TryFindResource("SystemAccentColor", first.ActualThemeVariant, out var accent));
            Assert.Equal(Colors.Coral, accent);
            var replacement = new Button();
            second.Content = replacement;
            second.UpdateLayout();
            Assert.Equal(Colors.Indigo, ((ISolidColorBrush)replacement.Background!).Color);
            app.Remove("UI.InteractionColor");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(original, ((ISolidColorBrush)replacement.Background!).Color);
        }
        finally
        {
            app.Remove("UI.InteractionColor"); app.Remove("UI.SurfaceColor"); app.Remove("UI.AccentColor");
            second.Close(); first.Close();
        }
    }

    [AvaloniaFact]
    public void NumericStepArrowsOnlyPaintTheirBackgroundDuringInteraction()
    {
        var field = new NumericUpDown { Minimum = 0, Maximum = 10, Value = 5 };
        var slider = new NumberSlider { Value = 50 };
        var window = new Window { Content = new StackPanel { Children = { field, slider } } };
        try
        {
            window.Show();
            foreach (var number in new[] { field, slider.GetVisualDescendants().OfType<NumericUpDown>().Single() })
            {
                var arrows = number.GetVisualDescendants().OfType<RepeatButton>().ToArray();
                Assert.Equal(2, arrows.Length);
                foreach (var arrow in arrows)
                {
                    var face = arrow.GetVisualDescendants().OfType<ContentPresenter>().Single(p => p.TemplatedParent == arrow);
                    Color? Fill() => (face.Background as ISolidColorBrush)?.Color;
                    Assert.Equal(0, Fill()?.A ?? 0);
                    var center = arrow.TranslatePoint(new Point(arrow.Bounds.Width / 2, arrow.Bounds.Height / 2), window)!.Value;
                    window.MouseMove(center);
                    Assert.Equal((Color)window.FindResource("UI.HoverColor")!, Fill());
                    window.MouseDown(center, MouseButton.Left);
                    Assert.Equal((Color)window.FindResource("UI.PressedColor")!, Fill());
                    window.MouseUp(center, MouseButton.Left);
                    window.MouseMove(new Point(-1, -1));
                    number.IsEnabled = false;
                    Assert.Equal(0, Fill()?.A ?? 0);
                    number.IsEnabled = true;
                }
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ScrollbarsOwnSeparateLanesEvenInsideAListTemplate()
    {
        var viewer = new ScrollViewer { Content = new Border { Width = 800, Height = 800 },
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        var list = new ListBox { ItemsSource = Enumerable.Range(0, 80).ToArray() };
        var area = new Grid { ColumnDefinitions = new("*,*") };
        Grid.SetColumn(list, 1);
        area.Children.Add(viewer); area.Children.Add(list);
        var window = new Window { Width = 360, Height = 240, Content = area };
        try
        {
            window.Show();
            VerifyLanes(viewer, 2);
            VerifyLanes(list.GetVisualDescendants().OfType<ScrollViewer>().Single(), 1);
        }
        finally { window.Close(); }

        static void VerifyLanes(ScrollViewer viewer, int count)
        {
            var children = viewer.GetVisualDescendants().Where(v => v.TemplatedParent == viewer).ToArray();
            var presenter = children.OfType<ScrollContentPresenter>().Single();
            var bars = children.OfType<ScrollBar>().Where(b => b.IsVisible).ToArray();
            Assert.Equal(count, bars.Length);
            foreach (var bar in bars)
            {
                var edge = bar.TranslatePoint(default, presenter)!.Value;
                Assert.True(bar.Orientation == Orientation.Vertical ? edge.X >= presenter.Bounds.Width
                    : edge.Y >= presenter.Bounds.Height);
            }
        }
    }
}
