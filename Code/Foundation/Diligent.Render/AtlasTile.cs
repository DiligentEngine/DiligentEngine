namespace Diligent.Render;

/// A rectangular tile within the shadow atlas, in pixels: the depth pass's viewport for one caster.
public struct AtlasTile
{
    public uint X = 0;
    public uint Y = 0;
    public uint Width = 0;
    public uint Height = 0;

    public AtlasTile()
    {
    }

    public AtlasTile(uint x, uint y, uint width, uint height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }
}
