using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace Diligent.Audio;

/// The runtime clip: its shape, and the ORIGINAL container bytes.
///
/// An in memory clip holds the encoded bytes rather than decoded samples, which is what keeps a
/// bank of sounds to a sensible size; it decodes once at first play unless it is flagged to stay
/// compressed, which suits a large sound that can afford the decode as it goes. A streamed clip
/// holds a re-openable source instead, so the engine pages it straight out of the mount without
/// ever holding the whole thing.
///
/// DISPOSABLE where the Beef had a destructor. The Beef's destructor told every engine that had
/// played it, so the voices reading its bytes stop before the bytes go; C# has no deterministic
/// destruction, so that is Dispose's job and a caller who never disposes keeps the clip alive as
/// far as the collector is concerned. The engine also forgets a clip when it shuts down, so the
/// worst a missed Dispose costs is a registration held until then.
public sealed class AudioClip : IDisposable
{
    private static long s_nextInstanceId;

    private bool m_disposed;

    public uint Channels { get; set; }

    public uint SampleRate { get; set; }

    public ulong FrameCount { get; set; }

    public float DurationSeconds { get; set; }

    /// The authored gain, folded into every voice's volume.
    public float Gain { get; set; } = 1.0f;

    /// The default intent; a play request may override it.
    public bool Loop { get; set; }

    public ulong LoopStartFrame { get; set; }

    /// Nought is the clip's end.
    public ulong LoopEndFrame { get; set; }

    /// Decode as it plays, from the source below, rather than being held in memory.
    public bool Stream { get; set; }

    /// Stay compressed in memory and decode on the fly, rather than decoding once up front.
    public bool KeepCompressed { get; set; }

    /// The original container bytes, for a clip that is not streamed.
    public List<byte> EncodedData { get; } = [];

    /// The re-openable source, for a clip that is. OWNED: disposed with the clip when it is
    /// disposable, which the Beef's `delete` did unconditionally.
    public IAudioStreamSource? StreamSource { get; set; }

    public ReadOnlySpan<byte> EncodedBytes => CollectionsMarshal.AsSpan(EncodedData);

    /// Unique per clip object: what an engine keys what it registered for this clip by, so a clip
    /// made later at a freed one's address inherits nothing.
    internal ulong InstanceId { get; } = (ulong)Interlocked.Increment(ref s_nextInstanceId);

    /// Set when an engine first plays it: its disposal then tells the engines.
    internal bool Played { get; set; }

    /// Before its bytes go: an engine that played it stops its voices and lets go of what it
    /// registered for it.
    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;

        if (Played)
        {
            AudioEngine.ForgetClip(this);
        }

        (StreamSource as IDisposable)?.Dispose();
    }
}
