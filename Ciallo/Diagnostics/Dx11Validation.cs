using System.Runtime.InteropServices;
using Serilog;
using Serilog.Events;
using Vortice.Direct3D11;
using Vortice.Direct3D11.Debug;
using Vortice.DXGI;
using Vortice.DXGI.Debug;

namespace Ciallo.Diagnostics;

// Process-wide DXGI diagnostics and the one borrowed ANGLE device. No per-frame polling.
internal sealed class Dx11Validation : IDisposable
{
    internal static Dx11Validation? Current { get; private set; }
    private readonly IDXGIInfoQueue _dxgi;
    private ID3D11InfoQueue? _device;
    private readonly Timer _timer;
    private readonly object _gate = new();
    private readonly bool _break;
    private ulong _dxgiRead, _deviceRead, _dxgiLost, _deviceLost;

    internal Dx11Validation(bool breakOnError)
    {
        _break = breakOnError;
        var result = DXGI.DXGIGetDebugInterface1(out IDXGIInfoQueue? queue);
        if (result.Failure)
            throw new InvalidOperationException($"DXGI debug interface unavailable (0x{result.Code:X8}). Install the Windows Graphics Tools optional feature.");
        _dxgi = queue!;
        if (_break)
        {
            _dxgi.SetBreakOnSeverity(DXGI.DebugDxgi, InfoQueueMessageSeverity.Corruption, true);
            _dxgi.SetBreakOnSeverity(DXGI.DebugDxgi, InfoQueueMessageSeverity.Error, true);
        }
        AppContext.SetSwitch("Ciallo.Dx11Validation", true);
        _timer = new Timer(_ => Poll(), null, 250, 250);
        Current = this;
    }

    internal void AttachDevice(ID3D11Device device)
    {
        lock (_gate)
        {
            _device = device.QueryInterface<ID3D11InfoQueue>();
            if (_break)
            {
                _device.SetBreakOnSeverity(MessageSeverity.Corruption, true);
                _device.SetBreakOnSeverity(MessageSeverity.Error, true);
            }
            Log.Information("Dx11ValidationEnabled {DeviceCreationFlags} {BreakOnError}", device.CreationFlags, _break);
        }
    }

    private void Poll()
    {
        lock (_gate)
        {
            ReadMessages();
        }
    }

    private void ReadMessages()
    {
        var dxgi = DXGI.DebugDxgi;
        var count = _dxgi.GetNumStoredMessagesAllowedByRetrievalFilters(dxgi);
        for (; _dxgiRead < count; _dxgiRead++)
        {
            var m = _dxgi.GetMessage(dxgi, _dxgiRead);
            Write("DXGI", (int)m.Severity, m.Id, m.Description);
        }
        Dropped("DXGI", _dxgi.GetNumMessagesDiscardedByMessageCountLimit(dxgi), ref _dxgiLost);
        if (_device == null) return; // The factory can issue diagnostics before ANGLE creates the device.
        count = _device.NumStoredMessagesAllowedByRetrievalFilter;
        for (; _deviceRead < count; _deviceRead++)
        {
            var m = _device.GetMessage(_deviceRead);
            Write("D3D11", (int)m.Severity, (int)m.Id, m.Description);
        }
        Dropped("D3D11", _device.NumMessagesDiscardedByMessageCountLimit, ref _deviceLost);
    }

    private static void Write(string api, int severity, int id, string message) =>
        AppLog.Render.Write(severity switch { <= 1 => LogEventLevel.Error, 2 => LogEventLevel.Warning, _ => LogEventLevel.Information },
            "Dx11ValidationMessage {Api} {Severity} {MessageId} {DriverMessage}", api, (MessageSeverity)severity, id, message.TrimEnd('\0'));

    private static void Dropped(string api, ulong total, ref ulong previous)
    {
        if (total == previous) return;
        Log.Warning("Dx11ValidationQueueFull {Api} {DiscardedMessages}", api, total);
        previous = total;
    }

    public void Dispose()
    {
        _timer.DisposeAsync().AsTask().GetAwaiter().GetResult();
        lock (_gate)
        {
            ReadMessages();
            Current = null;
            _device?.Dispose();
            _dxgi.Dispose();
        }
        AppContext.SetSwitch("Ciallo.Dx11Validation", false);
    }

    [DllImport("kernel32.dll", EntryPoint = "IsDebuggerPresent", ExactSpelling = true)]
    internal static extern bool NativeDebuggerAttached();
}
