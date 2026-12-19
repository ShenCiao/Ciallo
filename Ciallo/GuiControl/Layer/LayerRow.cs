using System.Collections.Immutable;
using Ciallo.Localization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Ciallo.Data;
using Ciallo.Widget;
using Frent;

namespace Ciallo.GuiControl;

internal sealed class LayerRow : Grid
{
    private static readonly FuncValueConverter<Rect, GridLength> HeaderColumn = new(bounds => new GridLength(bounds.X));
    private readonly LayerTree _tree;
    private LayerActions Actions => _tree.Panels.Actions;
    internal readonly Entity Layer;
    internal Entity Representative;
    internal readonly string? Archetype;
    private readonly ArchetypeActions? _batch;
    internal int Depth;
    private readonly LayerBlock _block = new();
    private readonly TimelineLane? _lane;
    private readonly Border _primaryHighlight = new() { Classes = { "primaryHighlight" }, IsHitTestVisible = false };
    private TextBox? _editor;

    internal LayerRow(LayerTree tree, Entity layer, string? archetype = null)
    {
        _tree = tree;
        Layer = Representative = layer;
        Archetype = archetype;
        ClipToBounds = true;
        if (archetype != null)
            _batch = new(Actions, layer, archetype);
        Children.Add(_block);
        _block.Eye.Click += (_, _) =>
        {
            bool value = !Representative.Get<CommonLayerSetting>().IsVisible.Value;
            if (_batch != null)
                _batch.Visible(value);
            else
                Actions.Visible(Actions.Context(Layer), value);
        };
        KeyModifiers maskModifiers = KeyModifiers.None;
        _block.Mask.AddHandler(PointerPressedEvent, (_, e) => maskModifiers = e.KeyModifiers,
            Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _block.Mask.Click += (_, _) =>
        {
            tree.Select(this, true, maskModifiers);
            maskModifiers = KeyModifiers.None;
        };
        _block.Mask.ContextRequested += (_, e) =>
        {
            var menu = _block.CreateMenu("MaskMenu", new MaskMenuActions(Actions, SelectionTarget(true)));
            menu.Open(_block.Mask);
            e.Handled = true;
        };
        _block.Working.Click += (_, _) => Select(true);
        _block.Fold.Click += (_, _) =>
        {
            var f = Layer.Get<FolderLayerSetting>();
            f.IsExpanded.Value = !f.IsExpanded.Value;
        };
        _block.NameArea.PointerPressed += (_, e) =>
        {
            if (_editor != null)
                return;
            var buttons = e.GetCurrentPoint(_block.NameArea).Properties;
            if (buttons.IsRightButtonPressed)
            {
                ShowMenu();
                e.Handled = true;
            }
            else if (buttons.IsLeftButtonPressed)
            {
                if (e.ClickCount == 2)
                {
                    Rename();
                    e.Handled = true;
                }
                else
                    _tree.Press(this, e);
            }
        };
        if (tree.IsTimeline)
        {
            ColumnDefinitions = new("Auto,*");
            ColumnDefinitions[0].Bind(ColumnDefinition.WidthProperty, CompiledBinding.Create(
                (Decorator ruler) => ruler.Bounds, source: tree.Panels.Timeline.RulerHost, converter: HeaderColumn));
            if (archetype == null && layer.IsTrack())
            {
                _lane = new(tree.Panels, layer);
                SetColumn(_lane, 1);
                Children.Add(_lane);
            }
            SetColumn(_primaryHighlight, 1);
        }
        Children.Add(_primaryHighlight);
    }

    internal Entity SelectionTarget(bool mask)
    {
        var layer = Archetype == null ? Layer : Layer.Exposed(Actions.Frame).Matches([Archetype]).FirstOrDefault();
        return !mask || layer.IsNull ? layer : layer.Mask();
    }

    internal void Select(bool toggle)
    {
        if (_batch != null)
            _batch.Select(toggle);
        else
            Actions.Select(Layer, toggle);
    }

    internal double IndentStartAt(int depth) =>
        _block.Indent.TranslatePoint(new Point(depth * _block.Indent.IndentWidth, 0), this)!.Value.X;

    internal void SyncSelection()
    {
        bool selected,
            primary,
            available = true;
        if (Archetype != null)
        {
            if (Actions.Selection.IsPlayingOrScrubbing.Value) return;
            var cel = Layer.Exposed(_tree.Panels.Timeline.Display.Frame);
            var matches = cel.Matches([Archetype]);
            available = !matches.IsEmpty;
            selected = matches.Any(Actions.Selection.SelectedLayers.Value.Contains);
            primary = matches.Contains(Actions.Selection.PrimaryLayer);
        }
        else
        {
            selected = Actions.Selection.SelectedLayers.Value.Contains(Layer);
            primary = Actions.Selection.PrimaryLayer == Layer;
        }
        var mask = SelectionTarget(true);
        _block.Mask.IsVisible = !mask.IsNull;
        if (!mask.IsNull)
        {
            var settings = mask.Get<LayerMaskSetting>();
            _block.Mask.Classes.Set("chosen", Actions.Selection.SelectedLayers.Value.Contains(mask));
            _block.Mask.Classes.Set("inverted", settings.Invert.Value);
            _block.MaskIcon.Opacity = settings.Enabled.Value ? 1 : .45;
        }
        _primaryHighlight.IsVisible = _tree.IsTimeline ? _lane != null && Layer == Actions.ActiveTrack : primary;
        _block.Classes.Set("selected", selected);
        ((AppIcon)_block.Working.Content!).Glyph = primary ? "brush"
            : selected ? "check"
            : null;
        _block.Working.Opacity = available ? 1 : .45;
        if (Archetype != null)
            AutomationProperties.SetName(_block.Working, Localizer.Current[available
                ? "Select Matching Cel Layers Tooltip" : "Unavailable Cel Layer Tooltip"]);
    }

    internal void Sync()
    {
        var s = Representative.Get<CommonLayerSetting>();
        _block.Label.Text = s.Name.Value;
        SyncSelection();
        ((AppIcon)_block.Eye.Content!).Glyph = s.IsVisible.Value ? "eye" : null;
        _block.Indent.Count = Depth;
        bool folder = Layer.Has<FolderLayerSetting>() && Archetype == null;
        _block.Fold.IsVisible = folder;
        _block.Kind.IsVisible = folder;
        if (folder)
        {
            _block.FoldArrow.Classes.Set("collapsed", !Layer.Get<FolderLayerSetting>().IsExpanded.Value);
            _block.Kind.Glyph = Layer.IsTrack() ? "folder-animation"
                : Layer.ParentLayer().IsTrack() ? "film"
                : "folder";
        }
        _block.ClipBar.IsVisible = s.ClippingMask.Value;
        var mark = Archetype == null ? s.MarkColor.Value : null;
        LayerMark.Apply(_block.Eye, mark);
        LayerMark.Apply(_block.Working, mark);
        _lane?.Refresh();
    }

    private void Rename()
    {
        var editor = _editor = new TextBox
        {
            Classes = { "inlineRename" },
            Text = _block.Label.Text,
        };
        var nameBinding = _batch == null ? Actions.BindRename(editor, Layer) : null;
        _block.NameSlot.Child = editor;
        editor.Focus();
        editor.SelectAll();
        void Finish(bool commit)
        {
            if (_editor != editor)
                return;
            _editor = null;
            if (commit && editor.Text is { } name && name != _block.Label.Text)
            {
                if (_batch != null)
                    _batch.Rename(name);
                else
                    nameBinding!.UpdateSource();
            }
            nameBinding?.Dispose();
            _block.NameSlot.Child = _block.Label;
        }
        editor.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Finish(false);
                e.Handled = true;
            }
        };
        editor.LostFocus += (_, _) => Finish(true);
    }

    private void ShowMenu()
    {
        var menu = _block.CreateMenu("LayerMenu", new LayerMenuActions(Actions, Layer, _batch, _tree.IsTimeline, Rename));
        _block.MenuOutline.IsVisible = true;
        menu.Closed += (_, _) => _block.MenuOutline.IsVisible = false;
        menu.Open(_block.NameArea);
    }
}

