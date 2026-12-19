using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ciallo.Data;
using Frent;
using System.Numerics;
using Ciallo.Geometry;

namespace Ciallo.Rendering;

/// <summary>Export the current frame as a display-only .glb2dim file for the web gallery.</summary>
public static class RenderExchangeExporter
{
    public static void Save(Entity document, string path)
    {
        var size = document.Get<DocumentSetting>().ArtboardBounds.Value.Size;
        var context = Serilog.Log.ForContext("Width", size.X).ForContext("Height", size.Y)
            .ForContext("Frame", document.Get<SelectionManager>().CurrentFrame.Value);
        Diagnostics.AppLog.Operation("Export.glb2dim", () => Write(document, path), context);
    }

    private static void Write(Entity document, string path)
    {
        var bytes = Capture(document);
        var staging = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(staging, bytes);
            File.Move(staging, path, true);
        }
        finally
        {
            if (File.Exists(staging)) File.Delete(staging);
        }
    }

    public static byte[] Capture(Entity document)
    {
        var setting = document.Get<DocumentSetting>();
        var bounds = setting.ArtboardBounds.Value;
        using var capture = new CaptureContext(document.Get<SelectionManager>().CurrentFrame.Value, bounds.Center);
        var nodes = capture.Children(document);
        var size = bounds.Size;
        var header = new JsonObject
        {
            ["version"] = 1, ["profile"] = capture.Profile, ["name"] = setting.Name.Value,
            ["width"] = size.X, ["height"] = size.Y, ["frame"] = capture.Frame, ["colorSpace"] = "linear-srgb",
            ["polygonAA"] = new JsonObject { ["enabled"] = CanvasShaderSettings.FillAA, ["epsilon"] = .01f, ["maxVertexOffsetPixels"] = 10f },
            ["brushes"] = capture.Brushes, ["nodes"] = nodes,
        };
        using var json = new MemoryStream();
        using (var jsonWriter = new Utf8JsonWriter(json)) header.WriteTo(jsonWriter);
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output, Encoding.UTF8, true);
        writer.Write("RIFF"u8);
        writer.Write(0u);
        writer.Write("C2DI"u8);
        WriteChunk(writer, "JSON", json.ToArray());
        WriteChunk(writer, "BIN0", capture.Data.ToArray());
        output.Position = 4;
        writer.Write(checked((uint)(output.Length - 8)));
        return output.ToArray();
    }

    private static void WriteChunk(BinaryWriter writer, string tag, byte[] bytes)
    {
        writer.Write(Encoding.ASCII.GetBytes(tag));
        writer.Write(checked((uint)bytes.Length));
        writer.Write(bytes);
        if ((bytes.Length & 1) != 0) writer.Write((byte)0);
    }

    private sealed class CaptureContext(int frame, Vector2 origin) : IDisposable
    {
        public int Frame { get; } = frame;
        public string Profile { get; private set; } = "ciallo-airbrush-2";
        public MemoryStream Data { get; } = new();
        public JsonArray Brushes { get; } = new();
        private readonly Dictionary<(Entity Brush, Vector4 Color), int> _brushIndices = [];

        private JsonObject Floats(IEnumerable<float> values)
        {
            var offset = checked((int)Data.Position);
            using var writer = new BinaryWriter(Data, Encoding.UTF8, true);
            int count = 0;
            foreach (var value in values)
            {
                if (!float.IsFinite(value)) throw new InvalidDataException("Non-finite render geometry or brush data.");
                writer.Write(value);
                count++;
            }
            return new JsonObject { ["offset"] = offset, ["count"] = count };
        }

        private JsonObject Points(IEnumerable<Vector2> values) => Floats(values.SelectMany(p => new[] { p.X, p.Y }));

        private JsonObject Indices(IEnumerable<int> values)
        {
            var offset = checked((int)Data.Position);
            using var writer = new BinaryWriter(Data, Encoding.UTF8, true);
            int count = 0;
            foreach (var value in values) { writer.Write(checked((uint)value)); count++; }
            return new JsonObject { ["offset"] = offset, ["count"] = count };
        }

        private static JsonArray ColorValues(Vector4 color)
        {
            var linear = color.SrgbToLinear();
            return new JsonArray(linear.X, linear.Y, linear.Z, linear.W);
        }

        private int Brush(Entity entity, Vector4 shapeColor)
        {
            if (entity.IsNull) throw new NotSupportedException("A stroke has no brush. Assign a brush before exporting.");
            var brush = entity.Get<StrokeBrushSetting>();
            var color = brush.ResolveColor(shapeColor);
            if (_brushIndices.TryGetValue((entity, color), out int index)) return index;
            if (brush.RenderingType.Value != BrushRenderingType.Airbrush || brush.ActiveBrushFlags.Value.HasFlag(BrushFlags.Dash))
                throw new NotSupportedException($"Brush '{brush.Name.Value}' is not supported by the current web profile. It supports Airbrush without dashes.");
            index = Brushes.Count;
            _brushIndices.Add((entity, color), index);
            Brushes.Add((JsonNode)new JsonObject
            {
                ["color"] = ColorValues(color),
                ["density"] = brush.AlphaDensity.Value,
                ["pressureFlow"] = brush.ActiveBrushFlags.Value.HasFlag(BrushFlags.Pressure2Flow),
                ["erase"] = brush.BlendMode.Value == BlendMode.Erase,
                // Only mip zero; runtime uses explicit level-zero interpolation.
                ["pressure"] = Floats(StrokeMaterial.BakeCurve(brush.Pressure2FlowCurve.Value)),
                ["falloff"] = Floats(StrokeMaterial.BakeCurve(brush.FalloffCurve.Value)),
            });
            return index;
        }

        public JsonArray Children(Entity parent)
        {
            IEnumerable<Entity> children = parent.Get<LayerTreeNode>().Children;
            if (parent.Has<FolderLayerSetting>())
            {
                var folder = parent.Get<FolderLayerSetting>();
                if (folder.IsCelFolder)
                {
                    var exposed = Entity.Null;
                    foreach (var pair in folder.Exposures!)
                    {
                        if (pair.Key > Frame) break;
                        exposed = pair.Value;
                    }
                    children = exposed.IsNull || exposed == parent ? [] : [exposed];
                }
            }
            var ordered = children.ToArray();
            var result = new JsonArray();
            for (int i = 0; i < ordered.Length; i++)
            {
                var entity = ordered[i];
                if (!entity.Has<CommonLayerSetting>())
                {
                    if (entity.HasVisibleBrush()) result.Add((JsonNode)Draw(entity));
                    continue;
                }
                var setting = entity.Get<CommonLayerSetting>();
                // An orphaned clipped layer has zero coverage, matching PaintPlayback.
                if (setting.ClippingMask.Value) continue;
                int end = i + 1;
                while (end < ordered.Length && ordered[end].Has<CommonLayerSetting>() &&
                       ordered[end].Get<CommonLayerSetting>().ClippingMask.Value) end++;
                int start = i + 1;
                i = end - 1;
                if (setting.Opacity.Value <= 0) continue;

                var clips = new JsonArray();
                for (int j = start; j < end; j++)
                {
                    var clip = ordered[j].Get<CommonLayerSetting>();
                    if (clip.IsVisible.Value && clip.Opacity.Value > 0) clips.Add((JsonNode)Layer(ordered[j]));
                }
                if (clips.Count == 0)
                {
                    if (setting.IsVisible.Value) result.Add((JsonNode)Layer(entity));
                    continue;
                }

                var stack = new JsonObject { ["kind"] = "clip", ["base"] = Layer(entity), ["clips"] = clips };
                if (!setting.IsVisible.Value)
                {
                    Profile = "ciallo-airbrush-3";
                    stack["baseVisible"] = false;
                }
                result.Add((JsonNode)stack);
            }
            return result;
        }

        private JsonObject Layer(Entity entity)
        {
            if (!entity.Has<FolderLayerSetting>() && !entity.Has<ShapeLayerSetting>())
                throw new NotSupportedException($"Layer '{entity.Get<CommonLayerSetting>().Name.Value}' is not supported by the web export profile.");
            var setting = entity.Get<CommonLayerSetting>();
            return new JsonObject
            {
                ["kind"] = "group",
                ["name"] = setting.Name.Value,
                ["opacity"] = setting.Opacity.Value,
                ["blend"] = (int)setting.BlendMode.Value,
                ["children"] = Children(entity),
            };
        }

        private JsonObject Draw(Entity entity)
        {
            var polyline = entity.Get<SampledPolyline>();
            if (entity.Has<StrokeSetting>())
            {
                var setting = entity.Get<StrokeSetting>();
                return new JsonObject
                {
                    ["kind"] = "stroke",
                    ["brush"] = Brush(setting.Brush.Value, entity.Get<ShapeSetting>().Color.Value),
                    ["positions"] = Points(polyline.Positions.Value.Select(p => p - origin)),
                    ["radii"] = Floats(polyline.Radii.Value),
                    ["pressures"] = Floats(polyline.Pressures.Value),
                    ["tilts"] = Points(polyline.Tilts.Value),
                };
            }
            if (entity.Has<FilledPolygonSetting>())
            {
                var brush = entity.Get<FilledPolygonSetting>().BrushE.Value;
                if (brush.IsNull) throw new NotSupportedException("A fill has no brush. Assign a brush before exporting.");
                var triangles = entity.Get<FilledPolygonGeometry>().Mesh.CurrentValue;
                return new JsonObject
                {
                    ["kind"] = "fill",
                    ["color"] = ColorValues(brush.Get<FillBrushSetting>().ResolveColor(entity.Get<ShapeSetting>().Color.Value)),
                    ["positions"] = Points(triangles.Vertices.Select(p => p - origin)),
                    ["indices"] = Indices(triangles.Indices),
                };
            }
            throw new NotSupportedException("This drawing type is not supported by the web export profile.");
        }

        public void Dispose() => Data.Dispose();
    }
}
