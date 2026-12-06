namespace Diligent.RHI;

/// How a resource is being used right now, which is what a barrier transitions between.
///
/// A flag set rather than a single value because a resource can legitimately be in several
/// read states at once, and a barrier into a combined read state is cheaper than several
/// separate ones. WRITE states must stand alone: two writers, or a writer beside a reader,
/// is the race a barrier exists to prevent.
public enum ResourceState : uint
{
    Undefined = 0,
    VertexBuffer = 1,
    IndexBuffer = 2,
    UniformBuffer = 4,
    ShaderRead = 8,
    ShaderWrite = 16,
    RenderTarget = 32,
    DepthStencilWrite = 64,
    DepthStencilRead = 128,
    IndirectArgument = 256,
    CopySrc = 512,
    CopyDst = 1024,
    Present = 2048,
    InputAttachment = 4096,
    /// Every use at once. Correct but pessimistic: it forces the widest barrier there is.
    General = 8192,
    AccelStructRead = 16384,
    AccelStructWrite = 32768,
}
