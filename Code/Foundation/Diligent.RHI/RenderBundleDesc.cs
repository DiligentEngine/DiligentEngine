using System.Runtime.CompilerServices;

namespace Diligent.RHI;

/// A render bundle's TARGET SIGNATURE, so it can be validated against, and replayed into, the
/// passes it is compatible with.
///
/// A bundle records draws without a pass, so it has to state up front what it records for: the
/// attachment formats and sample count a pass must match.
public struct RenderBundleDesc
{
    /// The Beef declared `TextureFormat[RhiLimits.MaxColorAttachments]`, a fixed buffer in the
    /// struct; an inline array is C#'s counterpart. Undefined is 0, so a defaulted one is the
    /// Beef's `.(.Undefined,)`.
    public ColorFormatArray ColorFormats;

    public uint ColorFormatCount = 0;
    public TextureFormat DepthStencilFormat = TextureFormat.Undefined;

    /// Whether the bundle leaves the aspect unwritten. WebGPU VALIDATES these against the
    /// executing pass, a read only pass accepting only read only bundles; Vulkan and DX12 bundles
    /// carry no such state and ignore them.
    public bool DepthReadOnly = false;

    public bool StencilReadOnly = false;
    public uint SampleCount = 1;

    /// The bundle's own viewport and scissor, being a sub rectangle of the target for something
    /// like split screen. A Vulkan secondary or a DX12 bundle records this up front, since it
    /// cannot inherit the parent pass's dynamic viewport state.
    public int ViewportX = 0;

    public int ViewportY = 0;
    public uint Width = 0;
    public uint Height = 0;
    public string? Label = null;

    public RenderBundleDesc()
    {
    }
}

/// One colour attachment's worth of format per slot the RHI allows.
[InlineArray(RhiLimits.MaxColorAttachments)]
public struct ColorFormatArray
{
    private TextureFormat m_element;
}
