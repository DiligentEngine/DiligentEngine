using Diligent.Core;

namespace Navigation;

/// The tile grid a blob was baked on, which a partial rebake needs to stay aligned to.
public struct NavigationTileGridDesc
{
    /// The horizontal anchor the tiles line up with, which is the ORIGINAL bake's minimum
    /// corner. The vertical range is always taken from the geometry as it is now, so a rebake
    /// may add taller or lower content without invalidating the grid.
    public Float3 Origin = new Float3(0.0f, 0.0f, 0.0f);
    public float TileWorldSize;
    public int CountX;
    public int CountY;

    public NavigationTileGridDesc()
    {
    }
}
