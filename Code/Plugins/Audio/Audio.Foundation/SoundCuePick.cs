namespace Diligent.Audio;

/// One resolved trigger: which variant, and this trigger's jitter as MULTIPLIERS to fold onto the
/// caller's own parameters.
public struct SoundCuePick
{
    /// Minus one when the cue has no playable variant at all.
    public int VariantIndex;

    public float Pitch;
    public float Volume;

    public SoundCuePick()
    {
        VariantIndex = -1;
        Pitch = 1.0f;
        Volume = 1.0f;
    }

    public bool IsValid => VariantIndex >= 0;
}
