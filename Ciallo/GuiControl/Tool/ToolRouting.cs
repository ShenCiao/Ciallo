using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Tool;
using R3;

namespace Ciallo.GuiControl;

// Connect only the input viewport's document and the app's tool selection to the global graph.
internal static class ToolRouting
{
    private static readonly List<DocumentCanvas> Views = [];
    private static readonly CompositeDisposable Bindings = new();
    internal static ToolSelection Selection { get; } = new(AppPreference.ToolSelection);
    internal static DocumentCanvas? CurrentCanvas { get; private set; }
    private static event Action<DocumentCanvas>? CanvasChanged;
    internal static bool IsPlayingOrScrubbing => CurrentCanvas?.Document.Get<SelectionManager>().IsPlayingOrScrubbing.Value == true;

    internal static IDisposable Attach(DocumentCanvas view)
    {
        Views.Add(view);
        if (CurrentCanvas == null) Bind(view);
        return Disposable.Create(() =>
        {
            Views.Remove(view);
            if (CurrentCanvas == view) Bind(Views.LastOrDefault());
        });
    }

    internal static bool AcceptInput(DocumentCanvas view)
    {
        if (view == CurrentCanvas) return true;
        if (InteractionManager.IsCapturing) return false;
        Bind(view);
        return true;
    }

    // The registration follows the input canvas; the resource and its owning interaction stay alive.
    internal static IDisposable OnInputCanvas(Func<DocumentCanvas, IDisposable> attach)
    {
        var registration = attach(CurrentCanvas!);
        void Move(DocumentCanvas canvas) { registration.Dispose(); registration = attach(canvas); }
        CanvasChanged += Move;
        return Disposable.Create(() => { CanvasChanged -= Move; registration.Dispose(); });
    }

    private static void Bind(DocumentCanvas? view)
    {
        if (view != null && CurrentCanvas is { } previous && previous.Document == view.Document)
        {
            // A capture can reach this branch only if its canvas is being detached.
            InteractionManager.Cancel();
            InteractionManager.PointerLeft();
            InteractionManager.ResetCursor();
            CurrentCanvas = view;
            CanvasChanged?.Invoke(view);
            InteractionManager.RequestReentry(Trigger.InputCanvasChanged);
            previous.UpdateCursor();
            view.UpdateCursor();
            return;
        }
        Bindings.Clear();
        InteractionManager.LeaveTool(); // Old state releases the old viewport's resources.
        InteractionManager.ResetCursor();
        Selection.Temporary.Value = null;
        CurrentCanvas = view;
        if (view == null)
        {
            InteractionManager.RequestTool(null, []);
            InteractionManager.DeferEntry(false);
            return;
        }

        var selection = view.Document.Get<SelectionManager>();
        void Resolve()
        {
            var layers = selection.SelectedLayers.Value;
            var tool = selection.IsPlayingOrScrubbing.Value ? null : Selection.Resolve(InteractionManager.States, layers);
            InteractionManager.RequestTool(tool?.AcceptsLayers(layers) == true ? tool : null, layers);
        }
        void LeaveLayerScope()
        {
            if (selection.IsPlayingOrScrubbing.Value || InteractionManager.CurrentTool is ILayerDependent)
                InteractionManager.LeaveTool();
        }
        selection.LeavingLayerScope += LeaveLayerScope;
        selection.LayerScopeChanged += Resolve;
        Disposable.Create(() =>
        {
            selection.LeavingLayerScope -= LeaveLayerScope;
            selection.LayerScopeChanged -= Resolve;
        }).AddTo(Bindings);
        selection.CurrentFrame.Skip(1).Subscribe(_ => InteractionManager.Cancel()).AddTo(Bindings);
        var history = view.Document.Get<CommandManager>();
        history.IsWriting.Subscribe(InteractionManager.DeferEntry).AddTo(Bindings);
        history.VersionChanged.Subscribe(_ => InteractionManager.RequestReentry(Trigger.VersionChanged)).AddTo(Bindings);
        history.HistoryNavigated.Subscribe(_ => InteractionManager.Cancel()).AddTo(Bindings);
        Selection.RequestChanged.Where(_ => !selection.IsPlayingOrScrubbing.Value).Subscribe(_ => Resolve()).AddTo(Bindings);
        Resolve();
    }
}
