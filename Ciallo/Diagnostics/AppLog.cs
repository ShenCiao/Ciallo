using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Serilog;
using Serilog.Formatting.Compact;

namespace Ciallo.Diagnostics;

internal static partial class AppLog
{
    internal static string DirectoryPath { get; private set; } = null!;
    internal static string Session { get; private set; } = null!;
    private static readonly Queue<string> Recent = new(96);
    private static bool _started;
    internal static readonly AvaloniaLog Framework = new();
    private static Lazy<Serilog.Core.Logger> _renderFile = null!;
    internal static ILogger Render => _renderFile.Value;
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

    private static Serilog.Core.Logger FileLogger(string prefix, int files) => new LoggerConfiguration()
        .Enrich.FromLogContext().Enrich.WithProperty("Session", Session)
        .WriteTo.File(new CompactJsonFormatter(), Path.Combine(DirectoryPath, $"{prefix}-.clef"),
            rollingInterval: RollingInterval.Day, shared: true, rollOnFileSizeLimit: true,
            fileSizeLimitBytes: 4 * 1024 * 1024, retainedFileCountLimit: files).CreateLogger();

    internal static void Start(string userDataDirectory, string mode, bool trace, int viewport, bool validation)
    {
        DirectoryPath = Path.Combine(userDataDirectory, "logs");
        Session = Guid.NewGuid().ToString("N");
        _renderFile = new(() => FileLogger("render", 4));
        _input = null;
        Recent.Clear();
        Serilog.Debugging.SelfLog.Enable(message => Console.Error.WriteLine(message));
        Log.Logger = FileLogger("ciallo", 16);
        _started = true;
        Validation = validation;
        AppDomain.CurrentDomain.UnhandledException += Unhandled;
        TaskScheduler.UnobservedTaskException += Unobserved;
        Log.ForContext("Lifecycle", "Start").ForContext("ProcessId", Environment.ProcessId)
            .ForContext("Configuration", typeof(AppLog).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration)
            .ForContext("Avalonia", typeof(Avalonia.Application).Assembly.GetName().Version)
            .Information("SessionStarted {Mode} {Build} {OS} {Architecture} {Runtime} {RenderTrace} {VulkanValidation}",
            mode, AppVersion.Build, RuntimeInformation.OSDescription, RuntimeInformation.ProcessArchitecture,
            RuntimeInformation.FrameworkDescription, trace, validation);
        if (trace) TraceForOneMinute(viewport);
    }

    internal static void Stop(int exitCode)
    {
        FlushHistory();
        Framework.Flush();
        Log.ForContext("Lifecycle", "End").Information("SessionEnded {ExitCode}", exitCode);
        AppDomain.CurrentDomain.UnhandledException -= Unhandled;
        TaskScheduler.UnobservedTaskException -= Unobserved;
        _started = false;
        Volatile.Write(ref _traceUntil, 0);
        if (_renderFile.IsValueCreated) _renderFile.Value.Dispose();
        Log.CloseAndFlush();
    }

    private sealed class Failure { internal readonly Guid Id = Guid.NewGuid(); internal int Written; }
    private static readonly ConditionalWeakTable<Exception, Failure> Failures = new();
    private static readonly string[] NativeErrorFields = ["GpuOperation", "VkResult", "MetalDomain", "MetalCode"];
    internal static void Failed(Exception error, string stage) => Failed(error, Log.Logger, stage);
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
        FlushHistory();
        Framework.Flush();
        var error = (Exception)args.ExceptionObject;
        Failed(error, "UnhandledException");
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
    internal static string Summary()
    {
        FlushHistory();
        lock (Recent) return string.Join('\n', Recent);
    }

    // Only file / user operations get a scope. The same operation ID follows worker tasks.
    internal sealed class OperationLog : IDisposable
    {
        private readonly IDisposable _scope;
        private readonly ILogger _log;
        private readonly string _operation;
        private readonly long _start = Stopwatch.GetTimestamp();

        internal OperationLog(string operation, ILogger? context = null)
        {
            FlushHistory();
            _operation = operation;
            _scope = Serilog.Context.LogContext.PushProperty("OperationId", Guid.NewGuid());
            _log = (context ?? Log.Logger).ForContext("Operation", operation);
            _log.Information("OperationStarted");
        }

        internal void Complete()
        {
            _log.Information("OperationCompleted {ElapsedMs}", Stopwatch.GetElapsedTime(_start).TotalMilliseconds);
            Remember($"{_operation} completed");
        }

        internal void Fail(Exception error) => Failed(error,
            _log.ForContext("ElapsedMs", Stopwatch.GetElapsedTime(_start).TotalMilliseconds), _operation);
        public void Dispose() => _scope.Dispose();
    }

    internal static T Operation<T>(string operation, Func<T> work, ILogger? context = null)
    {
        using var log = new OperationLog(operation, context);
        try
        {
            T result = work();
            log.Complete();
            return result;
        }
        catch (Exception error) { log.Fail(error); throw; }
    }
    internal static void Operation(string operation, Action work, ILogger? context = null) =>
        Operation(operation, () => { work(); return true; }, context);
}
