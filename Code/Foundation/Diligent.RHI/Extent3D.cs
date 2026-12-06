namespace Diligent.RHI;

/// A size in texels.
///
/// Height and depth default to ONE, not zero, so a 1D or 2D extent is valid with only the
/// dimensions it uses set: a zero would make the region empty rather than flat.
public struct Extent3D
{
    public uint Width = 0;
    public uint Height = 1;
    public uint Depth = 1;

    public Extent3D()
    {
    }

    public Extent3D(uint width, uint height = 1, uint depth = 1)
    {
        Width = width;
        Height = height;
        Depth = depth;
    }
}
