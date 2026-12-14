using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Ciallo.Data;
using Ciallo.Editor;
using Ciallo.Input;
using Ciallo.Localization;
using Ciallo.UserData;
using Frent;
using ObservableCollections;
using R3;

namespace Ciallo.GuiControl;

public partial class WelcomePanel : UserControl, IDisposable
{
    private readonly CompositeDisposable _subscriptions = new();

    public WelcomePanel()
    {
        InitializeComponent();
        LanguagePicker.ItemsSource = Preference.SupportedLanguages;
        LanguagePicker.ItemTemplate = new FuncDataTemplate<string>((language, _) =>
            language is null ? null : new TextBlock { Text = CultureInfo.GetCultureInfo(language).NativeName, FontFamily = UIFonts.ForLanguage(language) });
        DataContext = AppPreference;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        var recent = AppPreference.RecentFiles.ToNotifyCollectionChanged();
        _subscriptions.Add(recent);
        RecentList.ItemsSource = recent;
        AppPreference.RecentFiles.ObserveCountChanged(notifyCurrentCount: true).Subscribe(count => EmptyRecent.IsVisible = count == 0)
            .AddTo(_subscriptions);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        RecentList.ItemsSource = null;
        _subscriptions.Clear();
        base.OnDetachedFromVisualTree(e);
    }

    public void Dispose()
    {
        _subscriptions.Dispose();
    }

    private void NewDocument(object? sender, RoutedEventArgs e)
    {
        var main = (MainWindow)TopLevel.GetTopLevel(this)!;
        main.EditorCommands[AppHotkeys.File.New].Execute(main);
        OpenError.IsVisible = false;
    }

    private void OpenFile(object? sender, RoutedEventArgs e)
    {
        var main = (MainWindow)TopLevel.GetTopLevel(this)!;
        main.EditorCommands[AppHotkeys.File.Open].Execute(main);
    }

    private async void OpenRecent(object? sender, RoutedEventArgs e)
    {
        var main = (MainWindow)TopLevel.GetTopLevel(this)!;
        await main.RequestOpenDocument((string)((Button)sender!).DataContext!, main);
    }

    internal bool OpenDocument(string path)
    {
        Entity document;
        try { document = AppDocumentManager.Open(path); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
            or ArgumentException or FormatException or NotSupportedException or MessagePack.MessagePackSerializationException or OverflowException)
        {
            OpenError.Text = $"{path}: {ex.Message}";
            Console.Error.WriteLine(OpenError.Text);
            OpenError.IsVisible = true;
            return false;
        }

        OpenError.IsVisible = false;
        AppPreference.RememberProject(document.Get<DocumentSetting>().FilePath);
        return true;
    }

    private void ResetScale(object? sender, RoutedEventArgs e) => AppPreference.UIScale.Value = 1;
    private void RemoveRecent(object? sender, RoutedEventArgs e) => AppPreference.RecentFiles.Remove((string)((Button)sender!).DataContext!);
}
