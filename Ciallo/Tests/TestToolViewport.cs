using Ciallo.GuiControl;
using Ciallo.Rendering;
using Ciallo.Tool;
using Ciallo.UserData;
using Frent;

namespace Ciallo.Tests;

internal sealed class TestToolViewport : IDisposable
{
    private readonly IDisposable _binding;
    private readonly ToolPreferences _savedTools = Global.AppPreference.Tools.CopySettingsTo(new());
    private readonly ToolButtonId _button = Global.AppPreference.ToolSelection.Selected.Value;
    private readonly RepairChoice _repair = Global.AppPreference.ToolSelection.Repair.Value;
    internal DocumentCanvas Canvas { get; }

    internal TestToolViewport(Entity document, ToolButtonId button, RepairChoice repair = RepairChoice.GapRepair)
    {
        Global.AppPreference.ToolSelection.Selected.Value = button;
        Global.AppPreference.ToolSelection.Repair.Value = repair;
        if (!document.Has<DocumentView>()) document.Add(new DocumentView(document));
        Canvas = new(document);
        _binding = ToolRouting.Attach(Canvas);
    }

    public void Dispose()
    {
        _binding.Dispose();
        Canvas.Dispose();
        _savedTools.CopySettingsTo(Global.AppPreference.Tools);
        _savedTools.Dispose();
        Global.AppPreference.ToolSelection.Repair.Value = _repair;
        Global.AppPreference.ToolSelection.Selected.Value = _button;
    }
}
