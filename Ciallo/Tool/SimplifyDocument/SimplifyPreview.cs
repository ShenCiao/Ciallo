using Avalonia.Threading;
using Ciallo.GuiControl;
using R3;

namespace Ciallo.Tool;

[RegisterState]
internal sealed class SimplifyPreview : Interaction
{
    [StateAccess] internal SimplifyDocumentTool Tool = null!;
    internal bool FirstUpdate;
    private CompositeDisposable _lifetime = null!;
    private SimplifyDisplay _display = null!;
    private DispatcherTimer _debounce = null!;
    private CancellationTokenSource? _running;
    private SimplifyResult? _result;
    private Action? _commit;

    public override void Start(ToolCursor cursor)
    {
        _lifetime = new();
        _debounce = new() { Interval = TimeSpan.FromMilliseconds(750) };
        _debounce.Tick += (_, _) => Calculate();
        _display = new SimplifyDisplay(Scene).AddTo(_lifetime);
        Tool.ShowPreview.Skip(1).Subscribe(_ => RefreshDisplay()).AddTo(_lifetime);
        Tool.Comparing.Skip(1).Subscribe(_ => RefreshDisplay()).AddTo(_lifetime);
        Tool.ShowNodes.Skip(1).Subscribe(_ => RefreshDisplay()).AddTo(_lifetime);
        RequestUpdate();
    }

    // Parameter changes keep the last image while waiting. Reentry discards the whole previous version.
    internal void RequestUpdate()
    {
        CancelUpdate();
        Tool.CanApply.Value = false;
        Tool.IsUpdating.Value = true;
        if (FirstUpdate)
        {
            FirstUpdate = false;
            Calculate();
        }
        else _debounce.Start();
    }

    private void CancelUpdate()
    {
        _debounce.Stop();
        _running?.Cancel();
        _running = null;
    }

    // Resetting the slider timer must not create and cancel an async task per pointer move.
    private async void Calculate()
    {
        _debounce.Stop();
        using var request = new CancellationTokenSource();
        _running = request;
        var token = request.Token;
        try
        {
            var input = SimplifyResult.Capture(Document, Tool.Scope.Value);
            float tolerance = Tool.Tolerance.Value;
            var result = await Task.Run(() => SimplifyResult.Calculate(input, tolerance, token), token);
            if (token.IsCancellationRequested) return;
            _running = null;
            _result = result;
            RefreshDisplay();
            Tool.Statistics.Value = result.Statistics;
            Tool.CanApply.Value = result.Statistics.ResultPoints < result.Statistics.OriginalPoints;
            Tool.IsUpdating.Value = false;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private void RefreshDisplay()
    {
        if (_result != null)
            _display.Show(_result, Tool.ShowPreview.Value && !Tool.Comparing.Value, Tool.ShowNodes.Value);
    }

    internal void Accept()
    {
        var result = _result!;
        var document = Document;
        _commit = () => result.Commit(document);
        ToolRouter.ExitTemporary();
    }

    public override Action? End(ToolCursor cursor)
    {
        CancelUpdate();
        _lifetime.Dispose();
        _display = null!;
        _result = null;
        Tool.CanApply.Value = Tool.IsUpdating.Value = false;
        Tool.Statistics.Value = default;
        var commit = _commit;
        _commit = null;
        return commit;
    }
}
