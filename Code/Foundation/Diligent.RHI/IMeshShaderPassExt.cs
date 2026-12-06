namespace Diligent.RHI;

/// The mesh shader half of a render pass encoder.
///
/// Kept off IRenderPassEncoder so a backend without mesh shaders implements nothing extra. A
/// caller finds out by CASTING the encoder to this, which answers null when the backend has no
/// mesh shaders, rather than by making a call that quietly does nothing.
public interface IMeshShaderPassExt
{
    void SetMeshPipeline(MeshPipelineHandle pipeline);

    /// Dispatches a grid of mesh WORKGROUPS. The analogue of a draw, except the shader produces
    /// the primitives.
    void DrawMeshTasks(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1);

    void DrawMeshTasksIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0);

    /// Indirect, with the DRAW COUNT itself read from a buffer, so the GPU decides how many
    /// dispatches happen and the CPU never learns the number.
    void DrawMeshTasksIndirectCount(BufferHandle buffer, ulong offset, BufferHandle countBuffer,
        ulong countOffset, uint maxDrawCount, uint stride);
}
