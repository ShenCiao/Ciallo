using System.Collections.Immutable;
using Ciallo.Command;
using Ciallo.Data;
using Frent;
using ObservableCollections;

namespace Ciallo.GuiControl;

internal sealed partial class LayerActions
{
    internal TimelineSetting Timeline => document.Get<TimelineSetting>();

    internal void Navigate(int frame, Entity track = default, bool group = false)
    {
        if (track.IsNull)
            track = ActiveTrack;
        var cmd = Begin("Set Current Frame").Set(Selection.CurrentFrame, frame);
        if (!track.IsNull)
            cmd.SelectLayers(track.SelectionAt(frame));
        cmd.Commit(group ? CommitPolicy.Group("Timeline") : CommitPolicy.Latest);
    }

    internal void Retime(int frame, int delta)
    {
        var cmd = Begin(delta > 0 ? "Insert Frame" : "Delete Frame");
        foreach (var track in document.LayerOrder().Where(CelLayers.IsTrack))
            Shift(cmd, track, frame, delta);
        cmd.Set(Timeline.PlaybackStart, Map(Timeline.PlaybackStart.Value, frame, delta))
            .Set(Timeline.PlaybackEnd, Map(Timeline.PlaybackEnd.Value, frame, delta))
            .Set(Selection.CurrentFrame, Map(Frame, frame, delta))
            .Commit();
    }

    internal static int Map(int key, int frame, int delta) =>
        key < frame ? key
        : delta > 0 ? key + delta
        : Math.Max(frame, key + delta);

    internal static void Shift(CommandBuffer cmd, Entity track, int frame, int delta)
    {
        var map = track.Get<FolderLayerSetting>().Exposures!;
        var mapped = new SortedDictionary<int, Entity>();
        foreach (var (key, cel) in map.Where(p => p.Key >= frame))
            mapped[Map(key, frame, delta)] = cel;
        foreach (var key in map.Keys.Where(k => k >= frame && !mapped.ContainsKey(k)))
            cmd.RemoveKey(map, key);
        foreach (var (key, cel) in mapped)
            cmd.Put(map, key, cel);
    }

    internal void SetBoundary(bool start, int value)
    {
        var cmd = Begin(start ? "Set Playback Start" : "Set Playback End")
            .Set(start ? Timeline.PlaybackStart : Timeline.PlaybackEnd, value);
        int frame = start ? Math.Max(Frame, value) : Math.Min(Frame, value - 1);
        if (frame != Frame)
        {
            cmd.Set(Selection.CurrentFrame, frame);
            if (!ActiveTrack.IsNull)
                cmd.SelectLayers(ActiveTrack.SelectionAt(frame));
        }
        cmd.Commit();
    }

    internal void DuplicateCel(Entity track, int key)
    {
        var map = track.Get<FolderLayerSetting>().Exposures!;
        int frame = FindRhythmicUnoccupiedFrame(map, key);
        string name = GetNewAnimationCelName(map, frame, track.Node().Children.Select(CelLayers.LayerName).ToHashSet());
        using var cmd = Begin("Duplicate Animation Cel");
        var copy = cmd.DuplicateLayer(map[key], track);
        cmd.Set(copy.Get<CommonLayerSetting>().Name, name)
            .Put(map, frame, copy).Set(Selection.CurrentFrame, frame)
            .Then(b => b.SelectLayers(track.SelectionAt(frame))).Commit();
    }

    internal void NewCel(Entity track, int frame, bool replaceBlank = false)
    {
        var setting = track.Get<FolderLayerSetting>();
        var map = setting.Exposures!;
        if (map.ContainsKey(frame) && !(replaceBlank && map[frame] == track))
            frame = FindRhythmicUnoccupiedFrame(map, frame);
        string name = GetNewAnimationCelName(
            map,
            frame,
            track.Node().Children.Select(CelLayers.LayerName).ToHashSet()
        );
        var groups = track.Archetypes();
        var representatives = groups
            .Values.Where(g => track.Node().Children.Count <= 1 || g.Count > 1)
            .Select(g => g.First())
            .OrderBy(e => e.LayerIndex());
        using var cmd = Begin("New Animation Cel");
        cmd.AddFolderLayer(out var cel, track).Set(cel.Get<CommonLayerSetting>().Name, name);
        var template = track.Exposed(Frame);
        if (!template.IsNull && template != track && !template.Mask().IsNull)
            cmd.AddLayerMask(out _, cel, template.Mask());
        var shapes = new Dictionary<string, Entity>();
        var fills = new List<(Entity Source, Entity Copy)>();
        foreach (var source in representatives)
        {
            Entity copy;
            if (source.Has<ShapeLayerSetting>())
            {
                cmd.AddShapeLayer(out copy, cel, copy: source);
                shapes.Add(source.LayerName(), copy);
            }
            else if (source.Has<FolderLayerSetting>())
                cmd.AddFolderLayer(out copy, cel, copy: source);
            else if (source.Has<ImageLayerSetting>())
                cmd.AddImageLayer(out copy, cel, copy: source);
            else
            {
                cmd.AddVectorFillLayer(out copy, cel, copy: source);
                fills.Add((source, copy));
            }
            if (!source.Mask().IsNull) cmd.AddLayerMask(out _, copy, source.Mask());
        }
        foreach (var (source, copy) in fills)
        foreach (var old in source.Get<VectorFillLayerSetting>().ReferenceLayers)
        {
            if (old.ContainingCel().IsNull)
                cmd.Include(copy.Get<VectorFillLayerSetting>().ReferenceLayers, old);
            else if (shapes.TryGetValue(old.LayerName(), out var reference))
                cmd.Include(copy.Get<VectorFillLayerSetting>().ReferenceLayers, reference);
        }
        cmd.Put(map, frame, cel).Set(Selection.CurrentFrame, frame);
        if (groups.Count == 0 && setting.CelSelection.Value.IsEmpty)
            cmd.AddShapeLayer(out var ink, cel).SelectLayers([ink], true);
        else
        {
            if (groups.Count == 0) cmd.AddShapeLayer(cel);
            cmd.Then(b => b.SelectLayers(track.SelectionAt(frame)));
        }
        cmd.Commit();
    }

