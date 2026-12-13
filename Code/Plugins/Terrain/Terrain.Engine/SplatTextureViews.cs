using Diligent.RHI;

namespace Terrain;

/// The derived GPU views for one splat raster. Both are null while it is unresolved.
public struct SplatTextureViews
{
    /// The per texel blend weights.
    public TextureViewHandle WeightView = TextureViewHandle.Invalid;

    /// The per texel layer indices, read as data rather than filtered.
    public TextureViewHandle IndexView = TextureViewHandle.Invalid;

    public SplatTextureViews()
    {
    }

    public SplatTextureViews(TextureViewHandle weightView, TextureViewHandle indexView)
    {
        WeightView = weightView;
        IndexView = indexView;
    }
}
