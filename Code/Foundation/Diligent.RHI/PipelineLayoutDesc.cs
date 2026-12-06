using System;

namespace Diligent.RHI;

public struct PipelineLayoutDesc
{
    /// In binding order: index zero here is group zero in the shader.
    public ReadOnlyMemory<BindGroupLayoutHandle> BindGroupLayouts = default;

    public ReadOnlyMemory<PushConstantRange> PushConstantRanges = default;
    public string? Label = null;

    public PipelineLayoutDesc()
    {
    }
}
