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
    private CancellationTokenSource? _pending;
    private SimplifyResult? _result;
    private Action? _commit;

    public override void Start(ToolCursor cursor)
    {
        _lifetime = new();
        _display = new SimplifyDisplay(Scene).AddTo(_lifetime);
        Tool.ShowPreview.Skip(1).Subscribe(_ => RefreshDisplay()).AddTo(_lifetime);
        Tool.Comparing.Skip(1).Subscribe(_ => RefreshDisplay()).AddTo(_lifetime);
        Tool.ShowNodes.Skip(1).Subscribe(_ => RefreshDisplay()).AddTo(_lifetime);
        RequestUpdate();
    }

    // Parameter changes keep the last image while waiting. Reentry discards the whole previous version.
    internal async void RequestUpdate()
    {
        _pending?.Cancel();
        using var request = new CancellationTokenSource();
        _pending = request;
        var token = request.Token;
        Tool.CanApply.Value = false;
        Tool.IsUpdating.Value = true;
        try
        {
            if (FirstUpdate) FirstUpdate = false;
            else await Task.Delay(750, token);
            token.ThrowIfCancellationRequested();
            var input = SimplifyResult.Capture(Document, Tool.Scope.Value);
            float tolerance = Tool.Tolerance.Value;
            var result = await Task.Run(() => SimplifyResult.Calculate(input, tolerance, token), token);
            if (token.IsCancellationRequested) return;
            _pending = null;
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
        _pending?.Cancel();
        _pending = null;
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
