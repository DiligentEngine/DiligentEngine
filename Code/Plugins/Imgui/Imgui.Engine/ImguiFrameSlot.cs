using Diligent.RHI;

namespace Imgui;

/// One frame in flight's own geometry, projection and bindings.
///
/// PER FRAME because the GPU may still be reading last frame's vertices while this one is
/// being written: one shared buffer would have the interface tearing under its own overlay.
internal sealed class ImguiFrameSlot
{
    public BufferHandle Vertices = BufferHandle.Invalid;
    public ulong VertexCapacity;
    public BufferHandle Indices = BufferHandle.Invalid;
    public ulong IndexCapacity;
    public BufferHandle Projection = BufferHandle.Invalid;
    public BindGroupHandle Bindings = BindGroupHandle.Invalid;
}
