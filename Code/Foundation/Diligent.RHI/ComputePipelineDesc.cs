namespace Diligent.RHI;

public struct ComputePipelineDesc
{
    public PipelineLayoutHandle Layout = PipelineLayoutHandle.Invalid;
    public ProgrammableStage Compute = new ProgrammableStage();
    public PipelineCacheHandle Cache = PipelineCacheHandle.Invalid;
    public string? Label = null;

    public ComputePipelineDesc()
    {
    }
}
