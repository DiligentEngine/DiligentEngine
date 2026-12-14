namespace Diligent.Audio;

/// What probing an encoded container found in it.
public struct AudioClipMetadata
{
    public uint Channels;
    public uint SampleRate;
    public ulong FrameCount;
    public float DurationSeconds;

    /// Whether the probe found audio at all, rather than bytes it could not read.
    public bool IsValid => (Channels > 0) && (SampleRate > 0);
}
