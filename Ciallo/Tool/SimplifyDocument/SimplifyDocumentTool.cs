using System.Runtime.Serialization;
using Ciallo.Data;
using Ciallo.GuiControl;
using Ciallo.Input;
using R3;

namespace Ciallo.Tool;

public enum SimplifyScope { Document, CurrentFrame, SelectedLayers }

[RegisterState, DataContract]
internal sealed partial class SimplifyDocumentTool : InteractionScope
{
    [Substate] internal SimplifyPreview Preview = null!;
    private static SelectionManager Selection => Document.Get<SelectionManager>();
    private static Trigger Confirm => Trigger.Press(AppHotkeys.Interaction.Confirm);
    private static Trigger Dismiss => Trigger.Press(AppHotkeys.Interaction.Cancel);

    [DataMember] public BindableReactiveProperty<SimplifyScope> Scope { get; } = new(SimplifyScope.Document);
    [DataMember] public BindableReactiveProperty<float> Tolerance { get; } = new(.5f);
    internal override bool IsValid => Enum.IsDefined(Scope.Value) && float.IsFinite(Tolerance.Value) && Tolerance.Value > 0;

    public BindableReactiveProperty<bool> ShowPreview { get; } = new(true);
    public BindableReactiveProperty<bool> ShowNodes { get; } = new(false);
    public BindableReactiveProperty<bool> Comparing { get; } = new(false);
    public BindableReactiveProperty<bool> IsUpdating { get; } = new(false);
    public BindableReactiveProperty<bool> CanApply { get; } = new(false);
    public BindableReactiveProperty<SimplifyStatistics> Statistics { get; } = new(default);

    protected override void OnActivated()
    {
        ShowPreview.Value = true;
        ShowNodes.Value = Comparing.Value = false;
        Preview.FirstUpdate = true;
    }

    public override void ConfigureStateMachine(InteractionMachine sm)
    {
        sm.Configure(this).InitialTransition(Preview);
        sm.Configure(Preview)
            .PermitReentry(Trigger.VersionChanged)
            .PermitReentry(() => Selection.CurrentFrame)
            .PermitReentry(() => Selection.SelectedLayers)
            .InternalTransition(Trigger.ToolParametersChanged, _ => Preview.RequestUpdate())
            .InternalTransitionIf(Confirm, _ => CanApply.Value, Preview.Accept)
            .InternalTransition(Dismiss, _ => ToolRouter.ExitTemporary());
    }

    public void Apply()
    {
        if (InteractionManager.CanFire(Confirm)) Fire(Confirm);
    }
    public void Cancel() => Fire(Dismiss);
}
