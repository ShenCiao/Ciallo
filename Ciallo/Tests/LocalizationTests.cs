using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Ciallo.UserData;
using Ciallo.Widget;
using Ciallo.Localization;

namespace Ciallo.Tests;

public sealed class LocalizationTests
{
    [AvaloniaFact]
    public void ChangingLanguageUpdatesMountedAndNewWindowsAndResolvesTheChartFaceFromTheBundle()
    {
        var app = (App)Application.Current!;
        var initial = Localizer.Current.Culture.Name;
        var numeric = CultureInfo.CurrentCulture;
        var label = new TextBlock();
        var chart = new PolylineChart();
        var window = new Window { Content = new StackPanel { Children = { label, chart } } };
        try
        {
            window.Show();
            foreach (var (language, face, sample) in new[]
            {
                ("en", "Noto Sans", "Layers"), ("zh-CN", "Noto Sans SC", "图层"),
                ("ja", "Noto Sans JP", "直す"), ("zh-TW", "Noto Sans TC", "圖層"),
                ("ko", "Noto Sans KR", "레이어"), ("de", "Noto Sans", "Größe"), ("fr", "Noto Sans", "Opacité"),
            })
            {
                app.SetLanguage(language);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(face, label.FontFamily.Name);
                var axis = chart.Plot.Axes.Bottom;
                Assert.Equal(label.FontFamily.Key!.Source.AbsoluteUri, axis.Label.FontName);
                Assert.Equal(axis.Label.FontName, axis.TickLabelStyle.FontName);
                var actual = ScottPlot.Fonts.GetTypeface(axis.Label.FontName, false, false);
                Assert.Equal(face, actual.FamilyName);
                Assert.All(actual.GetGlyphs(sample), glyph => Assert.NotEqual((ushort)0, glyph));
                var dialog = new Window();
                try { dialog.Show(window); Assert.Equal(label.FontFamily, dialog.FontFamily); }
                finally { dialog.Close(); }
                Assert.Equal(numeric, CultureInfo.CurrentCulture);
            }
        }
        finally { window.Close(); app.SetLanguage(initial); }
    }

    [Fact]
    public void EveryOfferedLanguageShipsAllMessagesWithTheirFormatArguments()
    {
        var resources = new ResourceManager("Ciallo.Localization.Strings", typeof(Localizer).Assembly);
        var english = resources.GetResourceSet(CultureInfo.InvariantCulture, true, false)!;
        foreach (var language in Preference.SupportedLanguages.Where(l => l != "en"))
        {
            var culture = CultureInfo.GetCultureInfo(language);
            var messages = resources.GetResourceSet(culture, true, true)!;
            Assert.NotSame(english, messages); // No silent fallback to English for an entire language.
            foreach (DictionaryEntry entry in english)
            {
                var translation = messages.GetString((string)entry.Key);
                Assert.False(string.IsNullOrWhiteSpace(translation), $"{language}: {entry.Key}");
                Assert.Equal(CompositeFormat.Parse((string)entry.Value!).MinimumArgumentCount,
                    CompositeFormat.Parse(translation).MinimumArgumentCount);
            }
        }
    }
}
