namespace Diligent.RHI.Null;

using Diligent.RHI;

public sealed class NullComputePipeline : IComputePipeline
{
    public IPipelineLayout Layout { get; set; } = null!;
}
