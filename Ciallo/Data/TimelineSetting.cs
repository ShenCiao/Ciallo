using System.Collections.Immutable;
using System.Runtime.Serialization;
using R3;

namespace Ciallo.Data;

[DataContract, ToSerialize]
public sealed partial class TimelineSetting
{
    // Playback range is [start, end); onion skin offsets count exposures, not frames.
    [DataMember] public BindableReactiveProperty<int> PlaybackStart { get; } = new(0);
    [DataMember] public BindableReactiveProperty<int> PlaybackEnd { get; } = new(24);
    [DataMember] public BindableReactiveProperty<float> FrameRate { get; } = new(24);
    [DataMember] public BindableReactiveProperty<bool> LoopPlaybackEnabled { get; } = new(false);
    [DataMember] public BindableReactiveProperty<bool> OnionSkinEnabled { get; } = new(false);
    [DataMember] public BindableReactiveProperty<ImmutableArray<int>> OnionSkinOffsets { get; } = new([-1, 1]);

    internal void CopyFrom(TimelineSetting source)
    {
        PlaybackStart.Value = source.PlaybackStart.Value;
        PlaybackEnd.Value = source.PlaybackEnd.Value;
        FrameRate.Value = source.FrameRate.Value;
        LoopPlaybackEnabled.Value = source.LoopPlaybackEnabled.Value;
        OnionSkinEnabled.Value = source.OnionSkinEnabled.Value;
        OnionSkinOffsets.Value = source.OnionSkinOffsets.Value;
    }
}

