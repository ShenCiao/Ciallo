using System.Numerics;
using Avalonia.Input;

namespace Ciallo.Tool;

internal readonly record struct ToolCursor(Vector2 Pixel, Vector2 Position, float Pressure, Vector2 TiltDegrees,
    ulong Timestamp, KeyModifiers Modifiers, PointerType Device, PointerPointProperties Properties, int PointerId, int ClickCount);
