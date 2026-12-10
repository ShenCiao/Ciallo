using System.Reflection;

namespace Ciallo;

internal static class AppVersion
{
    private static readonly Assembly Assembly = typeof(AppVersion).Assembly;
    internal static string Release { get; } = Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
    internal static string Build { get; } = Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .SingleOrDefault(a => a.Key == "GitCommit")?.Value is { } commit ? $"{Release}+{commit}" : Release;
}
