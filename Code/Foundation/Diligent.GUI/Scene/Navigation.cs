namespace Diligent.GUI;

public enum NavDirection : byte
{
    Up,
    Down,
    Left,
    Right,
}

/// What became of one candidate of a directional move.
public enum NavVerdict : byte
{
    /// The best: focus went there (or into the scope holding it).
    Chosen,
    /// Beyond the focused widget that way, with a worse score.
    Beaten,
    /// Not beyond it that way.
    Behind,
    /// Hidden by a clipping ancestor.
    Clipped,
}
