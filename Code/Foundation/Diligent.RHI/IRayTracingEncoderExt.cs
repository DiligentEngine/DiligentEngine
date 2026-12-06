using System;

namespace Diligent.RHI;

/// The ray tracing half of a command encoder, reached by CASTING the encoder to this: it answers
/// null on a backend without ray tracing.
///
/// It carries its own SetBindGroup and SetPushConstants because ray tracing binds against its own
/// pipeline outside any render or compute pass, so the pass encoders' versions do not apply.
public unsafe interface IRayTracingEncoderExt
{
    /// Builds a bottom level structure. Triangles and boxes may both be given: a structure can
    /// hold several geometries.
    void BuildBottomLevelAccelStruct(AccelStructHandle dst, BufferHandle scratchBuffer,
        ulong scratchOffset, ReadOnlySpan<AccelStructGeometryTriangles> triangles,
        ReadOnlySpan<AccelStructGeometryAABBs> aabbs);

    /// Builds a top level structure from a buffer of instances, each naming a bottom level by
    /// device address.
    void BuildTopLevelAccelStruct(AccelStructHandle dst, BufferHandle scratchBuffer,
        ulong scratchOffset, BufferHandle instanceBuffer, ulong instanceOffset,
        uint instanceCount);

    void SetRayTracingPipeline(RayTracingPipelineHandle pipeline);

    void SetBindGroup(uint index, BindGroupHandle group,
        ReadOnlySpan<uint> dynamicOffsets = default);

    void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data);

    /// Dispatches a grid of rays. Each shader binding table is a buffer region with an offset and
    /// a stride, which is how the driver finds the shader for a given hit.
    void TraceRays(
        BufferHandle raygenSBT, ulong raygenOffset, ulong raygenStride,
        BufferHandle missSBT, ulong missOffset, ulong missStride,
        BufferHandle hitSBT, ulong hitOffset, ulong hitStride,
        uint width, uint height, uint depth = 1);
}
