using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Audio.Pipeline;

/// An audio file and how it should cook.
[Category("Audio")]
[DisplayName("Audio Clip")]
[Serialized]
public sealed partial class AudioClipAsset : Asset
{
    /// Decoded on the fly at runtime, which is what music and ambience want.
    [Description("Decode on the fly at runtime (music/ambience)")]
    [DisplayName("Stream")]
    public bool Stream;

    /// An in memory clip decoded on play rather than on load.
    [DisplayName("Keep Compressed")]
    public bool KeepCompressed;

    /// Downmixed at cook, which is what a positioned sound wants.
    [DisplayName("Force Mono")]
    public bool ForceMono;

    public bool Loop;

    [VisibleWhen("Loop")]
    [DisplayName("Loop Start Frame")]
    public ulong LoopStartFrame;

    /// Nought means the clip's end.
    [Description("0 = clip end")]
    [VisibleWhen("Loop")]
    [DisplayName("Loop End Frame")]
    public ulong LoopEndFrame;

    /// Drops the silent tail at cook.
    [DisplayName("Trim Trailing Silence")]
    public bool TrimTrailingSilence;

    /// Peak normalises, leaving a decibel of headroom.
    [DisplayName("Normalize")]
    public bool Normalize;

    /// Authored gain, folded at runtime rather than baked into the samples.
    [Range(0.0f, 4.0f, 0.01f)]
    [DisplayName("Gain")]
    public float Gain = 1.0f;
}
