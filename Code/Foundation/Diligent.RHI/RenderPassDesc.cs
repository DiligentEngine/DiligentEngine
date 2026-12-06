namespace Diligent.RHI;

public struct RenderPassDesc
{
    public ColorAttachmentList ColorAttachments = new ColorAttachmentList();

    /// Null for a colour only pass.
    public DepthStencilAttachment? DepthStencilAttachment = null;

    /// Timestamps written at pass begin and end. Invalid for neither.
    public QuerySetHandle TimestampQuerySet = QuerySetHandle.Invalid;

    public uint BeginTimestampIndex = 0;
    public uint EndTimestampIndex = 0;

    /// The set BeginOcclusionQuery and EndOcclusionQuery will write into. WebGPU REQUIRES it
    /// declared here at pass begin; Vulkan and DX12 receive the set in the call itself and need
    /// nothing, though the validation layer cross checks the two agree.
    public QuerySetHandle OcclusionQuerySet = QuerySetHandle.Invalid;

    /// How draws are supplied. Set SecondaryCommandBuffers to execute render bundles into this
    /// pass: Vulkan must know at begin time, and the others ignore it.
    public RenderPassContents Contents = RenderPassContents.Inline;

    public string? Label = null;

    public RenderPassDesc()
    {
    }
}
