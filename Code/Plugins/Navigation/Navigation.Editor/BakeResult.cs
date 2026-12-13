namespace Navigation;

/// What one bake did.
public struct BakeResult
{
    /// A navmesh was produced and written.
    public bool Baked;

    /// The input triangles collected.
    public int TriangleCount;

    /// The zone's Cell Size or Cell Height is not a positive number: nothing was baked.
    public bool UnusableCells;
}
