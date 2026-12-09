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

/// One candidate a directional move weighed: where it was (in the GUI's world), its name, its
/// score (lower is better; at 1e6 and over, one not overlapping the focused widget across the
/// move) and what became of it. A class: it owns its name.
public partial class NavCandidate
{
}

/// What the last directional move weighed (the debug overlay draws it, the inspector lists it):
/// from where, which way, every candidate of the last search, and whether an override decided it
/// or the search wrapped round its scope. A class: it owns its candidates.
public partial class NavTrace
{
}

internal static partial class NavigationDetail
{
}
