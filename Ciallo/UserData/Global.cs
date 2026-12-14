global using static Ciallo.UserData.Global;

namespace Ciallo.UserData;

public static class Global
{
    public static Preference AppPreference { get; } = new();
}
