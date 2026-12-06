using Diligent.RHI;

namespace Diligent.RenderGraph;

/// The access maths: which accesses read, which write, and what state each needs.
public static class RGAccess
{
    public static bool IsRead(RGAccessType type) => type switch
    {
        RGAccessType.ReadTexture or RGAccessType.ReadBuffer or RGAccessType.ReadDepthStencil
            or RGAccessType.SampleDepthStencil or RGAccessType.ReadCopySrc
            or RGAccessType.ReadWriteStorage or RGAccessType.ReadWriteDepthTarget
            or RGAccessType.ReadWriteColorTarget => true,
        _ => false,
    };

    public static bool IsWrite(RGAccessType type) => type switch
    {
        RGAccessType.WriteColorTarget or RGAccessType.WriteDepthTarget
            or RGAccessType.WriteStorage or RGAccessType.WriteCopyDst
            or RGAccessType.ReadWriteStorage or RGAccessType.ReadWriteDepthTarget
            or RGAccessType.ReadWriteColorTarget => true,
        _ => false,
    };

    /// The resource state an access needs, which is the currency the barriers are in.
    public static ResourceState ToResourceState(RGAccessType type) => type switch
    {
        RGAccessType.ReadTexture => ResourceState.ShaderRead,
        RGAccessType.ReadBuffer => ResourceState.ShaderRead,

        // The depth read layout rather than the shader read one, even though this is a sample: a
        // depth format demands it.
        RGAccessType.ReadDepthStencil => ResourceState.DepthStencilRead,
        RGAccessType.SampleDepthStencil => ResourceState.DepthStencilRead,
        RGAccessType.ReadCopySrc => ResourceState.CopySrc,
        RGAccessType.WriteColorTarget => ResourceState.RenderTarget,
        RGAccessType.WriteDepthTarget => ResourceState.DepthStencilWrite,
        RGAccessType.WriteStorage => ResourceState.ShaderWrite,
        RGAccessType.WriteCopyDst => ResourceState.CopyDst,
        RGAccessType.ReadWriteStorage => ResourceState.ShaderWrite | ResourceState.ShaderRead,
        RGAccessType.ReadWriteDepthTarget => ResourceState.DepthStencilWrite,
        RGAccessType.ReadWriteColorTarget => ResourceState.RenderTarget,

        // The Beef's switch covered every case and needed no default; a C# switch expression
        // needs an arm for a value outside the enum, which Raptor answers the same way.
        _ => ResourceState.Undefined,
    };
}
