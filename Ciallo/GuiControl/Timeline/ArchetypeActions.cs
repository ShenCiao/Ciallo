using System.Collections.Immutable;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Localization;
using Frent;

namespace Ciallo.GuiControl;

internal sealed class ArchetypeActions(LayerActions actions, Entity folder, string clicked)
{
    private readonly FolderLayerSetting _setting = folder.Get<FolderLayerSetting>();
    private ImmutableArray<string> RememberedNames => _setting.PreferredNamesForCelSelection.Value;
    
    private ImmutableArray<string> SelectedNames(Entity cel)
    {
        if (cel.IsNull || cel == folder) return [];
        return [.. actions.Selection.SelectedLayers.Value.Where(layer => layer.ParentLayer() == cel)
            .Select(CelLayers.LayerName).Where(folder.Archetypes().ContainsKey).Distinct()];
    }

    private ImmutableArray<string> ContextNames()
    {
        var selected = SelectedNames(folder.Exposed(actions.Frame));
        return selected.Contains(clicked) ? selected : [clicked];
    }

    internal ImmutableArray<ImmutableArray<Entity>> Units()
    {
        var names = ContextNames();
        return [.. folder.Node().Children.Select(c => c.Matches(names)).Where(unit => !unit.IsEmpty)];
    }

    internal void Select(bool toggle)
    {
        ImmutableArray<string> names = [clicked];
        if (toggle && actions.ActiveTrack == folder)
        {
            var cel = folder.Exposed(actions.Frame);
            var matches = cel.Matches([clicked]);
            if (!matches.IsEmpty && actions.Selection.SelectedLayers.Value.Any(LayerOwnership.IsMask))
            {
                var layers = actions.Selection.SelectedLayers.Value;
                var next = layers.Any(matches.Contains) ? layers.RemoveAll(matches.Contains) : layers.AddRange(matches);
                actions.Begin("Select Layers").SelectLayers(next, true).Commit(CommitPolicy.Latest);
                return;
            }
            var selected = SelectedNames(cel);
            names = selected.Contains(clicked) ? selected.Remove(clicked) : selected.Add(clicked);
        }
        actions
            .Begin("Select Cel Child Archetypes")
            .Set(_setting.CelSelection, [])
            .Set(_setting.PreferredNamesForCelSelection, names)
            .Then(b => b.SelectLayers(folder.SelectionAt(actions.Frame)))
            .Commit(CommitPolicy.Latest);
    }

    internal void Rename(string name)
    {
        var cmd = actions.Begin("Rename Cel Child Archetype");
        foreach (var member in folder.Archetypes()[clicked])
            cmd.Set(member.Get<CommonLayerSetting>().Name, name);
        cmd.Set(_setting.CelSelection, [.. _setting.CelSelection.Value.Select(p => p.Name == clicked ? p with { Name = name } : p)])
            .Set(
                _setting.PreferredNamesForCelSelection,
                [.. RememberedNames.Select(n => n == clicked ? name : n).Distinct()]
            )
            .Commit();
    }

    internal void Visible(bool value) => actions.Visible(Units().SelectMany(u => u), value);

    internal void Run(string action, ImmutableArray<ImmutableArray<Entity>> units)
    {
        using var cmd = actions.Begin(action);
        var names = ContextNames();
        var members = units.SelectMany(u => u).ToArray();
        var exposed = folder.Exposed(actions.Frame);
        bool follow = true;
        ImmutableArray<Entity> results = default;
        switch (action)
        {
            case "New Paint Layer":
            case "New Folder Layer":
                string stem = Localizer.Current[
                    action == "New Paint Layer" ? "PaintLayer" : "Folder"
                ];
                string name = stem;
                var groups = folder.Archetypes();
                for (int i = 2; groups.ContainsKey(name); ++i)
                    name = $"{stem} {i}";
                foreach (var unit in units)
                {
                    var anchor = unit[0];
                    Entity added;
                    if (action == "New Paint Layer")
                        cmd.AddShapeLayer(out added, anchor.ParentLayer(), anchor.LayerIndex() + 1);
                    else
                        cmd.AddFolderLayer(
                            out added,
                            anchor.ParentLayer(),
                            at: anchor.LayerIndex() + 1
                        );
                    cmd.Set(added.Get<CommonLayerSetting>().Name, name);
                }
                names = [name];
                break;
            case "Delete Layers":
                follow = actions.ActiveTrack == folder;
                names = [.. RememberedNames.Except(names)];
                cmd.Delete(members);
                break;
            case "Merge Layers":
            case "Group Layers":
                var firstNames = units.Select(u => u[0].LayerName()).ToHashSet();
                names = [.. names.Where(firstNames.Contains)];
                foreach (var unit in units)
                {
                    var result =
                        action == "Group Layers" ? actions.Group(cmd, unit)
                        : unit.Length == 1 ? unit[0]
                        : LayerActions.Merge(cmd, unit);
                    if (unit[0].ParentLayer() == exposed)
                        results = [result];
                }
                break;
            case "Split Stroke and Fill":
                foreach (var e in actions.Document.OperationRoots(members).Reverse())
                    LayerActions.Split(cmd, e);
                names = [.. names.Select(n => n + " stroke")];
                break;
            case "Ungroup Folder":
                names =
                [
                    .. names
                        .SelectMany(n => members.Where(e => e.LayerName() == n))
                        .SelectMany(e => e.Node().Children.Reverse())
                        .Select(CelLayers.LayerName)
                        .Distinct(),
                ];
                foreach (var e in actions.Document.OperationRoots(members).Reverse())
                    cmd.Then(b => LayerActions.Ungroup(b, e));
                break;
            case "Wrap Children in Folders":
                foreach (var e in members.SelectMany(e => e.Node().Children))
                    cmd.Then(b =>
                    {
                        LayerActions.Wrap(b, e);
                    });
                break;
        }
        cmd.Set(_setting.CelSelection, []).Set(_setting.PreferredNamesForCelSelection, names);
        if (follow)
            cmd.Then(b =>
                b.SelectLayers(results.IsDefault ? folder.SelectionAt(actions.Frame) : results)
            );
        cmd.Commit();
    }
}
