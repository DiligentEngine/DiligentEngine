namespace Diligent.RHI;

/// How a shader reads a texture through a view.
public enum TextureViewDimension : uint
{
    Texture1D,
    Texture1DArray,
    Texture2D,
    Texture2DArray,
    TextureCube,
    TextureCubeArray,
    Texture3D,
}
