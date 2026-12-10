using Avalonia;
using Avalonia.Threading;
using Ciallo.CommandLine;
using Ciallo.Localization;
using Ciallo.Rendering;
using System.Runtime.ExceptionServices;
#if DEBUG
using Zafiro.Avalonia.Mcp.AppHost;
using Zafiro.Avalonia.Mcp.AppHost.Transport;
#endif

namespace Ciallo;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length != 0) StartupOutput.ConnectParentConsole();
        return StartupOptions.Invoke(args, options => RunDesktop(options, args));
    }

    private static int RunDesktop(StartupOptions options, string[] args)
    {
        using var validation = options.Dx11Validation ? new Diagnostics.Dx11Validation(options.Dx11BreakOnError) : null;
        using var framePacing = OperatingSystem.IsWindows() ? new WindowsFramePacing() : null;
        using var scheduling = OperatingSystem.IsWindows() ? new WindowsGameScheduling() : null;
        return CreateBuilder(options).StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => CreateBuilder(new());

    private static AppBuilder CreateBuilder(StartupOptions options)
    {
        var builder = AppBuilder.Configure(() => new App(options))
            .UsePlatformDetect()
            .With(UIFonts.Options)
            .UseCialloGraphics()
            .UseR3(static error => Dispatcher.UIThread.Post(() => ExceptionDispatchInfo.Throw(error)));
        Avalonia.Logging.Logger.Sink = new Diagnostics.AvaloniaLog();
#if DEBUG
        builder.UseMcpDiagnostics(options => options.Transport = TransportKind.Tcp);
#endif
        return builder;
    }
}
