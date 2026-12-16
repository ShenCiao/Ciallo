using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Ciallo.GuiControl;
using System.Collections.Immutable;
using System.Runtime.Serialization;
using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.Input;
using Frent;
using R3;

namespace Ciallo.Tool;

internal sealed record SelectionPopup(PolylineSelectTool Tool) : ToolPopup;

public enum SelectMode
{
    RectTransform,
    BezierDeform,
}

[DataContract, RegisterState]
internal sealed partial class PolylineSelectTool(Func<SelectionManager> getSelection) : InteractionScope, ILayerDependent
{
    public PolylineSelectTool() : this(static () => Document.Get<SelectionManager>()) { }

    [DataMember]
    public BindableReactiveProperty<SelectMode> Mode { get; } = new(SelectMode.RectTransform);

    [DataMember]
    public BindableReactiveProperty<bool> PickByPath { get; } = new(false);

    [DataMember]
    public BindableReactiveProperty<float> PathRadiusPixels { get; } = new(6);

    [DataMember]
    public BindableReactiveProperty<float> SimplificationTolerance { get; } = new(.5f);

    [DataMember]
    public BindableReactiveProperty<float> StrokeRadiusMultiplier { get; } = new(1);
    internal override bool IsValid =>
        Enum.IsDefined(Mode.Value)
        && float.IsFinite(PathRadiusPixels.Value) && PathRadiusPixels.Value >= 0
        && float.IsFinite(SimplificationTolerance.Value)
        && SimplificationTolerance.Value > 0
        && float.IsFinite(StrokeRadiusMultiplier.Value)
        && StrokeRadiusMultiplier.Value > 0;

    public static bool CanHandleLayers(ImmutableArray<Entity> layers) =>
        layers.All(l => l.Has<ShapeLayerSetting>() || l.Has<VectorFillLayerSetting>());

    [Substate]
    internal SelectionHover Hover = null!;

    [Substate]
    internal SelectionDrag Drag = null!;
    internal ShapePicker Picker { get; private set; } = null!;
    internal SelectionManager Selection => getSelection();
    internal ImmutableArray<Entity> Shapes
    {
        get => Selection.SelectedShapes.Value;
        set
        {
            if (Shapes.AsSpan().SequenceEqual(value.AsSpan()))
                return;
            Selection.SelectedShapes.Value = value;
        }
    }
    // User-edited handles survive the handoff between hover and drag, but not leaving the tool.
    internal DeformHandles? Handles { get; set; }
    private CompositeDisposable _lifetime = null!;
    public override StandardCursorType PointerShape => Hover.PointerShape;

    public override void ConfigureStateMachine(InteractionMachine sm)
    {
        sm.Configure(this).InitialTransition(Hover);
        sm.Configure(Hover)
            .PermitReentry(Trigger.VersionChanged)
            .PermitReentry(() => Selection.SelectedShapes)
            .PermitReentry(() => Selection.CurrentFrame)
            .PermitReentry(() => Mode)
            .PermitReentry(() => Selection.WorkingStrokeBrush)
            .PermitReentry(() => Selection.WorkingFillBrush)
            .PermitIf(Trigger.Press(MouseButton.Left), Drag, () => Hover.CanBegin(LatestCursor))
            .InternalTransitionIf(Trigger.Press(MouseButton.Right), _ => Hover.CanBegin(LatestCursor), _ => OpenMenu())
            .InternalTransitionIf(Trigger.Press(AppHotkeys.Edit.Copy), _ => HasSelection, _ => Copy())
            .InternalTransitionIf(Trigger.Press(AppHotkeys.Edit.Cut), _ => HasSelection, _ => Cut())
            .InternalTransition(Trigger.Press(AppHotkeys.Edit.Paste), _ => Paste())
            .InternalTransition(Trigger.Press(AppHotkeys.Edit.Delete), _ => DeleteSelected())
            .InternalTransition(Trigger.Press(AppHotkeys.Edit.SelectAll), _ => SelectAll())
            .InternalTransitionIf(Trigger.Press(AppHotkeys.Edit.Deselect), _ => HasSelection, _ => Deselect())
            .InternalTransition(Trigger.Press(AppHotkeys.Interaction.Cancel), _ => Deselect());
        sm.Configure(Drag)
            .PermitEnd(Trigger.Release(MouseButton.Left), Hover)
            .PermitStandardExits(Hover);
    }

    private void OpenMenu()
    {
        // Right press can pick the first shape, but never replaces an existing selection.
        if (!HasSelection && !Hover.PressHit.Shape.IsNull) Shapes = [Hover.PressHit.Shape];
        RequestPopup(new SelectionPopup(this));
    }

    public void Cut() => WithClipboard(c => Hover.CopyAsync(c, cut: true));
    public void Copy() => WithClipboard(c => Hover.CopyAsync(c, cut: false));
    public void Paste() => WithClipboard(Hover.PasteAsync);

    private static async void WithClipboard(Func<IClipboard, Task> operation)
    {
        var owner = (Window)TopLevel.GetTopLevel(ToolRouter.CurrentCanvas!)!;
        try { await operation(owner.Clipboard!); }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or TimeoutException or IOException)
        {
            Diagnostics.AppLog.Failed(ex, "Selection.Clipboard");
            if (owner.IsVisible) await ShortcutDialogs.Message(owner, ex.Message);
        }
    }

    protected override void OnActivated()
    {
        _lifetime = new();
        Picker = new ShapePicker(Document, SelectedLayers, zoom =>
            PickByPath.Value ? ShapePickMode.Path(PathRadiusPixels.Value, zoom) : ShapePickMode.Coverage).AddTo(_lifetime);
        RegisterHitSource(ShapePicker.Content, HitChannel.Document, Picker.Submit).AddTo(_lifetime);
    }

    internal IEnumerable<Entity> VisibleMarkers => Picker.InPaintOrder().Where(e => e.Has<VectorFillMarkerSetting>());

    public void SelectAll() => Shapes = [.. Picker.InPaintOrder()];

    public void Deselect() => Shapes = [];

    protected override void OnDeactivated()
    {
        _lifetime.Dispose();
        Picker = null!;
        if (!Selection.IsPlayingOrScrubbing.Value)
        {
            Handles = null;
            StrokeBrushes = FillBrushes = [];
            UsedStrokeBrushes = UsedFillBrushes = [];
        }
    }
}
