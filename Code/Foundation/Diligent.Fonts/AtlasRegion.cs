using Diligent.Core;

namespace Diligent.Fonts;

/// Where one glyph lives in an atlas texture, and how to place it.
[NoAlloc]
public struct AtlasRegion
{
    public ushort X;
    public ushort Y;
    public ushort Width;
    public ushort Height;
    public float OffsetX;
    public float OffsetY;
    public float AdvanceX;

    public AtlasRegion(ushort x, ushort y, ushort width, ushort height, float offsetX,
        float offsetY, float advanceX)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
        OffsetX = offsetX;
        OffsetY = offsetY;
        AdvanceX = advanceX;
    }

    public readonly bool IsEmpty => (Width == 0) || (Height == 0);

    /// The texture coordinates of this region, which depend on the atlas it sits in.
    public readonly void GetUVs(uint atlasWidth, uint atlasHeight, out float u0, out float v0,
        out float u1, out float v1)
    {
        u0 = X / (float)atlasWidth;
        v0 = Y / (float)atlasHeight;
        u1 = (X + Width) / (float)atlasWidth;
        v1 = (Y + Height) / (float)atlasHeight;
    }
}
