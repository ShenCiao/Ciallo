using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Ciallo.Rendering;
using Ciallo.UserData;

namespace Ciallo.CommandLine;

internal static class StartupOutput
{
#if SATORI_GC
    private const string PackagedGc = "Satori";
#else
    private const string PackagedGc = ".NET default";
#endif
#if DEBUG
    private const string Zafiro = "enabled (TCP)";
#else
    private const string Zafiro = "not included";
#endif

    public static void PrintDebugInfo(string graphics, bool factoryStartup) =>
        Console.WriteLine($"""
            Ciallo {AppVersion.Build}
            Configuration: {typeof(StartupOutput).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration}
            Execution: {(RuntimeFeature.IsDynamicCodeSupported ? "JIT" : "Native AOT")}
            Packaged GC: {PackagedGc}
            Zafiro: {Zafiro}
            OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})
            Runtime: {RuntimeInformation.FrameworkDescription} ({RuntimeInformation.ProcessArchitecture})
            Graphics: {graphics}
            User data: {AppPaths.UserDataDirectory}
            Preferences: {AppPaths.PreferenceFile}
            Factory startup: {factoryStartup}
            """);

    // WinExe has no console by default. Leave inherited redirected streams alone.
    public static void ConnectParentConsole()
    {
        if (OperatingSystem.IsWindows() && GetStdHandle(-11) is 0 or -1 && GetStdHandle(-12) is 0 or -1)
            AttachConsole(uint.MaxValue);
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern nint GetStdHandle(int handle);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool AttachConsole(uint processId);
}
