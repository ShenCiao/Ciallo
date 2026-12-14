using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ciallo.Command;
using Ciallo.GuiBinding;
using Ciallo.Widget;
using R3;

namespace Ciallo.Tests;

public class NumberSliderTests
{
    [AvaloniaFact]
    public void UnitRemainsSeparateFromEditableText()
    {
        var slider = new NumberSlider { Value = 62.5, Increment = .1, Unit = "%" };
        var other = new Button();
        var window = new Window { Content = new StackPanel { Children = { other, slider } } };
        try
        {
            window.Show();
            other.Focus();
            var text = slider.GetVisualDescendants().OfType<TextBox>().Single();
            Assert.Equal(62.5m.ToString("F1"), text.Text);
            text.Focus();
            Assert.Equal("%", text.InnerRightContent);
            text.Text = 77.5m.ToString("F1");
            Assert.Equal(62.5, slider.Value);
            other.Focus();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(77.5, slider.Value);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("en")]
    [InlineData("zh-CN")]
    public void TrackRangeFitsWithoutValueDependentReflow(string language)
    {
        var slider = new NumberSlider { Minimum = .5, Maximum = 1.5, Increment = .05, Unit = "×",
            InputMaximum = double.PositiveInfinity, FontFamily = Localization.UIFonts.ForLanguage(language) };
        var window = new Window { Content = slider, Width = 300, Height = 120 };
        try
        {
            window.Show();
            var text = slider.GetVisualDescendants().OfType<TextBox>().Single();
            var viewport = text.GetVisualDescendants().OfType<ScrollViewer>().Single();
            var track = slider.GetVisualDescendants().OfType<Slider>().Single();
            var number = slider.GetVisualDescendants().OfType<NumericUpDown>().Single();
            foreach (double width in new[] { 300, 85 })
            {
                slider.Width = width;
                window.UpdateLayout();
                var bounds = number.Bounds;
                Assert.True(track.Bounds.Width > 0);
                for (int step = 0; step <= 20; step++)
                {
                    slider.Value = (10 + step) / 20d;
                    window.UpdateLayout();
                    Assert.Equal(bounds, number.Bounds);
                    Assert.True(viewport.Viewport.Width > 0 && viewport.Extent.Width <= viewport.Viewport.Width,
                        $"{text.Text}: extent {viewport.Extent}, viewport {viewport.Viewport}");
                }
                slider.Value = 1234567890;
                window.UpdateLayout();
                Assert.Equal(bounds.Width, number.Bounds.Width);
                Assert.True(viewport.Extent.Width > viewport.Viewport.Width);
                viewport.Offset = new Vector(viewport.Extent.Width - viewport.Viewport.Width, 0);
                Assert.True(viewport.Offset.X > 0);
                Assert.False(viewport.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ScrollBar>()
                    .Single(b => b.Orientation == Avalonia.Layout.Orientation.Horizontal).IsVisible);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RoundedDisplayDoesNotEditTheBoundFieldOrCreateUndoHistory()
    {
        const double original = .3000000119;
        using var field = new BindableReactiveProperty<double>(original);
        using var history = new CommandManager();
        var slider = new NumberSlider { Increment = .1, FormatString = "F2", InputMaximum = double.PositiveInfinity };
        var other = new Button();
        var window = new Window { Content = new StackPanel { Children = { slider, other } } };
        try
        {
            UndoField.Bind(slider, NumberSlider.ValueProperty, field, history, "Radius");
            window.Show();
            var text = slider.GetVisualDescendants().OfType<TextBox>().Single();
            string Fixed(decimal value) => value.ToString("F2", CultureInfo.CurrentCulture);
            void KeyDown(Key key) => window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);

            other.Focus();
            Assert.Equal(Fixed(.30m), text.Text);
            slider.Minimum = 1; // Configuring a track must not clamp a freshly bound document field.
            slider.Minimum = 0;
            slider.FormatString = "F3";
            slider.FormatString = "F2";
            text.Focus();
            KeyDown(Key.Enter);
            other.Focus();
            Assert.Equal(original, field.Value);
            Assert.Equal(0, history.Count);

            text.Focus();
            text.Text = Fixed(12.34m);
            slider.DataContext = new object(); // The next object may have the same displayed value.
            Assert.Equal(original.ToString("R", CultureInfo.CurrentCulture), text.Text);
            text.Text = Fixed(12.34m);
            KeyDown(Key.Escape);
            Assert.Equal(original.ToString("R", CultureInfo.CurrentCulture), text.Text);
            Assert.Equal(0, history.Count);

            text.Text = Fixed(512.34m); // Above the track limit and finer than its drag step.
            Assert.Equal(0, history.Count);
            other.Focus();
            Assert.Equal(512.34, field.Value);
            Assert.Equal(1, history.Count);
            history.Undo();
            Assert.Equal(original, field.Value);
            Assert.Equal(Fixed(.30m), text.Text);
            text.Focus();
            other.Focus();
            history.Redo(); // A spurious commit on blur would have discarded redo.
            Assert.Equal(512.34, field.Value);
            text.Focus();
            KeyDown(Key.Up);
            Assert.Equal(512.44, field.Value, 10);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("F0")]
    [InlineData("")] // Derive the unfocused display format from the track step.
    public void TypedPrecisionSurvivesAFormattedDisplay(string format)
    {
        var slider = new NumberSlider { Maximum = 1600, Increment = .1, FormatString = format, Value = 100.4 };
        var other = new Button();
        var window = new Window { Content = new StackPanel { Children = { other, slider } } };
        try
        {
            window.Show();
            other.Focus();
            var text = slider.GetVisualDescendants().OfType<TextBox>().Single();
            string Display(decimal value) => value.ToString(format == "" ? "F1" : format);
            Assert.Equal(Display(100.4m), text.Text);

            text.Focus();
            Assert.Equal(100.4m.ToString(), text.Text);
            text.Text = 100.412345m.ToString(); // Same rounded caption as the original value in both formats.
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
            Assert.Equal(100.412345, slider.Value);
            Assert.Equal(Display(100.412345m), text.Text);

            text.Focus();
            Assert.Equal(100.412345m.ToString(), text.Text);
            other.Focus();
            Assert.Equal(100.412345, slider.Value);
            text.Focus();
            text.Text = "100"; // Intentionally replacing the fraction with the displayed integer is also an edit.
            other.Focus();
            Assert.Equal(100d, slider.Value);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ZeroBasedTaperKeepsZeroUntilTheUserMovesTheExponentialTrack()
    {
        using var length = new BindableReactiveProperty<double>(0);
        using var history = new CommandManager();
        var slider = new NumberSlider { Minimum = 0, Maximum = 256, Increment = 1, IsExponential = true };
        var window = new Window { Content = slider };
        try
        {
            UndoField.Bind(slider, NumberSlider.ValueProperty, length, history, "Taper length");
            window.Show();
            var track = slider.GetVisualDescendants().OfType<Slider>().Single();
            Assert.Equal(0, track.Value);
            Assert.Equal(0, length.Value);
            length.Value = 64;
            Assert.Equal(.75, track.Value);
            Assert.Equal(0, history.Count);

            track.Value = .5;
            Assert.Equal(16, length.Value);
            track.Value = .75;
            Assert.Equal(64, length.Value);
            track.Value = 0;
            Assert.Equal(1, length.Value);

            var number = slider.GetVisualDescendants().OfType<TextBox>().Single();
            number.Focus();
            number.Text = "0";
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
            Assert.Equal(0, length.Value);
            Assert.Equal(0, track.Value);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void TrackKeepsItsPositionWhileTheBoundValueSnapsToSteps()
    {
        var slider = new NumberSlider { Maximum = 1, Increment = .1 };
        var window = new Window { Content = slider };
        try
        {
            window.Show();
            var track = slider.GetVisualDescendants().OfType<Slider>().Single();
            var text = slider.GetVisualDescendants().OfType<TextBox>().Single();
            slider.Minimum = .125;
            slider.Maximum = 1.125;
            slider.Increment = .05;

            track.Value = .48;
            Assert.Equal(.625, slider.Value);
            Assert.Equal(.48, track.Value);
            Assert.Equal(.63m.ToString("F2"), text.Text);

            track.Value = .51; // A different pointer position in the same step.
            Assert.Equal(.625, slider.Value);
            Assert.Equal(.51, track.Value);

            slider.Value = .875; // An external edit owns the thumb position again.
            Assert.Equal(.75, track.Value);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ThinTrackAcceptsPenHitsAcrossTheRowAndSnapsIndependentlyOfTypedPrecision()
    {
        var slider = new NumberSlider { Minimum = -1, Maximum = 1, Increment = .05, Value = -1e-16 };
        var window = new Window { Width = 300, Height = 70, Content = slider };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var text = slider.GetVisualDescendants().OfType<TextBox>().Single();
            Assert.Equal(0m.ToString("F2"), text.Text);
            var track = slider.GetVisualDescendants().OfType<Slider>().Single();
            Point At(double x) => track.TranslatePoint(new Point(track.Bounds.Width * x, 3), window)!.Value;
            window.MouseDown(At(.62), MouseButton.Left);
            window.MouseMove(At(.82));
            var position = track.Value;
            window.MouseMove(At(.825));
            Assert.True(track.Value > position);
            position = track.Value;
            window.MouseUp(At(.825), MouseButton.Left);
            Assert.Equal(position, track.Value);
            Assert.Equal(.65, slider.Value);
        }
        finally { window.Close(); }
    }
}
