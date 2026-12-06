namespace Diligent.RHI;

/// A corner in texels, used as the start of a copy region.
public struct Origin3D
{
    public uint X = 0;
    public uint Y = 0;
    public uint Z = 0;

    public Origin3D()
    {
    }

    public Origin3D(uint x, uint y = 0, uint z = 0)
    {
        X = x;
        Y = y;
        Z = z;
    }
}
