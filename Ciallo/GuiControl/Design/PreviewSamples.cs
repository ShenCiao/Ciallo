using Avalonia;
using Avalonia.Media;
using Ciallo.Data;
using Ciallo.Prefab;

namespace Ciallo.GuiControl;

internal static class PreviewSamples
{
    // A standalone template has no input viewport. Its selection belongs to this preview alone.
    public static Tool.PolylineSelectTool SelectionTool
    {
        get { var selection = new SelectionManager(); return new(() => selection); }
    }
    public static ToolSelection RepairTool => new(new() { Selected = { Value = Tool.ToolButtonId.TopologyRepair } });

    internal static BrushChoice[] SampleBrushes => [SampleBrush, new(default, default, new("Soft pencil")), new(default, default, new("Ink wash"))];
    public static BrushChoice SampleBrush => new(default, default, new("Graphite round"));

    internal static IImage StrokeImage { get; } = DrawStroke();

    private static DrawingImage DrawStroke()
    {
        var size = BrushPrefab.SampleSize;
        var drawing = new DrawingGroup();
        using (var dc = drawing.Open())
        {
            dc.FillRectangle(Brushes.Transparent, new Rect(0, 0, size.Width, size.Height));
            using (dc.PushTransform(Matrix.CreateScale(size.Width, size.Height)))
                dc.DrawGeometry(Brushes.Black, null, StreamGeometry.Parse("M0.06,0.62 C0.34,0.05 0.55,0.82 0.95,0.33 C0.63,1.1 0.43,0.30 0.06,0.62 Z"));
        }
        return new DrawingImage(drawing);
    }
}
