using Avalonia.Logging;
using System.Diagnostics;
using Level = Avalonia.Logging.LogEventLevel;
using Severity = Serilog.Events.LogEventLevel;

namespace Ciallo.Diagnostics;

internal sealed class AvaloniaLog : ILogSink
{
    // Keep only the last diagnostic, not its source control or exception object.
    private readonly record struct Message(Level Level, string Area, string? Control, string Template);
    private readonly Lock _gate = new();
    private Message _last;
    private string?[] _values = [];
    private readonly Timer _report;
    private long _since, _lastSeen;
    private int _repeats;

    internal AvaloniaLog() => _report = new(_ => { lock (_gate) WriteRepeats(); });

    public bool IsEnabled(Level level, string area) => level >= Level.Warning;
    public void Log(Level level, string area, object? source, string messageTemplate) => Log(level, area, source, messageTemplate, []);
    public void Log(Level level, string area, object? source, string messageTemplate, params object?[] propertyValues)
    {
        if (!IsEnabled(level, area)) return;
        var message = new Message(level, area, source?.GetType().Name, messageTemplate);
        var values = Array.ConvertAll(propertyValues, static value => value?.ToString());
        lock (_gate)
        {
            var now = Stopwatch.GetTimestamp();
            bool consecutive = Stopwatch.GetElapsedTime(_lastSeen, now) < TimeSpan.FromSeconds(1);
            _lastSeen = now;
            if (consecutive && message == _last && values.AsSpan().SequenceEqual(_values))
            {
                if (++_repeats == 1) _report.Change(1000, Timeout.Infinite);
                return;
            }
            WriteRepeats();
            _last = message;
            _values = values;
            _since = now;
            Context.Write(SeverityOf(level), messageTemplate, propertyValues);
            if (level >= Level.Error) AppLog.Remember($"Avalonia {area}: {level}");
        }
    }

    private Serilog.ILogger Context => Serilog.Log.ForContext("SourceContext", "Avalonia")
        .ForContext("Area", _last.Area).ForContext("Control", _last.Control);
    private static Severity SeverityOf(Level level) => level switch
    {
        Level.Warning => Severity.Warning, Level.Error => Severity.Error, _ => Severity.Fatal
    };

    private void WriteRepeats()
    {
        if (_repeats == 0) return;
        Context.Write(SeverityOf(_last.Level), "AvaloniaRepeated {Template} {RepeatCount} {ElapsedMs}",
            _last.Template, _repeats, Stopwatch.GetElapsedTime(_since).TotalMilliseconds);
        _repeats = 0;
        _since = _lastSeen;
    }

    internal void Flush()
    {
        lock (_gate)
        {
            WriteRepeats();
            _last = default;
            _values = [];
        }
    }
}
