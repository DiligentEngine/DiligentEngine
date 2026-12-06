using Diligent.RHI;

namespace Diligent.RHI.Null;

public sealed class NullRayTracingPipeline : IRayTracingPipeline
{
    public IPipelineLayout Layout { get; set; } = null!;
}
