namespace Diligent.Audio;

/// What one link of a bus's effect chain is.
public enum AudioBusEffectKind : byte
{
    None = 0,
    Lowpass = 1,
    Highpass = 2,
    Delay = 3,
    Reverb = 4,
}
