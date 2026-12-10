using Avalonia.Media;

namespace Ciallo.Localization;

internal static class UIFonts
{
    internal const string AssetRoot = "avares://Ciallo/Localization/Fonts/";
    private static readonly FontFamily Latin = new(AssetRoot + "Latin/NotoSans-*.ttf#Noto Sans");
    private static readonly FontFamily Simplified = Regional("SC"), Traditional = Regional("TC"),
        Japanese = Regional("JP"), Korean = Regional("KR");

    // Layer names and paths can use a different script from the interface.
    internal static FontManagerOptions Options => new()
    {
        FontFallbacks = [new() { FontFamily = Simplified }, new() { FontFamily = Traditional },
            new() { FontFamily = Japanese }, new() { FontFamily = Korean }],
    };

    private static FontFamily Regional(string region) =>
        new($"{AssetRoot}{region}/NotoSans{region}-Regular.otf#Noto Sans {region}");

    internal static FontFamily ForLanguage(string language) => language switch
    {
        "zh-CN" => Simplified,
        "zh-TW" => Traditional,
        "ja" => Japanese,
        "ko" => Korean,
        _ => Latin,
    };
}
