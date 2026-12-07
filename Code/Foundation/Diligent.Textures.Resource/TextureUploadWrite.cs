using Diligent.RHI;

namespace Diligent.Textures.Resource;

/// One WriteTexture an upload will make: which slice of the cooked payload goes where.
public struct TextureUploadWrite
{
    /// Into the cooked payload.
    public int Offset;

    public int ByteCount;

    public TextureDataLayout Layout;
    public Extent3D Extent;
    public uint MipLevel;
    public uint ArrayLayer;

    public TextureUploadWrite()
    {
        Layout = new TextureDataLayout();
        Extent = new Extent3D();
    }
}
