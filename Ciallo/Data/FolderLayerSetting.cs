using System.Collections.Immutable;
using System.Runtime.Serialization;
using Frent;
using ObservableCollections;
using R3;

namespace Ciallo.Data;

[DataContract, ToSerialize]
public sealed partial class FolderLayerSetting
{
    [DataMember] public BindableReactiveProperty<bool> IsExpanded { get; } = new(true);
    // Null = regular folder; empty = cel folder without exposures. The owning cel folder
    // entity as a value denotes explicit blank exposure. Durations end at the next key.
    [DataMember] public ObservableSortedList<int, Entity>? Exposures;
    [DataMember] public BindableReactiveProperty<ImmutableArray<string>> PreferredNamesForCelSelection { get; } = new([]);
    // Names remain a disposable file hint. Roles only describe the current editing session.
    internal BindableReactiveProperty<ImmutableArray<CelPick>> CelSelection { get; } = new([]);
    public bool IsCelFolder
    {
        get => Exposures is not null;
        set => Exposures = value ? Exposures ?? [] : null;
    }
}