    internal static int FindRhythmicUnoccupiedFrame(
        ObservableSortedList<int, Entity> exposures,
        int currentFrame
    )
    {
        int currentIndex = exposures.FloorIndex(currentFrame);
        int candidate;

        if (currentIndex > 0)
        {
            int previousFrame = exposures.GetKeyAtIndex(currentIndex - 1);
            candidate = currentFrame + currentFrame - previousFrame;
        }
        else if (currentIndex + 1 < exposures.Count)
        {
            int nextFrame = exposures.GetKeyAtIndex(currentIndex + 1);
            candidate = currentFrame + nextFrame - currentFrame;
        }
        else
        {
            candidate = currentFrame + 1;
        }

        return FindNearestUnoccupiedFrame(exposures, candidate);
    }

    internal static int FindNearestUnoccupiedFrame(
        ObservableSortedList<int, Entity> exposures,
        int candidate
    )
    {
        int floorIndex = exposures.FloorIndex(candidate);
        if (floorIndex < 0 || exposures.GetKeyAtIndex(floorIndex) != candidate)
            return candidate;

        for (int distance = 1; ; distance++)
        {
            long earlier = (long)candidate - distance;
            if (earlier >= int.MinValue && !exposures.ContainsKey((int)earlier))
                return (int)earlier;

            long later = (long)candidate + distance;
            if (later <= int.MaxValue && !exposures.ContainsKey((int)later))
                return (int)later;
        }
    }

    internal static string GetNewAnimationCelName(
        ObservableSortedList<int, Entity> exposures,
        int frame,
        HashSet<string> usedNames
    )
    {
        bool hasPrev = TryGetCelLabelNumber(
            exposures,
            exposures.FloorIndex(frame),
            out int prevNumber
        );
        bool hasNext = TryGetCelLabelNumber(
            exposures,
            exposures.CeilingIndex(frame),
            out int nextNumber
        );

        if (!hasPrev && !hasNext)
            return MakeUniqueNumericName(1, usedNames);

        if (hasPrev && !hasNext)
            return MakeUniqueNumericName(prevNumber + 1, usedNames);

        if (!hasPrev)
            return MakeUniqueNumericName(nextNumber - 1, usedNames);

        int gap = nextNumber - prevNumber;
        if (gap == 1)
            return MakeUniqueSuffixedName(prevNumber, usedNames);

        return MakeUniqueNumericName(prevNumber + 1, usedNames);
    }

    internal static bool TryGetCelLabelNumber(
        ObservableSortedList<int, Entity> exposures,
        int index,
        out int number
    )
    {
        number = 0;
        if (index < 0)
            return false;

        var cel = exposures.GetValueAtIndex(index);
        if (cel.IsTrack())
            return false;

        return TryParseCelLabel(
            cel.Get<CommonLayerSetting>().Name.Value,
            out number,
            out char suffix
        );
    }

    internal static bool TryParseCelLabel(string label, out int number, out char suffix)
    {
        number = 0;
        suffix = '\0';
        if (string.IsNullOrEmpty(label))
            return false;

        int digitCount = 0;
        while (digitCount < label.Length && char.IsDigit(label[digitCount]))
            digitCount++;

        if (digitCount == 0)
            return false;

        if (digitCount == label.Length)
            return int.TryParse(label, out number);

        if (digitCount != label.Length - 1 || label[^1] is < 'a' or > 'z')
            return false;

        suffix = label[^1];
        return int.TryParse(label[..digitCount], out number);
    }

    internal static string MakeUniqueNumericName(int baseNumber, HashSet<string> usedNames)
    {
        for (int number = baseNumber; ; number++)
        {
            string candidate = number.ToString();
            if (!usedNames.Contains(candidate))
                return candidate;

            if (number == int.MaxValue)
                return MakeUniqueFallbackName(baseNumber, usedNames);
        }
    }

    internal static string MakeUniqueSuffixedName(int number, HashSet<string> usedNames)
    {
        for (char suffix = 'a'; suffix <= 'z'; suffix++)
        {
            string candidate = $"{number}{suffix}";
            if (!usedNames.Contains(candidate))
                return candidate;
        }

        return number == int.MaxValue
            ? MakeUniqueFallbackName(number, usedNames)
            : MakeUniqueNumericName(number + 1, usedNames);
    }

    internal static string MakeUniqueFallbackName(int number, HashSet<string> usedNames)
    {
        for (int i = 1; ; i++)
        {
            string candidate = $"{number}_{i}";
            if (!usedNames.Contains(candidate))
                return candidate;
        }
    }
}
