using System;
using Diligent.RHI;
using Diligent.RHI.Null;
using Xunit;

namespace Diligent.Render.Tests;

/// A Null encoder whose buffer copies happen as they are recorded, on the Null device's CPU memory,
/// so a test reads back what reached the table.
///
/// The Beef DERIVED from NullCommandEncoder and shadowed one method. The C# NullCommandEncoder is
/// sealed, so this implements ICommandEncoder itself: every member but the buffer copy does
/// nothing, which is all the instance table's upload asks of an encoder. TransitionBuffer and
/// TransitionTexture are the interface's own default implementations over Barrier, so a no-op
/// Barrier covers them.
internal sealed unsafe class CopyingEncoder : ICommandEncoder
{
    private readonly NullDevice m_device;

    public CopyingEncoder(NullDevice device) => m_device = device;

    public void CopyBufferToBuffer(BufferHandle src, ulong srcOffset, BufferHandle dst,
        ulong dstOffset, ulong size)
    {
        byte* from = (byte*)m_device.Map(src);
        byte* to = (byte*)m_device.Map(dst);
        Assert.True((from != null) && (to != null));

        BufferDesc? srcDesc = m_device.Describe(src);
        BufferDesc? dstDesc = m_device.Describe(dst);
        Assert.NotNull(srcDesc);
        Assert.NotNull(dstDesc);
        Assert.True((srcOffset + size) <= srcDesc.Value.Size);
        Assert.True((dstOffset + size) <= dstDesc.Value.Size);

        new ReadOnlySpan<byte>(from + srcOffset, (int)size)
            .CopyTo(new Span<byte>(to + dstOffset, (int)size));
    }

    public IRenderPassEncoder BeginRenderPass(RenderPassDesc desc) =>
        throw new NotSupportedException();

    public IComputePassEncoder BeginComputePass(string? label = null) =>
        throw new NotSupportedException();

    public IRenderBundleEncoder? CreateRenderBundleEncoder(RenderBundleDesc desc) => null;

    public void Barrier(BarrierGroup group)
    {
    }

    public void CopyBufferToTexture(BufferHandle src, TextureHandle dst,
        BufferTextureCopyRegion region)
    {
    }

    public void CopyTextureToBuffer(TextureHandle src, BufferHandle dst,
        BufferTextureCopyRegion region)
    {
    }

    public void CopyTextureToTexture(TextureHandle src, TextureHandle dst,
        TextureCopyRegion region)
    {
    }

    public void Blit(TextureHandle src, TextureHandle dst)
    {
    }

    public void GenerateMipmaps(TextureHandle texture)
    {
    }

    public void ResolveTexture(TextureHandle src, TextureHandle dst)
    {
    }

    public void ResetQuerySet(QuerySetHandle querySet, uint first, uint count)
    {
    }

    public void WriteTimestamp(QuerySetHandle querySet, uint index)
    {
    }

    public void BeginPipelineStatisticsQuery(QuerySetHandle querySet, uint index)
    {
    }

    public void EndPipelineStatisticsQuery(QuerySetHandle querySet, uint index)
    {
    }

    public void ResolveQuerySet(QuerySetHandle querySet, uint first, uint count, BufferHandle dst,
        ulong dstOffset)
    {
    }

    public void BeginDebugLabel(string label, float r = 0, float g = 0, float b = 0, float a = 1)
    {
    }

    public void EndDebugLabel()
    {
    }

    public void InsertDebugLabel(string label, float r = 0, float g = 0, float b = 0, float a = 1)
    {
    }

    public ICommandBuffer Finish() => throw new NotSupportedException();
}
