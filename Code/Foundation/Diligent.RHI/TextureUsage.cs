using System;

namespace Diligent.RHI;

/// What a texture may be used for, declared at creation for the same reason as BufferUsage.
[Flags]
public enum TextureUsage : uint
{
    None = 0,
    CopySrc = 1,
    CopyDst = 2,
    Sampled = 4,
    Storage = 8,
    RenderTarget = 16,
    DepthStencil = 32,
    /// Read within a render pass at the same pixel, which is what a tiler can keep in tile
    /// memory instead of writing out and reading back.
    InputAttachment = 64,
}
