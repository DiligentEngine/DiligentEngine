using Diligent.Core.Serialization;

namespace Diligent.Audio.Resource;

/// The cooked record for a clip: its probed shape and its import intent.
///
/// The container BYTES are not here. They live in the instance's own "data" stream beside this,
/// still in whatever container they were imported as, because a decoded sidecar would be an order
/// of magnitude larger for no gain: the backend sniffs the container and picks the decoder itself.
[Serialized(1)]
public sealed partial class AudioClipSource
{
    public uint Channels;
    public uint SampleRate;
    public ulong FrameCount;
    public float DurationSeconds;

    /// The authored gain, multiplied with whatever a play asks for.
    public float Gain = 1.0f;

    public bool Loop;
    public ulong LoopStartFrame;

    /// Nought is the clip's own end.
    public ulong LoopEndFrame;

    /// Whether it pages off the mount rather than being held in memory.
    public bool Stream;

    /// Whether an in memory clip stays compressed and decodes as it plays.
    public bool KeepCompressed;

    /// The container it was imported as, recorded as a hint rather than as a decision: "wav",
    /// "ogg", "mp3", "flac".
    public string ContainerExtension = string.Empty;
}
