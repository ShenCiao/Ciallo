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
    internal DocumentCanvas Canvas { get; }

    internal TestToolViewport(Entity document, ToolId toolId, RepairChoice repair = RepairChoice.GapRepair)
    {
        Global.AppPreference.Tools.SelectedTool.Value = toolId;
        Global.AppPreference.Tools.RepairMethod.Value = repair;
        if (!document.Has<DocumentView>()) document.Add(new DocumentView(document));
        Canvas = new(document);
        _binding = ToolRouter.Attach(Canvas);
    }

    public void Dispose()
    {
        _binding.Dispose();
        Canvas.Dispose();
        _savedTools.CopySettingsTo(Global.AppPreference.Tools);
        _savedTools.Dispose();
    }
}
