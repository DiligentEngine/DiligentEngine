using System;

namespace Diligent.RHI;

public struct RayTracingPipelineDesc
{
    public PipelineLayoutHandle Layout = PipelineLayoutHandle.Invalid;

    /// Every shader the pipeline contains. The groups below index into this.
    public ReadOnlyMemory<ProgrammableStage> Stages = default;

    public ReadOnlyMemory<RayTracingShaderGroup> Groups = default;

    /// How deep TraceRay may nest. Declared up front because the driver sizes the stack from it,
    /// and exceeding it is undefined rather than diagnosed.
    public uint MaxRecursionDepth = 1;

    public uint MaxPayloadSize = 0;
    public uint MaxAttributeSize = 0;
    public PipelineCacheHandle Cache = PipelineCacheHandle.Invalid;
    public string? Label = null;

    public RayTracingPipelineDesc()
    {
    }
}