internal sealed class MaskMenuActions(LayerActions actions, Entity mask)
{
    private readonly ImmutableArray<Entity> _layers = actions.Context(mask);
    private IEnumerable<Entity> Masks => _layers.Where(LayerOwnership.IsMask);
    public bool Enabled => mask.Get<LayerMaskSetting>().Enabled.Value;
    public bool Inverted => mask.Get<LayerMaskSetting>().Invert.Value;
    public bool Solo => actions.Selection.PrimaryLayer == mask && actions.Selection.Solo.Value;
    public bool CanSolo => _layers.Length == 1;
    public bool CanClear => Masks.Any(m => m.Node().Children.Count != 0);
    public string ClearLabel => Localizer.Current[Masks.Count() == 1 ? "Clear mask" : "Clear selected masks"];
    public string DeleteLabel => Localizer.Current[Masks.Count() == 1 ? "Delete mask" : "Delete selected masks"];

    public void ToggleEnabled() => actions.SetMask(_layers, false, !Enabled);
    public void ToggleInvert() => actions.SetMask(_layers, true, !Inverted);
    public void ToggleSolo() => actions.Solo(mask);
    public void Clear() => actions.ClearMasks(Masks);
    public void Delete() => actions.Structure("Delete Layers", [.. Masks]);
}

