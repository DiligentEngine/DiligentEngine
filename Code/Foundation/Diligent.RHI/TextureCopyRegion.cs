namespace Diligent.RHI;

/// One texture to texture copy.
public struct TextureCopyRegion
{
    public uint SrcMipLevel = 0;
    public uint SrcArrayLayer = 0;
    public uint DstMipLevel = 0;
    public uint DstArrayLayer = 0;
    public Extent3D Extent = new Extent3D();

    public TextureCopyRegion()
    {
    }
}
