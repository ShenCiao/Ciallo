namespace Ciallo.UserData;

public static class AppPaths
{
    private static string? _override;
    public static string UserDataDirectory => _override ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.Create), "Ciallo");

    public static string PreferenceFile => Path.Combine(UserDataDirectory, "Preference.json");
    internal static string WorkspaceLayoutFile => Path.Combine(UserDataDirectory, "WorkspaceLayout.json");
    public static string BrushDirectory => Path.Combine(UserDataDirectory, "Brush");
    public static string MarkerDirectory => Path.Combine(UserDataDirectory, "Marker");
    public static string RecoveryDirectory => Path.Combine(UserDataDirectory, "Recovery");

    internal static void UseDirectory(string directory) => _override = Directory.CreateDirectory(directory).FullName;
}
