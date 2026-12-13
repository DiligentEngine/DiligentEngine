using Diligent.Core;
using Diligent.Resource;

namespace Terrain;

/// Where the splat brush's ray met a terrain: the weights it paints, in raster UV.
public struct SplatPick
{
    /// The weights reference as the terrain holds it: the live rasters plus the SOURCE
    /// asset guid the stroke persists back to, which may be nil for in memory rasters.
    public Ref<SplatWeights> Weights;
    public float UvX;
    public float UvY;

    /// The heightfield's world extent, which maps the brush's world radius onto UV.
    public float WorldSizeX = 1.0f;
    public float WorldSizeY = 1.0f;
    public Float3 WorldHit = Float3.Zero;
    public Float3 WorldNormal = new Float3(0.0f, 1.0f, 0.0f);
    public bool Valid;

    public SplatPick()
    {
    }
}
