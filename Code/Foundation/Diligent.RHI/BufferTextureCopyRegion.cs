namespace Diligent.RHI;

/// One copy between a buffer and a texture, in either direction.
public struct BufferTextureCopyRegion
{
    public ulong BufferOffset = 0;

    /// The row stride in the BUFFER, subject to the backend's alignment. See TextureDataLayout
    /// for why this is not simply the row width.
    public uint BytesPerRow = 0;

    public uint RowsPerImage = 0;
    public uint TextureMipLevel = 0;
    public uint TextureArrayLayer = 0;
    public Origin3D TextureOrigin = new Origin3D();
    public Extent3D TextureExtent = new Extent3D();

    public BufferTextureCopyRegion()
    {
    }
}
