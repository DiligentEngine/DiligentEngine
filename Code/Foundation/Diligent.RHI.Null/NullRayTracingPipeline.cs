namespace Diligent.RHI.Null;

using Diligent.RHI;

public sealed class NullRayTracingPipeline : IRayTracingPipeline
{
    public IPipelineLayout Layout { get; set; } = null!;
}
