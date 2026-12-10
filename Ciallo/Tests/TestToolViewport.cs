using Ciallo.Data;
using Ciallo.GuiControl;
using Ciallo.Rendering;
using Frent;
using Newtonsoft.Json;

namespace Ciallo.Tests;

internal sealed class TestToolViewport : IDisposable
{
    private readonly IDisposable _binding;
    private readonly string _savedTools = JsonConvert.SerializeObject(Global.AppPreference.Tools, Preference.JsonOptions);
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
        JsonConvert.PopulateObject(_savedTools, Global.AppPreference.Tools, Preference.JsonOptions);
        Global.AppPreference.ToolSelection.Repair.Value = _repair;
        Global.AppPreference.ToolSelection.Selected.Value = _button;
    }
}
