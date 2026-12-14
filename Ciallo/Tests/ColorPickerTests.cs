using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Editor;
using Ciallo.GuiControl;
using Ciallo.Tool;
using Ciallo.UserData;
using Ciallo.Widget;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class ColorPickerTests : IDisposable
{
    private readonly ColorPickerPreferences _pickerSettings = Global.AppPreference.ColorPicker.CopySettingsTo(new());

    public void Dispose()
    {
        _pickerSettings.CopySettingsTo(Global.AppPreference.ColorPicker);
        _pickerSettings.Dispose();
    }

    [AvaloniaTheory]
    [InlineData(200)]
    [InlineData(350)]
    public void ColorToolbarActionsHaveVisibleGlyphs(int width)
    {
        var picker = new ColorPicker();
        var window = new Window { Content = picker, Width = width, Height = 520 };
        try
        {
            window.Show();
            var toolbar = (Grid)picker.SettingsButton.Parent!;
            foreach (var button in toolbar.Children.OfType<Button>().Where(b => b.IsEffectivelyVisible))
            {
                var icon = Assert.IsType<AppIcon>(button.Content);
                Assert.True(icon.Bounds.Width > 0 && icon.Bounds.Height > 0, icon.Glyph);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void HexFieldKeepsOneRgbWidthRegardlessOfAlpha()
    {
        var picker = new ColorPicker { Color = new(63 / 255f, 21 / 255f, 21 / 255f, 143 / 255f) };
        var window = new Window { Content = picker, Width = 320, Height = 520 };
        try
        {
            window.Show();
            var text = picker.ColorText;
            var viewport = text.GetVisualDescendants().OfType<ScrollViewer>().Single();
            double width = text.Bounds.Width;
            Assert.Equal("3f1515", text.Text);
            foreach (bool alpha in new[] { false, true })
            {
                picker.EditAlpha = alpha;
                foreach (var channel in new[] { 0xbb, 0xff })
                {
                    picker.Color = new Vector4(channel / 255f);
                    window.UpdateLayout();
                    Assert.Equal(width, text.Bounds.Width);
                    Assert.True(viewport.Viewport.Width > 0 && viewport.Extent.Width <= viewport.Viewport.Width);
                }
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void HexEditsPreserveAlphaUnlessExplicitlySuppliedAfterRgb()
    {
        var picker = new ColorPicker { Color = new(0, 0, 0, .37f) };
        var window = new Window { Content = picker };
        try
        {
            window.Show();
            Submit("123456", .37f);
            Submit("1234568", 0x88 / 255f);
            Submit("#12345680", 0x80 / 255f);
            picker.EditAlpha = false;
            Submit("123456ff", 0x80 / 255f);
        }
        finally { window.Close(); }

        void Submit(string input, float alpha)
        {
            picker.ColorText.Focus();
            picker.ColorText.Text = input;
            picker.SettingsButton.Focus();
            Assert.Equal("123456", picker.ColorText.Text);
            Assert.Equal(alpha, picker.Color.W);
        }
    }

    [AvaloniaFact]
    public void HidingChannelsSharesLayoutWithoutChangingColorAndRestoresTheChosenMode()
    {
        var primary = new ColorPicker { Color = new(.25f, .5f, .75f, 1) };
        var other = new ColorPicker { EditAlpha = false, Color = new(.5f, .25f, 0, .4f) };
        var window = new Window { Content = new StackPanel { Children = { primary, other } } };
        var path = Path.GetTempFileName();
        try
        {
            window.Show();
            primary.Modes.SelectedIndex = (int)ChannelMode.HSV;
            primary.SettingsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            var menu = (ContextMenu)window.OpenedPopups.Single().Child!;
            var toggle = menu.Items.OfType<MenuItem>().Single(item =>
                Equals(item.Header, Ciallo.Localization.Localizer.Current["Show color channels"]));
            Assert.True(toggle.IsChecked);
            toggle.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Close();
            foreach (var picker in new[] { primary, other })
            {
                Assert.False(picker.Modes.IsEffectivelyVisible);
                Assert.False(picker.Channel0.IsEffectivelyVisible);
                Assert.True(picker.SettingsButton.IsEffectivelyVisible);
            }
            Global.AppPreference.Save(path);
            using var restored = new Preference();
            Assert.True(restored.TryLoad(path));
            Assert.False(restored.ColorPicker.ShowChannels.Value);
            Assert.Equal(ChannelMode.HSV, restored.ColorPicker.Mode.Value);
            Global.AppPreference.ColorPicker.ShowChannels.Value = true;
            Assert.True(other.Channel0.IsEffectivelyVisible);
            Assert.Equal(ChannelMode.HSV, ((TabStripItem)other.Modes.SelectedItem!).Tag);
            Assert.False(other.AlphaChannel.IsEffectivelyVisible);
            Assert.Equal(new Vector4(.5f, .25f, 0, .4f), other.Color);
        }
        finally { window.Close(); File.Delete(path); }
    }

    [AvaloniaFact]
    public void LayerMarkGateKeepsExistingMarksAndUndoesMultiSelectionAsOneEdit()
    {
        var doc = AppDocumentManager.Create("Layer marks");
        var window = new Window { Width = 320, Height = 480 };
        try
        {
            using var panels = new DocumentPanels(doc);
            var actions = panels.Actions;
            var primary = actions.Selection.PrimaryLayer;
            actions.Begin("Add marked layer").AddShapeLayer(out var other, primary.ParentLayer()).Commit();
            var existing = new Vector4(.2f, .4f, .6f, 0);
            var firstMark = primary.Get<CommonLayerSetting>().MarkColor;
            var secondMark = other.Get<CommonLayerSetting>().MarkColor;
            secondMark.Value = existing;
            actions.Selection.SelectedLayers.Value = [primary, other];
            Dispatcher.UIThread.RunJobs();
            var panel = panels.LayerPanel;
            window.Content = panel;
            window.Show();
            panel.Mark.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            var picker = window.OpenedPopups.Single().Child!.GetVisualDescendants().OfType<ColorPicker>().Single();
            Assert.True(picker.ColorEnabled.IsEffectivelyVisible);
            int before = actions.History.Count;
            Assert.False(picker.ColorEnabled.IsChecked);
            picker.ColorEnabled.IsChecked = true;
            Assert.Equal(Vector4.One, firstMark.Value);
            Assert.Equal(existing, secondMark.Value);
            picker.ColorEnabled.IsChecked = false;
            Assert.Null(firstMark.Value);
            Assert.Null(secondMark.Value);
            Assert.Equal(before + 2, actions.History.Count);
            actions.History.Undo();
            Dispatcher.UIThread.RunJobs();
            Assert.True(picker.ColorEnabled.IsChecked);
            Assert.Equal(existing, secondMark.Value);
            actions.History.Undo();
            Dispatcher.UIThread.RunJobs();
            Assert.False(picker.ColorEnabled.IsChecked);
            Assert.Null(firstMark.Value);
            Assert.Equal(existing, secondMark.Value);

            // Picking a color directly enables unmarked layers with the chosen color, not white.
            picker.Modes.SelectedIndex = (int)ChannelMode.RGB;
            picker.Channel0.Slider.Value = 0;
            Assert.Equal(new Vector4(0, 1, 1, 1), firstMark.Value);
            Assert.Equal(existing, secondMark.Value);
            Assert.True(picker.ColorEnabled.IsChecked);
            picker.RestoreOriginal();
            Assert.Null(firstMark.Value);
            Assert.False(picker.ColorEnabled.IsChecked);
        }
        finally { window.Close(); AppDocumentManager.Close(); }
    }

    [AvaloniaFact]
    public void EnclosedAreaGateRoundTripsAbsenceWithoutTreatingTransparentColorAsAbsent()
    {
        var tool = new Ciallo.Tool.VectorFillTool();
        var field = tool.LayerBoundedAreaColor;
        var transparent = Avalonia.Media.Color.FromArgb(0, 64, 128, 192);
        field.Value = transparent;
        var host = new ContentControl { Content = tool };
        ToolPropertyTemplates.Register(host.DataTemplates);
        var window = new Window { Content = host };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var row = host.GetVisualDescendants().OfType<PropertyRow>().Single(r => r.Header is CheckBox && r.Content is ColorPickerButton);
            var gate = (CheckBox)row.Header!;
            var button = (ColorPickerButton)row.Content!;
            Assert.True(gate.IsChecked);
            Assert.Equal(transparent, field.Value);
            Assert.Equal(PickerColorMath.FromAvalonia(transparent), button.Color);
            gate.SetCurrentValue(CheckBox.IsCheckedProperty, false);
            Assert.Null(field.Value);
            Assert.False(button.IsEffectivelyVisible);
            gate.SetCurrentValue(CheckBox.IsCheckedProperty, true);
            Assert.Equal(Avalonia.Media.Colors.White, field.Value);
            button.SetCurrentValue(ColorPickerButton.ColorProperty, PickerColorMath.FromAvalonia(transparent));
            Assert.True(gate.IsChecked);
            Assert.Equal(transparent, field.Value);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.Single(window.OpenedPopups);
            field.Value = null;
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(window.OpenedPopups);
            Assert.False(gate.IsChecked);
            Assert.False(button.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CompactSwatchesKeepTheirHitAreaWhenThePropertyStacks(bool wrapped)
    {
        var swatch = new ColorPickerButton();
        var gate = new CheckBox { Content = "Brush color", IsChecked = true };
        var row = new PropertyRow { Width = 320, Header = gate,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            Content = wrapped ? new Grid { Children = { swatch } } : swatch };
        var window = new Window { Width = 350, Height = 120, Content = row };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            double X() => swatch.TranslatePoint(default, row)!.Value.X;
            double stop = X(), buttonWidth = swatch.Bounds.Width;
            Assert.True(stop > 0);
            row.Width = 145;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, X());
            Assert.Equal(buttonWidth, swatch.Bounds.Width);
            Assert.True(swatch.TranslatePoint(default, row)!.Value.Y >= gate.Bounds.Height);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SliderPreviewsFollowTheOtherChannelsAndTheSelectedColorModel()
    {
        var picker = new ColorPicker { Color = new Vector4(1, 0, 0, .5f) };
        static Avalonia.Media.Color End(PickerChannel row) =>
            ((Avalonia.Media.ILinearGradientBrush)row.Slider.TrackBrush!).GradientStops[^1].Color;
        picker.Channel1.Slider.Value = 255;
        Assert.Equal(Avalonia.Media.Colors.Yellow, End(picker.Channel0));
        Assert.Equal(Avalonia.Media.Colors.White, End(picker.Channel2));
        picker.AlphaChannel.Slider.Value = 0;
        var alpha = (Avalonia.Media.ILinearGradientBrush)picker.AlphaChannel.Slider.TrackBrush!;
        Assert.Equal(Avalonia.Media.Color.FromArgb(0, 255, 255, 0), alpha.GradientStops[0].Color);
        Assert.Equal(Avalonia.Media.Colors.Yellow, End(picker.AlphaChannel));

        picker.Modes.SelectedIndex = 1;
        Assert.Equal("°", picker.Channel0.Slider.Unit);
        Assert.Equal("%", picker.Channel1.Slider.Unit);
        Assert.Null(picker.AlphaChannel.Slider.Unit);
        // Hue ends at red even though the selected color is still completely transparent yellow.
        Assert.Equal(Avalonia.Media.Colors.Red, End(picker.Channel0));
        Assert.Equal(Avalonia.Media.Colors.Yellow, End(picker.Channel1));
        picker.Channel0.Slider.Value = 240;
        Assert.Equal(Avalonia.Media.Colors.Blue, End(picker.Channel1));
        Assert.Equal(Avalonia.Media.Colors.Blue, End(picker.AlphaChannel));
    }

    [AvaloniaFact]
    public void NarrowPickerOffersAllModelsWithoutChangingTheColorOrLosingHiddenAlpha()
    {
        var initial = new Vector4(.3f, .6f, .9f, .37f);
        var picker = new ColorPicker { EditAlpha = false, Color = initial };
        var window = new Window { Content = picker, Width = 200, Height = 490 };
        try
        {
            window.Show();
            var tabs = picker.Modes.Items.Cast<TabStripItem>().ToArray();
            Assert.Equal(Enum.GetValues<ChannelMode>(), tabs.Select(t => (ChannelMode)t.Tag!));
            foreach (var tab in tabs)
            {
                var origin = tab.TranslatePoint(default, picker)!.Value;
                Assert.True(tab.IsEffectivelyVisible);
                Assert.InRange(origin.X + tab.Bounds.Width, 1, picker.Bounds.Width);
                Assert.True(origin.Y + tab.Bounds.Height <= picker.Channel0.TranslatePoint(default, picker)!.Value.Y);
            }
            picker.Width = window.Width = 300;
            window.UpdateLayout();
            Assert.All(tabs, t => Assert.Equal(tabs[0].TranslatePoint(default, picker)!.Value.Y,
                t.TranslatePoint(default, picker)!.Value.Y));
            Assert.False(picker.AlphaChannel.IsEffectivelyVisible);
            foreach (var tab in tabs)
            {
                picker.Modes.SelectedItem = tab;
                Assert.Equal(initial, picker.Working);
            }
            Assert.Equal("L", picker.Channel2.Label.Text);
            picker.Channel2.Slider.Value = 50;
            Assert.Equal(initial.W, picker.Color.W);
            Assert.NotEqual(initial, picker.Color);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ExpandedPaletteUsesTheFullRowAndNumericFieldsGrowWithTheFont()
    {
        Global.AppPreference.ColorPicker.ShowPickerArea.Value = false;
        var picker = new ColorPicker();
        var palette = picker.Swatches;
        palette.Palette = [.. Enumerable.Range(1, 12).Select(i => new Vector4(i / 12f, 0, 0, 1))];
        var window = new Window { Content = picker, Width = 260, Height = 720 };
        try
        {
            window.Show();
            palette.SavedSection.IsExpanded = true;
            window.UpdateLayout();
            var saved = palette.Saved;
            Assert.Equal(palette.RecentSection.Bounds.Width, palette.SavedSection.Bounds.Width);
            Assert.True(saved.Children[^1].Bounds.Top > saved.Children[0].Bounds.Top);
            Assert.All(saved.Children, chip =>
            {
                Assert.Equal(saved.Children[0].Bounds.Size, chip.Bounds.Size);
                Assert.InRange(chip.Bounds.Right, 0, saved.Bounds.Width);
            });

            var number = picker.Channel0.Slider.GetVisualDescendants().OfType<TextBox>().Single();
            var normal = number.Bounds.Size;
            picker.FontSize *= 1.5;
            window.UpdateLayout();
            Assert.True(number.Bounds.Width > normal.Width);
            Assert.True(number.Bounds.Height >= normal.Height);

            var expanded = palette.RecentSection.TranslatePoint(default, palette)!.Value.Y;
            palette.SavedSection.IsExpanded = false;
            window.UpdateLayout();
            Assert.True(palette.RecentSection.TranslatePoint(default, palette)!.Value.Y < expanded);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void CompactPickerEditsBoundChannelsWithoutClippingOtherChannels()
    {
        var source = new ColorPickerButton { Color = new(1.5f, .4f, .2f, .75f) };
        Global.AppPreference.ColorPicker.ShowPickerArea.Value = false;
        var picker = new ColorPicker();
        picker.Bind(ColorPicker.ColorProperty, new Avalonia.Data.Binding(nameof(source.Color))
        {
            Source = source, Mode = Avalonia.Data.BindingMode.TwoWay,
        });
        var window = new Window { Content = picker, Width = 320, Height = 520 };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.False(picker.PickerArea.IsVisible);
            Assert.Equal("383", picker.Channel0.Slider.GetVisualDescendants().OfType<TextBox>().Single().Text); // 1.5 × 255, rounded for display only.
            picker.Channel1.Slider.Value = 51;
            Assert.Equal(new Vector4(1.5f, 51f / 255, .2f, .75f), source.Color);
            picker.AlphaChannel.Slider.Value = 128;
            Assert.Equal(new Vector4(1.5f, 51f / 255, .2f, 128f / 255), source.Color);
            var edited = source.Color;
            Global.AppPreference.ColorPicker.ShowPickerArea.Value = true;
            Assert.True(picker.PickerArea.IsVisible);
            Assert.Equal(edited, picker.Color);
            source.Color = Vector4.One;
            Assert.Equal(Vector4.One, picker.Working);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ChannelDragPreviewsUntilReleaseAndTypedHdrCommitsWithoutClipping()
    {
        var initial = new Vector4(.25f, .5f, .75f, .4f);
        Global.AppPreference.ColorPicker.ShowPickerArea.Value = false;
        var picker = new ColorPicker { Deferred = true, Color = initial };
        var window = new Window { Content = picker, Width = 320, Height = 460 };
        var edits = new List<Vector4>();
        picker.Edited += edits.Add;
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var editor = picker.Channel0.Slider;
            var track = editor.GetVisualDescendants().OfType<Slider>().Single();
            Point At(double x) => track.TranslatePoint(new Point(x * track.Bounds.Width, 6), window)!.Value;
            window.MouseDown(At(.5), MouseButton.Left);
            window.MouseMove(At(.8), RawInputModifiers.LeftMouseButton);
            Assert.NotEqual(initial, picker.Working);
            Assert.Equal(initial, picker.Color);
            Assert.Empty(edits);
            window.MouseUp(At(.8), MouseButton.Left);
            Assert.Equal(picker.Working, Assert.Single(edits));
            var text = editor.GetVisualDescendants().OfType<TextBox>().Single();
            text.Focus();
            text.Text = "510";
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
            Assert.Equal(new Vector4(2, initial.Y, initial.Z, initial.W), picker.Color);
            Assert.Equal(2, edits.Count);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void DocumentColorDragDoesNotPublishUntilReleaseAndUndoRestoresExactColor()
    {
        using var world = DataWorld.CreateEmpty();
        var doc = world.Document;
        using var history = new CommandManager(doc);
        doc.Add(history);
        var colors = doc.Get<ColorManager>();
        var initial = new Vector4(.6012345f, .2212345f, .3415678f, .2512345f);
        colors.CurrentColor.Value = initial;
        using var panel = new ColorPanel(doc);
        var win = new Window
        {
            Width = 360,
            Height = 470,
            Content = panel,
        };
        try
        {
            win.Show();
            Dispatcher.UIThread.RunJobs();
            var plane = panel
                .GetVisualDescendants()
                .OfType<PickerSurface>()
                .Single(c => c.Name == "ColorPlane");
            Point At(int x, int y) => plane.TranslatePoint(new Point(x, y), win)!.Value;
            win.MouseDown(At(10, 20), MouseButton.Left);
            win.MouseMove(At(110, 100), RawInputModifiers.LeftMouseButton);
            Assert.NotEqual(initial, ((ColorPicker)panel.Content!).Working);
            Assert.Equal(initial, colors.CurrentColor.Value);
            Assert.Equal(0, history.Count);
            win.MouseUp(At(110, 100), MouseButton.Left);
            var picked = colors.CurrentColor.Value;
            Assert.NotEqual(initial, picked);
            Assert.Equal(initial.W, picked.W);
            Assert.Equal(1, history.Count);
            history.Undo();
            Assert.Equal(initial, colors.CurrentColor.Value);
            Assert.Equal(initial, ((ColorPicker)panel.Content!).Working);
        }
        finally
        {
            win.Close();
        }
    }

    [AvaloniaFact]
    public void EscapeRestoresExactOpeningColorIncludingTransparentRgb()
    {
        var remembered = new Vector4(.7123456f, .21f, .43f, 0);
        var button = new ColorPickerButton { Color = remembered };
        var window = new Window
        {
            Width = 600,
            Height = 480,
            Content = new StackPanel { Children = { button } },
        };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var editor = Open();
            editor.ColorText.Focus();
            editor.ColorText.Text = "12345678";
            editor.Focus(); // Leaving the field commits the edit before Escape cancels the popup.
            Assert.NotEqual(remembered, button.Color);

            var root = TopLevel.GetTopLevel(editor)!;
            root.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(window.OpenedPopups);
            Assert.Equal(remembered, button.Color);
        }
        finally
        {
            window.Close();
        }
        ColorPicker Open()
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            return window
                .OpenedPopups.Single()
                .Child!.GetVisualDescendants()
                .OfType<ColorPicker>()
                .Single();
        }
    }

    [AvaloniaFact]
    public void SharedSwatchesAreOrderedUndoableAndNeverBecomeTheDocumentColorOfALayerPicker()
    {
        var doc = AppDocumentManager.Create("First palette");
        var colors = doc.Get<ColorManager>();
        var history = doc.Get<CommandManager>();
        var first = new Vector4(.22345678f, .5f, .1f, 0);
        var second = new Vector4(.3f, .27f, .31f, 1);
        colors.Swatches.Value = [first, second];
        var foreground = colors.CurrentColor.Value;
        var button = new ColorPickerButton { Color = first };
        var window = new Window
        {
            Width = 600,
            Height = 680,
            Content = new StackPanel { Children = { button } },
        };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            PickerSwatches OpenPalette()
            {
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                var swatches = window
                    .OpenedPopups.Single()
                    .Child!.GetVisualDescendants()
                    .OfType<PickerSwatches>()
                    .Single();
                swatches.SavedSection.IsExpanded = true;
                Dispatcher.UIThread.RunJobs();
                return swatches;
            }
            var palette = OpenPalette();
            var saved = palette.Saved;
            saved.Children[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal([second, first], colors.Swatches.Value);
            history.Undo();
            Assert.Equal([first, second], colors.Swatches.Value);
            // Select on press, before releasing the pointer; removal must not select the chip.
            var root = TopLevel.GetTopLevel(saved)!;
            Point OnChip(int index) =>
                saved.Children[index].TranslatePoint(new Point(7, 7), root)!.Value;
            Dispatcher.UIThread.RunJobs();
            var point = OnChip(2);
            root.MouseDown(point, MouseButton.Left);
            Assert.Equal(second, button.Color);
            root.MouseUp(point, MouseButton.Left);
            point = OnChip(1);
            root.MouseDown(point, MouseButton.Right);
            root.MouseUp(point, MouseButton.Right);
            Assert.Equal([second], colors.Swatches.Value);
            Assert.Equal(second, button.Color);
            Assert.Equal(foreground, colors.CurrentColor.Value);
            var newDoc = AppDocumentManager.Create("Second palette");
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(window.OpenedPopups);
            var newPalette = OpenPalette();
            Assert.Single(newPalette.Saved.Children);
            Assert.Empty(newPalette.Recent.Children);
            Assert.Empty(newDoc.Get<ColorManager>().Swatches.Value);
        }
        finally
        {
            window.Close();
            AppDocumentManager.Close();
        }
    }

    [AvaloniaFact]
    public void ImportReplacesOnlySwatchesInOneUndoStepAndAnEmptySourceDoesNotClearThem()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ciallo-swatches-{Guid.NewGuid():N}.ciallo");
        using var source = DataWorld.CreateEmpty();
        using var target = DataWorld.CreateEmpty();
        var doc = target.Document;
        using var history = new CommandManager(doc);
        doc.Add(history);
        var colors = doc.Get<ColorManager>();
        colors.CurrentColor.Value = new(.7f, .4f, .3f, .8f);
        var current = colors.CurrentColor.Value;
        colors.Swatches.Value = [Vector4.One];
        var swatches = new PickerSwatches { CurrentColor = current };
        using var bound = DocumentColorControls.BindSwatches(swatches, doc);
        try
        {
            DuckDbProjectSerializer.Save(source, path);
            swatches.ImportSwatches(DuckDbProjectSerializer.ReadSwatches(path));
            Assert.Equal([Vector4.One], colors.Swatches.Value);
            Assert.Equal(0, history.Count);

            var imported = source.Document.Get<ColorManager>();
            imported.Swatches.Value = [new(.3219876f, 1.25f, 0, 0), new(.6f, .3f, .1f, 1)];
            DuckDbProjectSerializer.Save(source, path);
            swatches.ImportSwatches(DuckDbProjectSerializer.ReadSwatches(path));
            Assert.True(colors.Swatches.Value.SequenceEqual(imported.Swatches.Value));
            Assert.Equal(current, colors.CurrentColor.Value);
            Assert.Equal(1, history.Count);
            history.Undo();
            Assert.Equal([Vector4.One], colors.Swatches.Value);
        }
        finally { File.Delete(path); }
    }

    [AvaloniaFact]
    public void FillRgbAndStrokeMixedChannelsChangeOnlyTheirOwners()
    {
        var doc = AppDocumentManager.Create("Brush color owners");
        try
        {
            var foreground = doc.Get<ColorManager>().CurrentColor;
            var selection = doc.Get<SelectionManager>();
            var fill = selection.WorkingFillBrush.Value.Get<FillBrushSetting>();
            var stroke = selection.WorkingStrokeBrush.Value.Get<StrokeBrushSetting>();
            foreground.Value = new(.199999f, .2f, .4f, .51f);
            fill.FillColor.Value = new(.41f, .2f, .17f, .731234f);
            var history = doc.Get<CommandManager>();
            var translucent = new Vector4(.12345678f, .654321f, .311567f, .04f);
            using var input = new TestToolViewport(doc, ToolId.PaintFill);
            using var panel = new ToolPropertyPanel(doc);
            var window = new Window { Content = panel };
            try
            {
                window.Show(); Dispatcher.UIThread.RunJobs();
                var sidebar = panel.GetVisualDescendants().OfType<DocumentBrushEditor>().Single();
                sidebar.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "UseFillRgb").IsChecked = true;
                sidebar.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "UseFillAlpha").IsChecked = true;
                Dispatcher.UIThread.RunJobs();
                var rgb = sidebar.GetVisualDescendants().OfType<ColorPickerButton>().Single(c => c.IsEffectivelyVisible);
                rgb.SetCurrentValue(ColorPickerButton.ColorProperty, translucent);
                Assert.Equal(translucent.WithAlpha(.731234f), fill.FillColor.Value);
                Assert.Equal(new Vector4(.199999f, .2f, .4f, .51f), foreground.Value);
                var alpha = sidebar.GetVisualDescendants().OfType<NumberSlider>().Single(c => c.IsEffectivelyVisible);
                alpha.SetCurrentValue(NumberSlider.ValueProperty, .4d);
                Assert.Equal(translucent.WithAlpha(.4f), fill.FillColor.Value);
                history.Undo(); // Alpha and RGB are different edits to the same Vector4.
                Assert.Equal(translucent.WithAlpha(.731234f), fill.FillColor.Value);
                history.Undo();
                Assert.Equal(new Vector4(.41f, .2f, .17f, .731234f), fill.FillColor.Value);

                Global.AppPreference.Tools.SelectedTool.Value = ToolId.PaintStroke;
                stroke.ActiveBrushFlags.Value = BrushFlags.UseShapeRgb;
                ColorPickerButton StrokePicker()
                {
                    Dispatcher.UIThread.RunJobs();
                    return panel.GetVisualDescendants().OfType<DocumentBrushEditor>().Single(editor => editor.IsEffectivelyVisible).GetVisualDescendants()
                        .OfType<ColorPickerButton>().Single(c => c.IsEffectivelyVisible);
                }
                var material = stroke.Color.Value;
                StrokePicker().SetCurrentValue(ColorPickerButton.ColorProperty, translucent);
                Assert.Equal(translucent.WithAlpha(.51f), foreground.Value);
                Assert.Equal(material.WithAlpha(.04f), stroke.Color.Value);
                history.Undo();
                Assert.Equal(new Vector4(.199999f, .2f, .4f, .51f), foreground.Value);
                Assert.Equal(material, stroke.Color.Value);
                stroke.ActiveBrushFlags.Value = 0;
                StrokePicker().SetCurrentValue(ColorPickerButton.ColorProperty, translucent);
                Assert.Equal(translucent, stroke.Color.Value);
                Assert.Equal(new Vector4(.199999f, .2f, .4f, .51f), foreground.Value);
                stroke.ActiveBrushFlags.Value = BrushFlags.UseShapeRgb | BrushFlags.UseShapeAlpha;
                history.Undo();
                Assert.Equal(material, stroke.Color.Value);
                Assert.Equal(foreground.Value, StrokePicker().Color);
            }
            finally { window.Close(); }
        }
        finally
        {
            AppDocumentManager.Close();
        }
    }

    [Fact]
    public void PerceptualModeRoundTripsGrayAndChromaticColorsWithoutChangingAlpha()
    {
        var picker = new PickerEditSession();
        foreach (
            var rgb in new[]
            {
                new Vector4(.5f, .5f, .5f, 0),
                new Vector4(.21f, .61f, .44f, .3567f),
            }
        )
        {
            picker.SetColor(rgb);
            var hsl = picker.Hsl;
            picker.SetCylinder(true, hsl);
            Assert.True(Vector4.Distance(rgb, picker.Color) < .00002f);
            Assert.Equal(rgb.W, picker.Color.W);
        }
    }
}
