using Diligent.RHI;

namespace Terrain;

/// The palette array views and the per layer tile scale buffer for one terrain.
///
/// Every map beyond the albedo is OPTIONAL: a null one means no layer supplied that map, and
/// the renderer binds a one by one stand in rather than branching in the shader.
public struct PaletteGpu
{
    /// The ALBEDO array, one slice per palette layer.
    public TextureViewHandle ArrayView = TextureViewHandle.Invalid;
    public TextureViewHandle NormalArrayView = TextureViewHandle.Invalid;
    public TextureViewHandle OrmArrayView = TextureViewHandle.Invalid;
    public TextureViewHandle HeightArrayView = TextureViewHandle.Invalid;

    /// A coverage mask. Null means every layer is opaque.
    public TextureViewHandle MaskArrayView = TextureViewHandle.Invalid;

    /// One tile scale per palette layer. The BASE tile rides the view's own constants, so
    /// editing it never rebuilds this buffer.
    public BufferHandle TileScaleBuffer = BufferHandle.Invalid;

    /// Part of the renderer's bind group cache key, so a rebuild is noticed.
    public ulong Generation;

    public PaletteGpu()
    {
    }
}
