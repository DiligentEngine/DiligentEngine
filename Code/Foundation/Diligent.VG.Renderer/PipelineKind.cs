namespace Diligent.VG.Renderer;

/// The fragment shader and role families that need a pipeline per blend mode.
///
/// The stencil WRITE pipelines are absent because they are colour masked: they write no colour, so
/// the blend state does not reach them.
public enum PipelineKind : byte
{
    Default,
    DistanceField,
    GradRadial,
    GradConic,
    Cover,
    CoverRadial,
    CoverConic,
    BoxShadow,

    /// Analytic boxes, with their own vertex layout and shaders.
    Box,

    /// Layer composites, which sample a premultiplied target.
    Layer,

    /// Runs of the others in one draw (UnifiedBatch), with a vertex layout and shaders of their
    /// own. Keep last: Count follows it.
    Unified,
}

/// The count of pipeline kinds, as a constant the pipeline tables size themselves by.
///
/// A static class beside the enum, where the Beef declared the constant INSIDE it: a C# enum
/// holds nothing but its members.
public static class PipelineKinds
{
    public const int Count = (int)PipelineKind.Unified + 1;
}
