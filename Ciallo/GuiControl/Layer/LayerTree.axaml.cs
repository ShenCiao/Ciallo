using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Ciallo.Data;
using Ciallo.Command;
using Ciallo.Input;
using Frent;

namespace Ciallo.GuiControl;

internal sealed partial class LayerTree : ScrollViewer
{
    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    internal DocumentPanels Panels { get; private set; } = null!;
    public bool IsTimeline { get; set; }
    private readonly DispatcherTimer _scrollTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(16),
    };
    private const double DropHintThickness = 2;
    private LayerRow? _pressed;
    private KeyModifiers _modifiers;
    private Point _origin,
        _last;
    private IPointer? _pointer;
    private bool _dragging;
    private Entity[] _roots = [];
    private bool _containsTrack;
    private (Entity Target, LayerDropZone Zone)? _drop;

    public LayerTree()
    {
        InitializeComponent();
        _scrollTimer.Tick += (_, _) =>
        {
            double speed =
                _last.Y < 50
                    ? -Math.Clamp(1 - _last.Y / 50, 0, 1)
                    : Math.Clamp(1 - (Bounds.Height - _last.Y) / 50, 0, 1);
            if (speed != 0)
            {
                Offset = new Vector(0, Offset.Y + speed * 4.5);
                Hit();
            }
        };
    }

    internal void Bind(DocumentPanels panels) => Panels = panels;

    internal void Unbind()
    {
        CancelDrag();
        Rows.Children.Clear();
        Offset = default;
        Panels = null!;
    }

    internal void Reconcile()
    {
        var wanted = new List<LayerRow>();
        void Visit(Entity parent, int depth)
        {
            foreach (var layer in parent.Node().Children.Reverse())
            {
                var view = layer.Get<LayerPresentation>();
                var row = IsTimeline
                    ? view.TrackRow ??= new(this, layer)
                    : view.LayerRow ??= new(this, layer);
                row.Depth = depth;
                wanted.Add(row);
                if (!layer.TryGet<FolderLayerSetting>(out var f) || !f.Value.IsExpanded.Value)
                    continue;
                if (!IsTimeline || !f.Value.IsCelFolder)
                {
                    Visit(layer, depth + 1);
                    continue;
                }
                var groups = layer.Archetypes();
                foreach (
                    var key in view.Archetypes.Keys.Where(n => !groups.ContainsKey(n)).ToArray()
                )
                    view.Archetypes.Remove(key);
                foreach (var group in groups.OrderByDescending(g => g.Value.First().LayerIndex()))
                {
                    if (!view.Archetypes.TryGetValue(group.Key, out var archetype))
                        view.Archetypes.Add(group.Key, archetype = new(this, layer, group.Key));
                    archetype.Representative = group.Value.First();
                    archetype.Depth = depth + 1;
                    wanted.Add(archetype);
                }
            }
        }
        Visit(Panels.Actions.Document, 0);
        var keep = wanted.ToHashSet();
        for (int i = Rows.Children.Count - 1; i >= 0; i--)
            if (!keep.Contains((LayerRow)Rows.Children[i]))
                Rows.Children.RemoveAt(i);
        for (int i = 0; i < wanted.Count; ++i)
        {
            if (i < Rows.Children.Count && Rows.Children[i] == wanted[i])
                continue;
            Rows.Children.Remove(wanted[i]);
            Rows.Children.Insert(i, wanted[i]);
        }
    }

    internal void UpdateRows()
    {
        foreach (LayerRow row in Rows.Children)
            row.Sync();
    }

    internal void UpdateArchetypeSelection()
    {
        foreach (LayerRow row in Rows.Children)
            if (row.Archetype != null)
                row.SyncSelection();
    }

    internal void Select(LayerRow row, bool mask, KeyModifiers modifiers)
    {
        var actions = Panels.Actions;
        bool toggle = modifiers.HasFlag(KeyModifiers.Control);
        var clicked = row.SelectionTarget(mask);
        if (mask && modifiers.HasFlag(KeyModifiers.Alt)) { actions.Solo(clicked); return; }
        var selected = actions.Selection.SelectedLayers.Value;
        if (modifiers.HasFlag(KeyModifiers.Shift) && !selected.IsEmpty && selected[0].IsMask() == mask)
        {
            var rows = Rows.Children.Cast<LayerRow>().ToArray();
            int start = Array.FindIndex(rows, r => r.SelectionTarget(mask) == selected[0]);
            int end = Array.IndexOf(rows, row);
            if (start >= 0 && !clicked.IsNull)
            {
                var range = Enumerable.Range(0, Math.Abs(end - start) + 1)
                    .Select(i => rows[start + i * Math.Sign(end - start)].SelectionTarget(mask))
                    .Where(e => !e.IsNull);
                if (toggle) range = selected.Concat(range);
                actions.Begin("Select Layers").SelectLayers([.. range.Distinct()], true).Commit(CommitPolicy.Latest);
                return;
            }
        }
        if (mask) actions.Select(clicked, toggle);
        else row.Select(toggle);
    }

    internal void Press(LayerRow row, PointerPressedEventArgs e)
    {
        Focus();
        _pressed = row;
        _modifiers = e.KeyModifiers;
        row.Classes.Add("pressed");
        _origin = _last = e.GetPosition(this);
        _pointer = e.Pointer;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_pressed == null)
            return;
        _last = e.GetPosition(this);
        if (!_dragging && _pressed.Archetype == null && ((Vector)(_last - _origin)).Length > 20)
        {
            var actions = Panels.Actions;
            _roots = actions.Document.OperationRoots(actions.Context(_pressed.Layer));
            _containsTrack = _roots.Any(r => r.IsTrack() || r.LayerOrder().Any(CelLayers.IsTrack));
            DragLabel.Text = string.Join(", ", _roots.Select(CelLayers.LayerName));
            DragLabel.IsVisible = true;
            _dragging = true;
            _scrollTimer.Start();
        }
        if (_dragging)
            Hit();
        e.Handled = true;
    }

    private void Hit()
    {
        ClearDropHint();
        _drop = null;
        var position = this.TranslatePoint(_last, Rows)!.Value;
        Canvas.SetLeft(DragLabel, position.X + 16);
        Canvas.SetTop(DragLabel, position.Y - 8);
        if (!new Rect(Bounds.Size).Contains(_last)) return;
        var (row, zone) = RowZone(position);
        var target = row?.Layer ?? Panels.Actions.Document;
        if (row != null && (_roots.Contains(target) || target.Node().EnumerateAncestors().Any(_roots.Contains))) return;
        var parent = zone == LayerDropZone.Inside ? target : target.ParentLayer();
        if (_containsTrack && !parent.Track().IsNull) return;
        ShowDropHint(row, zone);
        _drop = (target, zone);
    }

    internal LayerActions.ImageSlot? ImageSlotAt(Point point)
    {
        ClearDropHint();
        if (!new Rect(Bounds.Size).Contains(point)) return Panels.Actions.SelectedImageSlot(); // Panel toolbar
        var (row, zone) = RowZone(this.TranslatePoint(point, Rows)!.Value);
        var slot = Panels.Actions.ImagePosition(row?.Layer ?? Panels.Actions.Document, zone);
        if (slot.HasValue) ShowDropHint(row, zone);
        return slot;
    }

    private (LayerRow? Row, LayerDropZone Zone) RowZone(Point position)
    {
        // A gap between rows is the insertion edge above the next row, not a drop at the document root.
        var row = Rows.Children.Cast<LayerRow>().FirstOrDefault(r => position.Y < r.Bounds.Bottom);
        if (position.Y < 0 || row == null || row.Archetype != null || (IsTimeline && position.X >= Panels.Timeline.HeaderWidth))
            return (null, LayerDropZone.Inside);
        double fraction = (position.Y - row.Bounds.Y) / row.Bounds.Height;
        return (row, row.Layer.Has<FolderLayerSetting>() && fraction is > (1d / 3) and <= (2d / 3)
            ? LayerDropZone.Inside : fraction <= .5 ? LayerDropZone.Above : LayerDropZone.Below);
    }

    internal void ClearDropHint() => DropHint.IsVisible = false;

    private void ShowDropHint(LayerRow? row, LayerDropZone zone)
    {
        double right = IsTimeline ? Math.Min(Panels.Timeline.HeaderWidth, Rows.Bounds.Width) : Rows.Bounds.Width;
        Rect bounds;
        if (row != null && zone == LayerDropZone.Inside)
        {
            DropHint.Background = null;
            DropHint.BorderThickness = new Thickness(DropHintThickness);
            bounds = new Rect(0, row.Bounds.Y, right, row.Bounds.Height);
        }
        else
        {
            DropHint.Background = DropHint.BorderBrush;
            DropHint.BorderThickness = default;
            bounds = InsertionLine(row, zone, right);
        }
        Canvas.SetLeft(DropHint, bounds.X);
        Canvas.SetTop(DropHint, bounds.Y);
        DropHint.Width = bounds.Width;
        DropHint.Height = bounds.Height;
        DropHint.IsVisible = true;
    }

    private Rect InsertionLine(LayerRow? row, LayerDropZone zone, double right)
    {
        var rows = Rows.Children;
        if (rows.Count == 0) return new Rect(0, 0, right, DropHintThickness);

        int depth = row?.Depth ?? 0;
        double left = ((LayerRow)rows[0]).IndentStartAt(depth);
        int gap = row == null ? rows.Count : rows.IndexOf(row);
        if (zone == LayerDropZone.Below)
        {
            // A sibling below an expanded folder follows its entire visible subtree.
            ++gap;
            while (gap < rows.Count && ((LayerRow)rows[gap]).Depth > depth) ++gap;
        }

        double top = gap == 0 ? rows[0].Bounds.Top
            : gap == rows.Count ? rows[^1].Bounds.Bottom - DropHintThickness
            : (rows[gap - 1].Bounds.Bottom + rows[gap].Bounds.Top - DropHintThickness) / 2;
        return new Rect(left, top, Math.Max(0, right - left), DropHintThickness);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_pressed == null)
            return;
        var row = _pressed;
        bool drag = _dragging;
        var roots = _roots;
        if (drag)
        {
            _last = e.GetPosition(this);
            Hit();
        }
        var drop = _drop;
        CancelDrag();
        if (!drag)
            Select(row, false, _modifiers);
        else if (drop is { } d)
            Panels.Actions.Move(roots, d.Target, d.Zone);
        e.Handled = true;
    }

    private void CancelDrag()
    {
        _pressed?.Classes.Remove("pressed");
        _pressed = null;
        _dragging = false;
        _drop = null;
        _roots = [];
        ClearDropHint();
        _scrollTimer.Stop();
        DragLabel.IsVisible = false;
        var pointer = _pointer;
        _pointer = null;
        pointer?.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        if (_pressed != null)
            CancelDrag();
        base.OnPointerCaptureLost(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (AppHotkeys.Interaction.Cancel.IsPressedBy(e) && _pressed != null)
        {
            CancelDrag();
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }
}
