namespace Diligent.RHI.Null;

using Diligent.RHI;

public sealed class NullMeshPipeline : IMeshPipeline
{
    public IPipelineLayout Layout { get; set; } = null!;
}
