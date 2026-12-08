namespace Diligent.Render;

/// One atlas tile and the scene whose casters render into it.
public struct AtlasDraw
{
    public LocalShadowTile Tile = new LocalShadowTile();

    /// Borrowed from the frame's pool.
    public SceneShadowContext? Context = null;

    public AtlasDraw()
    {
    }

    public AtlasDraw(LocalShadowTile tile, SceneShadowContext? context)
    {
        Tile = tile;
        Context = context;
    }
}
