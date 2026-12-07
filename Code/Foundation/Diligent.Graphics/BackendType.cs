namespace Diligent.Graphics;

/// Which RHI backend a GraphicsDevice is built on.
///
/// Null is a REAL option, not a placeholder: it is what CI, servers and the headless tests run on,
/// and it is the reference for what a GPU backend has to provide.
public enum BackendType : byte
{
    Vulkan,
    DX12,
    Null,
    WebGPU,
}
