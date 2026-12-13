namespace Navigation;

/// What one partial rebake did.
public struct RegionRebakeResult
{
    /// The asset was updated.
    public bool Rebaked;

    /// No tiled blob to patch: fell back to a full bake.
    public bool FullBake;

    /// The tiles regenerated, including ones that became empty.
    public int TilesRebuilt;
}
