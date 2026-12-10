using Ciallo.Data;
using Frent;
using Frent.Components;
using ObservableCollections;
using R3;

namespace Ciallo.GuiControl;

// Prefabs also run for headless document edits. Materialize controls only when a panel presents the entity.
internal sealed class LayerPresentation : IDestroyable
{
    private CompositeDisposable? _bindings;
    internal LayerRow? LayerRow,
        TrackRow;
    internal Dictionary<string, LayerRow> Archetypes { get; } = [];

    internal void Bind(DocumentPanels panels, Entity layer)
    {
        if (_bindings != null)
            return;
        _bindings = new();
        void Watch<T>(Observable<T> source, bool structure = false) =>
            source.Skip(1).Subscribe(_ => panels.Schedule(structure)).AddTo(_bindings);
        var common = layer.Get<CommonLayerSetting>();
        Watch(common.Name, true);
        Watch(common.IsVisible);
        Watch(common.Opacity);
        Watch(common.ClippingMask);
        Watch(common.MarkColor);
        Watch(common.BlendMode);
        if (layer.TryGet<FolderLayerSetting>(out var folder))
        {
            Watch(folder.Value.IsExpanded, true);
            folder
                .Value.Exposures?.ObserveChanged()
                .Subscribe(_ => panels.Schedule())
                .AddTo(_bindings);
        }
    }

    public void Destroy()
    {
        _bindings?.Dispose();
        LayerRow = TrackRow = null;
        Archetypes.Clear();
    }
}