internal sealed class LayerMenuActions(LayerActions actions, Entity layer, ArchetypeActions? batch, bool timeline, Action rename)
{
    // An ordinary selection is one group. An all-cels operation applies to one group per cel.
    private readonly ImmutableArray<ImmutableArray<Entity>> _groups = batch?.Units() ?? [actions.Context(layer)];
    public bool AllCels => batch != null;
    private bool SingleLayer => !AllCels && _groups[0].Length == 1;
    public string AddLabel => Localizer.Current[!AllCels && layer.IsTrack() ? "Add Paint Layer to All Cels" : "New Paint Layer"];
    public string DeleteLabel => Localizer.Current[SingleLayer ? "Delete Layer" : "Delete Layers"];
    public string GroupLabel => Localizer.Current[SingleLayer ? "Wrap Self into Folder" : "Group Layers"];
    public bool ShowNewTrack => !AllCels && timeline;
    public bool ShowRenameCels => !AllCels && _groups[0].All(e => e.IsTrack());
    public bool FoldersOnly => _groups.All(group => group.All(e => e.Has<FolderLayerSetting>()));
    public bool ShapesOnly => _groups.All(group => group.All(e => e.Has<ShapeLayerSetting>() && !e.IsMask()));
    public bool CanSplit => ShapesOnly && _groups.All(group => group.All(e => e.Mask().IsNull));
    public bool CanUngroup => FoldersOnly && _groups.All(group => group.All(e => e.Mask().IsNull));
    public bool CanTransferMaskHere => CanAddMask && actions.Selection.SelectedLayers.Value is [var mask] && mask.IsMask();
    public bool CanAddMask => !AllCels && layer.Mask().IsNull;
    public bool ShowSplit => AllCels || ShapesOnly;
    public bool ShowMerge => AllCels || _groups[0].Length > 1;
    public bool CanGroup => _groups.All(actions.CanGroup);
    public bool CanMerge => _groups.Any(group => group.Length > 1) && ShapesOnly && _groups.Where(group => group.Length > 1).All(LayerActions.CanMerge);

    public void Rename() => Dispatcher.UIThread.Post(rename);

    public void Run(string operation)
    {
        if (batch != null) { batch.Run(operation, _groups); return; }
        switch (operation)
        {
            case "Move mask here": actions.MoveMaskHere(layer); break;
            case "Copy mask to this layer": actions.CopyMaskHere(layer); break;
            case "Add layer mask": actions.AddMask(layer); break;
            case "New Paint Layer": actions.Add(layer); break;
            case "New Folder Layer": actions.Add(layer, folder: true); break;
            case "New Cel Folder Layer": actions.Add(layer, track: true); break;
            default: actions.Structure(operation, _groups[0]); break;
        }
    }
}
