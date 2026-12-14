using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Serilog;
using Serilog.Formatting.Compact;
using Ciallo.UserData;

namespace Ciallo.Diagnostics;

internal static class AppLog
{
    internal static string DirectoryPath => Path.Combine(AppPaths.UserDataDirectory, "logs");
    internal static readonly string Session = Guid.NewGuid().ToString("N");
    private static readonly Queue<string> Recent = new(96);
    private static bool _started;
    internal static bool Validation { get; private set; }
    private static long _traceUntil;
    private static int _traceViewport;
    internal static bool Tracing
    {
        get
        {
            long until = Volatile.Read(ref _traceUntil);
            if (until == 0) return false;
            if (Stopwatch.GetTimestamp() < until) return true;
            Interlocked.CompareExchange(ref _traceUntil, 0, until);
            return false;
        }
    }
    internal static void TraceForOneMinute(int viewportId)
    {
        Volatile.Write(ref _traceViewport, viewportId);
        Volatile.Write(ref _traceUntil, Stopwatch.GetTimestamp() + Stopwatch.Frequency * 60);
        Log.Information("RenderTraceStarted {ViewportId} {DurationSeconds}", viewportId, 60);
    }
    internal static bool TraceView(int id)
    {
        if (!Tracing) return false;
        int selected = Volatile.Read(ref _traceViewport);
        return selected == 0 || selected == id;
    }
    internal static string Graphics => Volatile.Read(ref _graphics);
    private static string _graphics = "Not initialized";

    internal static void Start(string mode, bool trace, int viewport, bool validation)
    {
        Serilog.Debugging.SelfLog.Enable(message => Console.Error.WriteLine(message));
        Log.Logger = new LoggerConfiguration().Enrich.FromLogContext().Enrich.WithProperty("Session", Session).WriteTo.File(new CompactJsonFormatter(),
            Path.Combine(DirectoryPath, "ciallo-.clef"), rollingInterval: RollingInterval.Day, shared: true,
            rollOnFileSizeLimit: true, fileSizeLimitBytes: 4 * 1024 * 1024, retainedFileCountLimit: 16).CreateLogger();
        _started = true;
        Validation = validation;
        AppDomain.CurrentDomain.UnhandledException += Unhandled;
        TaskScheduler.UnobservedTaskException += Unobserved;
        Log.ForContext("Lifecycle", "Start").ForContext("ProcessId", Environment.ProcessId).Information("SessionStarted {Mode} {Build} {OS} {Architecture} {Runtime} {RenderTrace} {VulkanValidation}",
            mode, AppVersion.Build, RuntimeInformation.OSDescription, RuntimeInformation.ProcessArchitecture,
            RuntimeInformation.FrameworkDescription, trace, validation);
        if (trace) TraceForOneMinute(viewport);
    }

    internal static void Stop(int exitCode)
    {
        Log.ForContext("Lifecycle", "End").Information("SessionEnded {ExitCode}", exitCode);
        AppDomain.CurrentDomain.UnhandledException -= Unhandled;
        TaskScheduler.UnobservedTaskException -= Unobserved;
        _started = false;
        Volatile.Write(ref _traceUntil, 0);
        Log.CloseAndFlush();
    }

    private sealed class Failure { internal readonly Guid Id = Guid.NewGuid(); internal int Written; }
    private static readonly ConditionalWeakTable<Exception, Failure> Failures = new();
    private static readonly string[] NativeErrorFields = ["GpuOperation", "VkResult", "MetalDomain", "MetalCode"];
    internal static void Failed(Exception error, ILogger log, string stage)
    {
        foreach (string key in NativeErrorFields)
            if (error.Data.Contains(key)) log = log.ForContext(key, error.Data[key]);
        var failure = Failures.GetOrCreateValue(error);
        bool first = Interlocked.Exchange(ref failure.Written, 1) == 0;
        log.ForContext("ManagedThreadId", Environment.CurrentManagedThreadId).Error(first ? error : null, "Failure {Stage} {FailureId} {ErrorType}", stage, failure.Id, error.GetType().Name);
        Remember($"{stage} failed: {error.GetType().Name} ({failure.Id:N})");
    }
    private static void Unhandled(object sender, UnhandledExceptionEventArgs args)
    {
        var error = (Exception)args.ExceptionObject;
        Failed(error, Log.Logger, "UnhandledException");
        Log.ForContext("Lifecycle", "Crash").Fatal("ProcessCrashed {Renderer} {RecentEvents}", Graphics, Summary());
    }
    private static void Unobserved(object? sender, UnobservedTaskExceptionEventArgs args) =>
        Log.Error(args.Exception, "TaskUnobserved");

    internal static void DeviceStarting(string backend, string mode)
    {
        Volatile.Write(ref _graphics, $"Initializing {backend} ({mode})");
        Log.Information("DeviceStarting {Backend} {DeviceMode}", backend, mode);
    }
    internal static void DeviceReady(Rendering.SharedGraphicsDevice device, string mode)
    {
        Volatile.Write(ref _graphics, $"{device.Api} / {device.AdapterName} ({mode})");
        Log.Information("DeviceReady {Backend} {Adapter} {DeviceMode}", device.Api, device.AdapterName, mode);
    }

    // Only pass application-defined labels and numbers here. This is the clipboard-safe timeline.
    internal static void Remember(string text)
    {
        if (!_started) return;
        lock (Recent)
        {
            if (Recent.Count == 96) Recent.Dequeue();
            Recent.Enqueue($"{DateTime.UtcNow:HH:mm:ss.fff}Z {text}");
        }
    }
    internal static string Summary() { lock (Recent) return string.Join('\n', Recent); }

    internal static void Interaction(string action, string state)
    {
        if (!_started) return;
        Remember($"{action} {state}");
        if (Tracing) Log.Information("InteractionChanged {Action} {State}", action, state);
    }

    // Command names are caller-supplied. The shareable report includes only these product labels;
    // detailed local tracing retains the history label itself.
    private static string ReportAction(string? label) => label switch {
        "Paint stroke" or "Paint fill" or "Bucket fill" or "Trim" or "Liquify" or "Transform image"
            or "Transform selection" or "Deform selection" or "Rename Layer" or "Move Layers" => label,
        _ => "Edit" };

    internal static void History(string action, string? command, long historyId, long version, bool joined)
    {
        if (!_started) return;
        Remember($"{action}: {ReportAction(command)} (history {historyId}, version {version}, merged {joined})");
        if (Tracing) Log.Information("HistoryChanged {Action} {Command} {HistoryId} {Version} {Merged}", action, command, historyId, version, joined);
    }

    // These are infrequent user/file operations, not paint-loop scopes. Preserve the original exception.
    internal static T Operation<T>(string operation, Func<T> work, ILogger? context = null)
    {
        using var scope = Serilog.Context.LogContext.PushProperty("OperationId", Guid.NewGuid());
        var log = (context ?? Log.Logger).ForContext("Operation", operation);
        var start = Stopwatch.GetTimestamp();
        log.Information("OperationStarted");
        try
        {
            T result = work();
            log.Information("OperationCompleted {ElapsedMs}", Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            Remember($"{operation} completed");
            return result;
        }
        catch (Exception error)
        {
            Failed(error, log.ForContext("ElapsedMs", Stopwatch.GetElapsedTime(start).TotalMilliseconds), operation);
            throw;
        }
    }
    internal static void Operation(string operation, Action work, ILogger? context = null) =>
        Operation(operation, () => { work(); return true; }, context);
}
