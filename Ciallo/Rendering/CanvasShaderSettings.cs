using System.Diagnostics;

namespace Ciallo.Rendering;

internal static class CanvasShaderSettings
{
    private static readonly long Start = Stopwatch.GetTimestamp();
    public static float Time => (float)(Stopwatch.GetElapsedTime(Start).TotalSeconds % 3600);
    public static bool FillAA { get; set; } = true;
}
