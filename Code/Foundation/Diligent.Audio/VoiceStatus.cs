using System;
using Diligent.Core;

namespace Diligent.Audio;

/// A snapshot of one voice, for the tools and the tests: the state machine is observable rather
/// than inferred from what can be heard.
public struct VoiceStatus
{
    /// Whether the slot is owned by the generation that was asked about.
    public bool Active;

    /// Audible and advancing: not paused, and not fading out.
    public bool Playing;

    public bool Paused;

    /// A fade to stop is in flight.
    public bool Stopping;

    public bool Spatial;

    public float Volume;
    public float Pitch;
    public AudioBus Bus;

    /// The custom bus this routes through, empty for the fixed one. BORROWED from the voice, so it
    /// is valid until the next call that changes its routing.
    public ReadOnlyMemory<char> BusName;

    public byte Priority;
    public Float3 Position;

    /// The cutoff currently applied by the distance filter. Nought means no filter at all.
    public float LowpassCutoffHz;

    /// The TRUE cursor, in seconds into the clip's own data, read from the voice rather than
    /// counted up from elapsed time: it honours the pitch, the pauses and the loop wraps, none of
    /// which a stopwatch would.
    public float CursorSeconds;

    /// The send level. Nought means no splitter in the chain.
    public float ReverbSend;

    public VoiceStatus()
    {
        Active = false;
        Playing = false;
        Paused = false;
        Stopping = false;
        Spatial = false;
        Volume = 1.0f;
        Pitch = 1.0f;
        Bus = AudioBus.Effects;
        BusName = default;
        Priority = 0;
        Position = new Float3(0, 0, 0);
        LowpassCutoffHz = 0.0f;
        CursorSeconds = 0.0f;
        ReverbSend = 0.0f;
    }
}
