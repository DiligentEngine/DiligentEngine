namespace Terrain;

/// What the hole brush does to the samples under its disc.
public enum HoleMode : byte
{
    /// Remove the surface: every triangle touching a cut sample is gone.
    Cut,

    /// Restore it.
    Fill,
}
