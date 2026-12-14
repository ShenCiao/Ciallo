using System.Runtime.InteropServices;
using Ciallo.Rendering;
using Ciallo.UserData;

namespace Ciallo.CommandLine;

internal static class StartupOutput
{
    public static void PrintDebugInfo(string graphics, bool factoryStartup) =>
        Console.WriteLine($"""
            Ciallo {AppVersion.Build}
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
