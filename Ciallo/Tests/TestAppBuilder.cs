using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using System.Runtime.ExceptionServices;

[assembly: AvaloniaTestApplication(typeof(Ciallo.Tests.TestAppBuilder))]

namespace Ciallo.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions())
        .UseR3(static error => Dispatcher.UIThread.Post(() => ExceptionDispatchInfo.Throw(error)));
}
