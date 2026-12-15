using System.Collections.Immutable;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Tool;
using Frent;
using R3;

namespace Ciallo.GuiControl;

internal delegate InteractionScope TemporaryTool(InteractionGraph graph);

internal static class TemporaryTools
{
    public static readonly TemporaryTool ResizeDocument = graph => graph.ResizeDocumentTool;
    public static readonly TemporaryTool SimplifyDocument = graph => graph.SimplifyDocumentTool;
}

// Connect only the input viewport's document and the app's tool selection to the global graph.
internal static class ToolRouter
{
    private static readonly List<DocumentCanvas> Views = [];
    private static readonly CompositeDisposable Bindings = new();
    private static readonly ReactiveProperty<TemporaryTool?> Temporary = new(null);
    private static ToolPreferences Preferences => AppPreference.Tools;
    internal static ReadOnlyReactiveProperty<(ToolId? Id, TemporaryTool? Temporary)> ActiveTool { get; } =
        Preferences.SelectedTool.CombineLatest(Temporary, (id, temp) => (temp == null ? (ToolId?)id : null, temp))
            .ToReadOnlyReactiveProperty();
    internal static DocumentCanvas? CurrentCanvas { get; private set; }
    private static event Action<DocumentCanvas>? CanvasChanged;
    internal static bool IsPlayingOrScrubbing => CurrentCanvas?.Document.Get<SelectionManager>().IsPlayingOrScrubbing.Value == true;

    internal static void Select(ToolId id)
    {
        if (InteractionManager.IsCapturing) return;
        // The temporary tool masks the preference until the final selection is ready.
        Preferences.SelectedTool.Value = id;
        Temporary.Value = null;
    }

    internal static void Select(TemporaryTool tool)
    {
        if (InteractionManager.IsCapturing) return;
        Temporary.Value = tool;
    }

    internal static void ExitTemporary() => Temporary.Value = null;

    private static InteractionScope? Resolve(InteractionGraph states, ImmutableArray<Entity> layers)
    {
        var active = ActiveTool.CurrentValue;
        if (active.Temporary is { } temporary) return temporary(states);
        if (layers.IsEmpty) return null;
        return active.Id switch
        {
            ToolId.Select => ImageLayerSelectTool.CanHandleLayers(layers) ? states.ImageLayerSelectTool : states.PolylineSelectTool,
            ToolId.PaintStroke => states.PaintStrokeTool,
            ToolId.PaintFill => states.PaintFillTool,
            ToolId.Liquify => states.LiquifyTool,
            ToolId.BucketFill => Preferences.BucketOutput.Value switch
            {
                BucketOutput.Polygon => states.BucketFillTool,
                BucketOutput.Marker => VectorFillTool.CanHandleLayers(layers) ? states.VectorFillTool : states.VectorFillLayerCreationTool,
                _ => throw new ArgumentOutOfRangeException(nameof(Preferences.BucketOutput))
            },
            ToolId.TopologyRepair => Preferences.RepairMethod.Value switch
            {
                RepairChoice.GapRepair => states.GapBridgeTool,
                RepairChoice.Trim => states.TrimTool,
                _ => throw new ArgumentOutOfRangeException(nameof(Preferences.RepairMethod))
            },
            _ => throw new ArgumentOutOfRangeException(nameof(Preferences.SelectedTool))
        };
    }

    internal static void Dispose() => Disposable.Dispose(ActiveTool, Temporary);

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
            InteractionManager.Cancel("CanvasChanged");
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
        Temporary.Value = null;
        CurrentCanvas = view;
        if (view == null)
        {
            InteractionManager.RequestTool(null, []);
            InteractionManager.DeferEntry(false);
            return;
        }

        var selection = view.Document.Get<SelectionManager>();
        void Refresh()
        {
            var layers = selection.SelectedLayers.Value;
            var tool = selection.IsPlayingOrScrubbing.Value ? null : Resolve(InteractionManager.States, layers);
            InteractionManager.RequestTool(tool?.AcceptsLayers(layers) == true ? tool : null, layers);
        }
        void LeaveLayerScope()
        {
            if (selection.IsPlayingOrScrubbing.Value || InteractionManager.CurrentTool is ILayerDependent)
                InteractionManager.LeaveTool();
        }
        selection.LeavingLayerScope += LeaveLayerScope;
        selection.LayerScopeChanged += Refresh;
        Disposable.Create(() =>
        {
            selection.LeavingLayerScope -= LeaveLayerScope;
            selection.LayerScopeChanged -= Refresh;
        }).AddTo(Bindings);
        selection.CurrentFrame.Skip(1).Subscribe(_ => InteractionManager.Cancel("FrameChanged")).AddTo(Bindings);
        var history = view.Document.Get<CommandManager>();
        history.IsWriting.Subscribe(InteractionManager.DeferEntry).AddTo(Bindings);
        history.VersionChanged.Subscribe(_ => InteractionManager.RequestReentry(Trigger.VersionChanged)).AddTo(Bindings);
        history.HistoryNavigated.Subscribe(_ => InteractionManager.Cancel("HistoryNavigated")).AddTo(Bindings);
        // Each branch emits once on selection, then only for its own scope changes.
        ActiveTool.Select(active => active.Id switch
        {
            ToolId.TopologyRepair => Preferences.RepairMethod.AsUnitObservable(),
            ToolId.BucketFill => Preferences.BucketOutput.AsUnitObservable(),
            _ => Observable.Return(Unit.Default)
        }).Switch().Subscribe(_ => Refresh()).AddTo(Bindings);
    }
}
