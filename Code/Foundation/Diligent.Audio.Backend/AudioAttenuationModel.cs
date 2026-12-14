namespace Diligent.Audio;

/// How a spatial voice falls off with distance.
public enum AudioAttenuationModel : byte
{
    /// No falloff at all. It is still panned, and still shifted by movement.
    None = 0,

    Inverse = 1,
    Linear = 2,
    Exponential = 3,
}
