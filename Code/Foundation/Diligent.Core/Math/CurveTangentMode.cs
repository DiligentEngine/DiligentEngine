namespace Diligent.Core;

/// How a key's tangents are kept, which ApplyCurveTangentModes sets them by.
public enum CurveTangentMode : byte
{
    /// In and out as set, each its own: what a key read from older data keeps.
    Broken,

    /// Both the slope between the keys either side, or to the one neighbour at an end.
    Auto,

    /// In follows out: one slope through the key.
    Smooth,

    /// Both zero.
    Flat,
}
