using Avalonia.Logging;
using Level = Avalonia.Logging.LogEventLevel;

namespace Ciallo.Diagnostics;

internal sealed class AvaloniaLog : ILogSink
{
    public bool IsEnabled(Level level, string area) => level >= Level.Warning;
    public void Log(Level level, string area, object? source, string messageTemplate) => Log(level, area, source, messageTemplate, []);
    public void Log(Level level, string area, object? source, string messageTemplate, params object?[] propertyValues)
    {
        if (!IsEnabled(level, area)) return;
        var severity = level switch { Level.Warning => Serilog.Events.LogEventLevel.Warning,
            Level.Error => Serilog.Events.LogEventLevel.Error, _ => Serilog.Events.LogEventLevel.Fatal };
        Serilog.Log.ForContext("SourceContext", "Avalonia").ForContext("Area", area)
            .ForContext("Control", source?.GetType().Name).Write(severity, messageTemplate, propertyValues);
        if (level >= Level.Error) AppLog.Remember($"Avalonia {area}: {level}");
    }
}
