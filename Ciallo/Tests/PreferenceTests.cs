using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Ciallo.GuiControl;
using Ciallo.Widget;
using Ciallo.Data;
using R3;

namespace Ciallo.Tests;

public sealed class PreferenceTests
{
    [Theory]
    [InlineData("{\"UIScale\":1.5,\"Tools\":{\"PaintStroke\":{\"SnapDistance\":-1}}}")]
    [InlineData("{\"UIScale\":1.5,\"PenPressureRemapCurve\":[]}")]
    public void InvalidConfigurationNeverReachesLiveSubscribers(string json)
    {
        using var preference = new Preference();
        preference.RecentFiles.Add("keep.ciallo");
        preference.UIScale.Value = 1.25;
        var changes = new List<double>();
        using var subscription = preference.UIScale.Skip(1).Subscribe(changes.Add);

        Assert.Throws<InvalidDataException>(() => preference.PopulateFromJson(json));

        Assert.Empty(changes);
        Assert.Equal(1.25, preference.UIScale.Value);
        Assert.Equal(["keep.ciallo"], preference.RecentFiles);
    }

    [Fact]
    public void PartialToolSettingsUpdateTheBoundColorOnlyWhenSupplied()
    {
        using var preference = new Preference();
        var tool = preference.Tools.VectorFill;
        var changes = new List<Color?>();
        using var subscription = tool.LayerBoundedAreaColor.Skip(1).Subscribe(changes.Add);

        preference.PopulateFromJson("""{"Tools":{"VectorFill":{"LayerBoundedAreaColor":"#80336699"}}}""");
        preference.PopulateFromJson("""{"Tools":{"VectorFill":{"MarkerRadius":23}}}""");
        preference.PopulateFromJson("""{"Tools":{"VectorFill":{"LayerBoundedAreaColor":null}}}""");

        Assert.Equal([Color.FromArgb(128, 51, 102, 153), null], changes);
        Assert.Equal(23, tool.MarkerRadius.Value);
        Assert.Null(tool.LayerBoundedAreaColor.Value);
    }

    [AvaloniaFact]
    public void ScaleTrackAndNumericInputRespectTheirOwnLimitsWithoutChangingALoadedScale()
    {
        using var preferences = new Preference();
        preferences.UIScale.Value = 2;
        using var panel = new WelcomePanel { DataContext = preferences };
        var window = new Window { Content = panel };
        try
        {
            window.Show();
            var slider = panel.FindControl<NumberSlider>("UIScaleSlider")!;
            var track = slider.GetVisualDescendants().OfType<Slider>().Single();
            var number = slider.GetVisualDescendants().OfType<TextBox>().Single();
            Assert.Equal(1, track.Value);
            Assert.Equal(2, preferences.UIScale.Value);
            track.Value = 0;
            Assert.Equal(.5, preferences.UIScale.Value);
            track.Value = 1;
            Assert.Equal(1.5, preferences.UIScale.Value);

            void Enter(double scale)
            {
                number.Focus();
                number.Text = scale.ToString(System.Globalization.CultureInfo.CurrentCulture);
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
            }
            Enter(.25);
            Assert.Equal(.25, preferences.UIScale.Value);
            Enter(0);
            Assert.Equal(.1, preferences.UIScale.Value);
        }
        finally { window.Close(); }
    }

    [Fact]
    public void SaveAndReloadPreservesCustomToolSettingsAndPressureCurve()
    {
        var folder = Path.Combine(Path.GetTempPath(), "Ciallo-preference-test-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(folder, "Preference.json");
        try
        {
            using var saved = new Preference();
            saved.ToolSelection.Repair.Value = Ciallo.GuiControl.RepairChoice.Trim;
            saved.Tools.PolylineSelect.PickByPath.Value = true;
            saved.Tools.PolylineSelect.PathRadiusPixels.Value = 8.5f;
            saved.Tools.VectorFill.LayerBoundedAreaColor.Value = null;
            saved.PenPressureRemapCurve.Value = [new(0, 0), new(0.4f, 0.7f), new(1, 1)];
            saved.Save(path);

            using var loaded = new Preference();
            Assert.True(loaded.TryLoad(path));
            Assert.Equal(Ciallo.GuiControl.RepairChoice.Trim, loaded.ToolSelection.Repair.Value);
            Assert.True(loaded.Tools.PolylineSelect.PickByPath.Value);
            Assert.Equal(8.5f, loaded.Tools.PolylineSelect.PathRadiusPixels.Value);
            Assert.Null(loaded.Tools.VectorFill.LayerBoundedAreaColor.Value);
            Assert.Equal(saved.PenPressureRemapCurve.Value.ToArray(), loaded.PenPressureRemapCurve.Value.ToArray());
        }
        finally { Directory.Delete(folder, true); }
    }
}
