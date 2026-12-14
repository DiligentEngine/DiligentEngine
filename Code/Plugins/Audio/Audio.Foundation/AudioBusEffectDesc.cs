namespace Diligent.Audio;

/// One link of an effect chain, as DATA. Only the fields its kind reads matter.
public struct AudioBusEffectDesc
{
    public AudioBusEffectKind Kind;

    /// The cutoff, for the two filters.
    public float FrequencyHz;

    public float DelaySeconds;

    /// The delay's feedback, nought to one.
    public float DelayDecay;

    public float RoomSize;
    public float Damping;
    public float WetLevel;

    public AudioBusEffectDesc()
    {
        Kind = AudioBusEffectKind.None;
        FrequencyHz = 1000.0f;
        DelaySeconds = 0.25f;
        DelayDecay = 0.3f;
        RoomSize = 0.6f;
        Damping = 0.4f;
        WetLevel = 0.4f;
    }
}
