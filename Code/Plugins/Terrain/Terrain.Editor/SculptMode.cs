namespace Terrain;

/// What a sculpt dab does to the heightfield under the brush.
public enum SculptMode : byte
{
    Raise,

    Lower,

    /// Pulls toward the local neighbourhood average.
    Smooth,

    /// Pulls toward a picked target height; Ctrl+click sets the target.
    Flatten,
}
