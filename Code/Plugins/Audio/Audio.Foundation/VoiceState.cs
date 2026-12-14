namespace Diligent.Audio;

/// Where one pool slot stands.
public enum VoiceState : byte
{
    Free = 0,
    Playing = 1,
    Paused = 2,

    /// A fade to stop is in flight; the slot is reaped when the fade lands.
    Stopping = 3,
}
