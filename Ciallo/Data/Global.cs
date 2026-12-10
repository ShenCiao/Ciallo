global using static Ciallo.Data.Global;

namespace Ciallo.Data;

public static class Global
{
    public static Preference AppPreference { get; } = new();
}
