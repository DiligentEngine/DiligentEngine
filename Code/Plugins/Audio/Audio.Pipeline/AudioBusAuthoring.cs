using Diligent.Core.Serialization;

namespace Diligent.Audio.Pipeline;

/// One bus as the inspector edits it: FLAT fields rather than an effect list.
///
/// Flat so the generic property page can edit it without an array editor. The builder folds these
/// into the wire's generic effect chain, in the order lowpass, highpass, delay, reverb, skipping
/// whichever are off.
[Serialized]
public sealed partial class AudioBusAuthoring
{
    public float Volume = 1.0f;

    public bool Muted;

    /// Nought turns each of these off.
    public float LowpassHz;

    public float HighpassHz;

    public float DelaySeconds;

    public float DelayDecay = 0.3f;

    public float ReverbWet;

    public float ReverbRoomSize = 0.6f;

    public float ReverbDamping = 0.4f;
}
