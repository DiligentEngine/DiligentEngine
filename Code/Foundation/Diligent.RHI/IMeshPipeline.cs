namespace Diligent.RHI;

/// A compiled mesh shader pipeline, replacing the vertex stages with task and mesh.
public interface IMeshPipeline
{
    IPipelineLayout Layout { get; }
}
