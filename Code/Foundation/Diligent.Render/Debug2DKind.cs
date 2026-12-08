namespace Diligent.Render;

/// What a two dimensional overlay command draws.
public enum Debug2DKind : byte
{
    Text,

    Rectangle,

    /// Position is the start, Size the end, Scale the thickness, in pixels.
    Line,
}
