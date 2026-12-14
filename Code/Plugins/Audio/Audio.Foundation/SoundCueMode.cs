namespace Diligent.Audio;

/// How a cue picks among its variants.
public enum SoundCueMode : byte
{
    /// Weighted random, but NEVER the same variant twice running: a footstep that repeats itself
    /// is the one thing an ear picks out immediately.
    RandomNoRepeat = 0,

    /// Weighted random, repeats allowed.
    Random = 1,

    /// Round robin, in slot order.
    Sequential = 2,
}
