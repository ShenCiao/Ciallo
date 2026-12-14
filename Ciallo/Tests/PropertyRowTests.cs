using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.GuiControl;
using Ciallo.Widget;

namespace Ciallo.Tests;

public class PropertyRowTests
{
    private static Point At(Control child, Control row) => child.TranslatePoint(default, row)!.Value;

    [AvaloniaFact]
    public void BrushFieldLabelsAlignRightExceptInsideToolProperties()
    {
        using var brush = new StrokeBrushSetting();
        using var history = new CommandManager();
        var fields = new StrokeBrushFields();
        fields.Bind(brush, default, history);
        using var panel = new ToolPropertyPanel();
        var window = new Window { Width = 480, Height = 360, Content = fields };
        try
        {
            window.Show();
            CheckHeaders(HorizontalAlignment.Right, TextAlignment.Right);
            window.Content = null;
            panel.Content = fields;
            window.Content = panel;
            CheckHeaders(HorizontalAlignment.Left, TextAlignment.Left);
        }
        finally { window.Close(); }

        void CheckHeaders(HorizontalAlignment horizontal, TextAlignment text)
        {
            window.UpdateLayout();
            var headers = fields.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>()
                .Where(p => p.Name == "PART_HeaderPresenter" && p.TemplatedParent is PropertyRow).ToArray();
            Assert.Contains(headers, p => p.Content is string);
            Assert.Contains(headers, p => p.Content is CheckBox);
            Assert.All(headers, p => { Assert.Equal(horizontal, p.HorizontalContentAlignment); Assert.Equal(text, p.TextAlignment); });
        }
    }

    [AvaloniaFact]
    public void NumberSampleReservesTextSpaceWithoutChangingTheValueOrOuterMinimum()
    {
        var dialog = new PngExportDialog();
        var number = dialog.Scale;
        try
        {
            dialog.Show();
            Assert.Equal(.25m, NumberEdit.GetMinWidthSample(number));
            Assert.Equal(1000000m, NumberEdit.GetMinWidthSample(dialog.StartNumber));
            var viewport = number.GetVisualDescendants().OfType<ScrollViewer>().Single();
            Assert.Equal(0d, number.MinWidth);
            Assert.Equal(1m, number.Value);
            var width = number.Bounds.Width;
            number.Value = .25m;
            dialog.UpdateLayout();
            Assert.Equal(width, number.Bounds.Width);
            var oldSample = viewport.MinWidth;
            number.FontSize = 18;
            dialog.UpdateLayout();
            Assert.True(viewport.MinWidth > oldSample);
            number.FormatString = "F4";
            number.NumberFormat = new System.Globalization.NumberFormatInfo { NumberDecimalSeparator = "," };
            dialog.UpdateLayout();
            Assert.Equal(Math.Ceiling(FieldTextMetrics.Width(number, "0,2500")), viewport.MinWidth);
            NumberEdit.SetMinWidthSample(number, null);
            dialog.UpdateLayout();
            Assert.Equal(0d, viewport.MinWidth);
            Assert.Equal(.25m, number.Value);
        }
        finally { dialog.Close(); }
    }

    [AvaloniaFact]
    public void NumberRowReflowsForTheMeasuredFieldIncludingItsUnit()
    {
        var number = new NumericUpDown { Value = 1, InnerRightContent = "frames per second" };
        NumberEdit.SetMinWidthSample(number, 23.976m);
        var row = new PropertyRow { Header = "Rate", Content = number, Width = 600 };
        var window = new Window { Width = 640, Height = 200, Content = row };
        try
        {
            window.Show();
            var compactWidth = number.Bounds.Width;
            Assert.True(At(number, row).X > 0);
            number.Classes.Add("expand");
            window.UpdateLayout();
            Assert.Equal(HorizontalAlignment.Stretch, number.HorizontalAlignment);
            Assert.True(number.Bounds.Width > compactWidth);

            row.Width = compactWidth * 1.3;
            window.UpdateLayout();
            Assert.Equal(0, At(number, row).X);
            Assert.True(At(number, row).Y > 0);
            Assert.True(number.Bounds.Width >= compactWidth);
            row.Width = 600;
            window.UpdateLayout();
            Assert.True(At(number, row).X > 0);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void TranslatedLabelsShareTheEditorColumnAndNarrowRowsReleaseSpaceWhenClosed()
    {
        const string label = "Maximum distance between the ends of a stroke";
        var gate = new CheckBox { Content = label, IsChecked = true };
        var slider = new NumberSlider();
        var plain = new PropertyRow { Header = "Radius", Content = new TextBox() };
        var gated = new PropertyRow { Header = gate, Content = slider };
        var group = new StackPanel { Width = 320, Children = { plain, gated } };
        var window = new Window { Width = 480, Height = 360, Content = group };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var text = gate.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == label);
            Assert.True(text.TextLayout.TextLines.Count > 1);
            Assert.Equal(TextAlignment.Right, text.TextAlignment);
            Assert.True(At(slider, gated).X > 0);
            Assert.Equal(At((Control)plain.Content!, plain).X, At(slider, gated).X);

            var headerPosition = At(gate, gated);
            gate.IsChecked = false;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(headerPosition.X, At(gate, gated).X);
            gate.IsChecked = true;

            // The pane would fit two ordinary columns, but not this editor's declared minimum.
            slider.MinWidth = group.Width * .7;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, At(slider, gated).X);
            Assert.Equal(group.Width, slider.Bounds.Width);
            slider.MinWidth = 0;
            group.Width = 160.5;
            Dispatcher.UIThread.RunJobs();
            Assert.True(At(slider, gated).Y >= gate.Bounds.Height);
            double expanded = gated.Bounds.Height;
            gate.IsChecked = false;
            Dispatcher.UIThread.RunJobs();
            Assert.False(slider.IsEffectivelyVisible);
            Assert.True(gate.IsEffectivelyVisible);
            Assert.True(gated.Bounds.Height < expanded);
            gate.IsChecked = true;
            group.Width = 320;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(At((Control)plain.Content!, plain).X, At(slider, gated).X);
        }
        finally { window.Close(); }
    }
}
