using Diligent.RHI;

namespace Diligent.RHI.Null;

public sealed class NullComputePipeline : IComputePipeline
{
    public IPipelineLayout Layout { get; set; } = null!;
}
