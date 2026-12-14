using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Ciallo.Editor;
using Ciallo.GuiControl;
using Ciallo.UserData;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class DialogPlacementTests
{
    [AvaloniaFact]
    public async Task LibraryReusesItsWindowButNotTheContentsOrTheOtherLayoutsSize()
    {
        var owner = new Window();
        var library = new BrushLibraryDialog();
        owner.Show();
        try
        {
            var shown = library.Open(owner, default);
            Assert.Same(library, Assert.Single(owner.OwnedWindows));
            library.Width = 440;
            library.Position = new(120, 90);
            Dispatcher.UIThread.RunJobs();
            library.Close();
            await shown;
            Assert.False(library.IsVisible);
            Assert.Null(library.Content);
            Assert.Empty(owner.OwnedWindows);

            var doc = AppDocumentManager.Create("Brush dialog test");
            var floating = new Window { Width = 500, Height = 400 };
            floating.Show(owner);
            shown = library.Open(floating, doc);
            Assert.Same(library, Assert.Single(floating.OwnedWindows));
            Assert.Equal(new PixelPoint(120, 90), library.Position);
            Assert.NotEqual(440, library.ClientSize.Width);
            library.Position = new(80, 60);
            floating.Close();
            await shown;
            AppDocumentManager.Close();

            shown = library.Open(owner, default);
            Assert.Equal(new PixelPoint(80, 60), library.Position);
            Assert.Equal(440, library.ClientSize.Width);
            library.Close();
            await shown;
            var unplugged = App.Running.DialogPlacements.Recall(DialogKind.BrushLibrary, []);
            Assert.Null(unplugged.Origin);
            Assert.Equal(440, unplugged.Size!.Value.Width);
        }
        finally { library.Close(); owner.Close(); AppDocumentManager.Close(); }
    }

    [Fact]
    public void RestoreFitsAHighDpiMonitorLeftOfPrimaryWithATaskbar()
    {
        PixelRect area = new(-1600, 40, 1600, 1000);
        Assert.Equal(new PixelPoint(-1360, 220), DialogOrigin.Fit(new(120, 90), area, 2, new(500, 380)));
        Assert.Equal(new PixelPoint(-1600, 80), DialogOrigin.Fit(new(120, 90), area, 2, new(800, 480)));
    }

    [AvaloniaFact]
    public void ClosingMaximizedRestoresBothMaximizedStateAndPreviousNormalBoundsAfterRestart()
    {
        var folder = Directory.CreateTempSubdirectory("ciallo-window-placement-");
        var path = Path.Combine(folder.FullName, "Preference.json");
        try
        {
            using var first = new Preference();
            var window = new Window { Width = 480, Height = 320 };
            MainWindowPlacement.Apply(window, first.MainWindow, null);
            window.Show();
            window.Position = new(120, 70);
            Dispatcher.UIThread.RunJobs();
            // Native windows can deliver maximized geometry before the new state.
            window.Position = new(0, 0);
            window.Width = 800;
            window.Height = 550;
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Render);
            Assert.Equal(new Size(800, 550), window.ClientSize);
            window.WindowState = WindowState.Maximized;
            Dispatcher.UIThread.RunJobs();
            window.Close();
            first.Save(path);

            using var next = new Preference();
            Assert.True(next.TryLoad(path));
            var reopened = new Window();
            MainWindowPlacement.Apply(reopened, next.MainWindow, null);
            Assert.Equal(WindowState.Maximized, reopened.WindowState);
            reopened.Show();
            reopened.WindowState = WindowState.Normal;
            Assert.Equal(new PixelPoint(120, 70), reopened.Position);
            Assert.Equal(new Size(480, 320), reopened.ClientSize);
            reopened.Close();
        }
        finally { folder.Delete(true); }
    }
}
