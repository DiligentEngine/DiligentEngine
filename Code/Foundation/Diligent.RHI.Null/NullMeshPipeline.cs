using Diligent.RHI;

namespace Diligent.RHI.Null;

public sealed class NullMeshPipeline : IMeshPipeline
{
    public IPipelineLayout Layout { get; set; } = null!;
}
