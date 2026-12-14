using Ciallo.Editor;
using Ciallo.Geometry;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.GuiControl;
using Ciallo.Localization;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class DocumentWindowTests
{
    [AvaloniaFact]
    public void OpeningFromWelcomeAndSwitchingDocumentsMountsTheCurrentColorAndNavigatorPanels()
    {
        var main = new MainWindow { Width = 1200, Height = 800 };
        T Visible<T>() where T : Control => Assert.Single(main.GetVisualDescendants().OfType<T>(), p => p.IsEffectivelyVisible);
        try
        {
            main.Show(); Dispatcher.UIThread.RunJobs();
            Visible<WelcomePanel>();
            var first = AppDocumentManager.Create("First"); Dispatcher.UIThread.RunJobs();
            var color = Visible<ColorPanel>(); var nav = Visible<NavigatorPanel>();
            Assert.Same(first.Get<ColorManager>(), color.DataContext);

            var next = AppDocumentManager.Create("Next"); Dispatcher.UIThread.RunJobs();
            Assert.Same(next.Get<ColorManager>(), Visible<ColorPanel>().DataContext);
            Assert.NotSame(nav, Visible<NavigatorPanel>());
            Assert.Null(TopLevel.GetTopLevel(color)); Assert.Null(TopLevel.GetTopLevel(nav));

            AppDocumentManager.Close(); Dispatcher.UIThread.RunJobs();
            Visible<WelcomePanel>();
            Assert.Empty(main.GetVisualDescendants().OfType<ColorPanel>());
            Assert.Empty(main.GetVisualDescendants().OfType<NavigatorPanel>());
        }
        finally { AppDocumentManager.Close(); main.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void ClosingOnlyLosesEditsWhenExplicitlyDiscarded(bool save)
    {
        var directory = Directory.CreateTempSubdirectory("ciallo-window-");
        var path = Path.Combine(directory.FullName, "Drawing.ciallo");
        var main = new MainWindow();
        try
        {
            main.Show();
            Assert.Equal("Ciallo", main.Title);
            var doc = AppDocumentManager.Create("Untitled");
            Assert.Equal("(*)Untitled - Ciallo", main.Title);
            main.Close();
            var prompt = Assert.Single(main.OwnedWindows);
            main.Close();
            Assert.Same(prompt, Assert.Single(main.OwnedWindows));
            prompt.Close(); // Dismissing the prompt is Cancel, not Discard.
            Dispatcher.UIThread.RunJobs();
            Assert.True(main.IsVisible);

            AppDocumentManager.SaveAs(path);
            Assert.Equal("Drawing - Ciallo", main.Title);
            doc = AppDocumentManager.Reload();
            var size = doc.Get<DocumentSetting>().ArtboardBounds;
            var original = size.Value;
            var edited = new Bounds2D(original.Min, original.Max + original.Size);
            CommandBuffer.Begin(doc, "Resize").Set(size, edited).Commit();
            Assert.Equal("(*)Drawing - Ciallo", main.Title);
            doc.Get<CommandManager>().Undo();
            Assert.Equal("Drawing - Ciallo", main.Title);
            doc.Get<CommandManager>().Redo();
            main.Close();
            var button = Assert.Single(main.OwnedWindows).GetVisualDescendants().OfType<Button>()
                .Single(b => Equals(b.Content, Localizer.Current[save ? "Save" : "Discard"]));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.False(main.IsVisible);
            using var reopened = DuckDbProjectSerializer.Load(path);
            Assert.Equal(save ? edited : original, reopened.Document.Get<DocumentSetting>().ArtboardBounds.Value);
        }
        finally { AppDocumentManager.Close(); main.Close(); directory.Delete(recursive: true); }
    }
}
