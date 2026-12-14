namespace Diligent.Audio;

/// One slot of a cue.
public struct SoundCueVariant
{
    /// BORROWED. Null is an empty slot, which is skipped.
    public AudioClip? Clip;

    /// Nought or less disables the slot.
    public float Weight;

    public SoundCueVariant()
    {
        Clip = null;
        Weight = 1.0f;
    }

    public SoundCueVariant(AudioClip? clip, float weight = 1.0f)
    {
        Clip = clip;
        Weight = weight;
    }
}
