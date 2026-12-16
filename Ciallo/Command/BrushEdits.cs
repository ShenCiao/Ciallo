using Ciallo.Data;
using Frent;

namespace Ciallo.Command;

internal static class BrushEdits
{
    internal static void ToggleVisibility(Entity document, Entity brush)
    {
        var visible = brush.Get<CommonBrushSetting>().IsVisible;
        using var cmd = CommandBuffer.Begin(document, "Toggle brush visibility");
        cmd.Set(visible, !visible.Value).Commit(CommitPolicy.Group("Brush visibility"));
    }

    internal static void ShowAll(Entity document)
    {
        var brushes = document.Get<BrushManager>();
        using var cmd = CommandBuffer.Begin(document, "Show all brushes");
        foreach (var brush in brushes.StrokeBrushes.Concat(brushes.FillBrushes))
            Reveal(cmd, brush);
        cmd.Commit();
    }

    internal static void Reveal(CommandBuffer cmd, Entity brush)
    {
        if (brush.IsNull) return; // An unassigned fill uses the built-in hint material.
        var visible = brush.Get<CommonBrushSetting>().IsVisible;
        if (!visible.Value) cmd.Set(visible, true);
    }

    internal static Entity AddDocumentStrokeBrush(Entity document, StrokeBrushSetting source, int at = -1)
    {
        var palette = document.Get<BrushManager>().StrokeBrushes;
        using var cmd = CommandBuffer.Begin(document, "Add document brush");
        cmd.AddStrokeBrush(out var brush, at: at, source: source);
        cmd.Set(brush.Get<StrokeBrushSetting>().Name, UniqueName(source.Name.Value, palette.Select(b => b.Get<StrokeBrushSetting>().Name.Value)))
            .Set(document.Get<SelectionManager>().WorkingStrokeBrush, brush).Commit();
        return brush;
    }

    internal static string UniqueName(string name, IEnumerable<string> names)
    {
        var used = names.ToHashSet();
        if (!used.Contains(name)) return name;
        int i = 2;
        while (used.Contains($"{name} ({i})")) i++;
        return $"{name} ({i})";
    }

    internal static void Replace(CommandBuffer command, StrokeBrushSetting target, StrokeBrushSetting source)
    {
        command.Set(target.Name, source.Name.Value);
        command.Set(target.Color, source.Color.Value);
        command.Set(target.ActiveBrushFlags, source.ActiveBrushFlags.Value);
        command.Set(target.BlendMode, source.BlendMode.Value);
        command.Set(target.IndependentRadius, source.IndependentRadius.Value);
        command.Set(target.Pressure2RadiusCurve, source.Pressure2RadiusCurve.Value);
        command.Set(target.RenderingType, source.RenderingType.Value);
        command.Set(target.Pressure2FlowCurve, source.Pressure2FlowCurve.Value);
        command.Set(target.DashLength, source.DashLength.Value);
        command.Set(target.GapLength, source.GapLength.Value);
        command.Set(target.DashForwardSpeed, source.DashForwardSpeed.Value);
        command.Set(target.ActiveStampFlags, source.ActiveStampFlags.Value);
        command.Set(target.StampInterval, source.StampInterval.Value);
        command.Set(target.StampTexture, source.StampTexture.Value);
        command.Set(target.DiskOpacityCurve, source.DiskOpacityCurve.Value);
        command.Set(target.StampRotation, source.StampRotation.Value);
        command.Set(target.MaskTexture, source.MaskTexture.Value);
        command.Set(target.RotationNoiseAmplitude, source.RotationNoiseAmplitude.Value);
        command.Set(target.FalloffCurve, source.FalloffCurve.Value);
        command.Set(target.AlphaDensity, source.AlphaDensity.Value);
    }
}
