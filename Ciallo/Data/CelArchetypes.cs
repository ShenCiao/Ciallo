using Frent;
using Frent.Components;
using R3;

namespace Ciallo.Data;

/// <summary>The direct children of folder cels, indexed by name across one animation track.</summary>
internal sealed class CelArchetypes : IDestroyable
{
    private readonly CompositeDisposable _trackSubscriptions = new();
    private readonly Dictionary<Entity, CompositeDisposable> _cels = [];
    private readonly Dictionary<string, HashSet<Entity>> _members = [];
    internal IReadOnlyDictionary<string, HashSet<Entity>> Members => _members;

    internal CelArchetypes(Entity track)
    {
        var node = track.Node();
        node.ObserveAddChild().Subscribe(change => AddCel(change.Value)).AddTo(_trackSubscriptions);
        node.ObserveRemoveChild()
            .Subscribe(change => RemoveCel(change.Value))
            .AddTo(_trackSubscriptions);
        foreach (var cel in node.Children)
            AddCel(cel);
    }

    private void AddCel(Entity cel)
    {
        if (!cel.Has<FolderLayerSetting>())
            return;
        var subscriptions = new CompositeDisposable();
        var names = new Dictionary<Entity, IDisposable>();
        void Attach(Entity layer)
        {
            string previous = layer.LayerName();
            Include(previous, layer);
            names.Add(
                layer,
                layer
                    .Get<CommonLayerSetting>()
                    .Name.Skip(1)
                    .Subscribe(name =>
                    {
                        Exclude(previous, layer);
                        Include(name, layer);
                        previous = name;
                    })
            );
        }
        void Detach(Entity layer)
        {
            names.Remove(layer, out var subscription);
            subscription!.Dispose();
            Exclude(layer.LayerName(), layer);
        }
        var node = cel.Node();
        foreach (var layer in node.Children)
            Attach(layer);
        node.ObserveAddChild().Subscribe(change => Attach(change.Value)).AddTo(subscriptions);
        node.ObserveRemoveChild().Subscribe(change => Detach(change.Value)).AddTo(subscriptions);
        Disposable
            .Create(() =>
            {
                foreach (var subscription in names.Values)
                    subscription.Dispose();
            })
            .AddTo(subscriptions);
        _cels.Add(cel, subscriptions);
    }

    private void RemoveCel(Entity cel)
    {
        if (!cel.Has<FolderLayerSetting>())
            return;
        _cels.Remove(cel, out var subscriptions);
        subscriptions!.Dispose();
        foreach (var layer in cel.Node().Children)
            Exclude(layer.LayerName(), layer);
    }

    private void Include(string name, Entity layer)
    {
        if (name is ['_' or '!', ..])
            return;
        if (!_members.TryGetValue(name, out var layers))
            _members.Add(name, layers = []);
        layers.Add(layer);
    }

    private void Exclude(string name, Entity layer)
    {
        if (name is ['_' or '!', ..])
            return;
        var layers = _members[name];
        layers.Remove(layer);
        if (layers.Count == 0)
            _members.Remove(name);
    }

    public void Destroy()
    {
        _trackSubscriptions.Dispose();
        foreach (var subscriptions in _cels.Values)
            subscriptions.Dispose();
        _cels.Clear();
        _members.Clear();
    }
}
