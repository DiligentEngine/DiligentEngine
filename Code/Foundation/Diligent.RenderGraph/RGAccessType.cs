namespace Diligent.RenderGraph;

/// How a pass touches a resource.
///
/// This is what the barrier solver reasons in: each one maps to the resource state the hardware
/// has to be in, and reads and writes are told apart so a hazard between two passes is a fact
/// about the declarations rather than a guess.
public enum RGAccessType : byte
{
    // ---- reads ----
    ReadTexture,
    ReadBuffer,
    ReadDepthStencil,

    /// Sampling a DEPTH texture in a shader. Like a texture read, being sampled rather than
    /// attached, except that the layout has to be the depth read one rather than the shader read
    /// one.
    SampleDepthStencil,
    ReadCopySrc,

    // ---- writes ----
    WriteColorTarget,
    WriteDepthTarget,
    WriteStorage,
    WriteCopyDst,

    // ---- both ----
    ReadWriteStorage,
    ReadWriteDepthTarget,
    ReadWriteColorTarget,
}
