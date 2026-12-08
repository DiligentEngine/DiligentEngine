using System;
using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// Mip generation and a scaling blit, which WebGPU has no image blit for.
///
/// Both go through an internal fullscreen RENDER PASS instead (see WebGpuBlitHelper) so this is
/// the case that proves that pass samples and writes what it should, rather than that a call
/// was made.
public sealed unsafe class BlitTests
{
    [Fact]
    public void AMipChainAndAScalingBlitCarryTheColour()
    {
        WebGpuBackend backend = new WebGpuBackend();
        IDevice? device = WebGpuTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable WebGPU adapter on this machine");
            return;
        }

        try
        {
            IQueue queue = device.GetQueue(QueueType.Graphics, 0);

            // An 8x8 texture with a four mip chain, solid green at mip 0.
            TextureDesc mipDesc = new TextureDesc
            {
                Format = TextureFormat.RGBA8Unorm,
                Width = 8,
                Height = 8,
                MipLevelCount = 4,
                Usage = TextureUsage.Sampled | TextureUsage.CopyDst | TextureUsage.CopySrc,
            };

            Assert.True(device.CreateTexture(mipDesc).TryGetValue(
                out TextureHandle mipTexture));

            byte[] texels = new byte[8 * 8 * 4];
            for (int i = 0; i < 64; i++)
            {
                texels[(i * 4) + 0] = 0;
                texels[(i * 4) + 1] = 255;
                texels[(i * 4) + 2] = 0;
                texels[(i * 4) + 3] = 255;
            }

            Assert.True(queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch));
            TextureDataLayout layout = new TextureDataLayout
            {
                BytesPerRow = 32,
                RowsPerImage = 8,
            };

            batch!.WriteTexture(mipTexture, texels, layout, new Extent3D(8, 8, 1));
            Assert.False(batch.Submit().IsError);
            queue.DestroyTransferBatch(ref batch);

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));

            BufferDesc readbackDesc = new BufferDesc
            {
                // Sized for the 4x4 blit readback below too.
                Size = 4 * 256,
                Usage = BufferUsage.CopyDst,
                Memory = MemoryLocation.GpuToCpu,
            };

            Assert.True(device.CreateBuffer(readbackDesc).TryGetValue(
                out BufferHandle readback));

            // Mip 3 is 1x1. A solid colour chain has to stay solid through every level, so a
            // downsample that sampled the wrong level or the wrong place shows up here.
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            encoder!.GenerateMipmaps(mipTexture);

            BufferTextureCopyRegion region = new BufferTextureCopyRegion
            {
                BytesPerRow = 256,
                RowsPerImage = 1,
                TextureMipLevel = 3,
                TextureExtent = new Extent3D(1, 1, 1),
            };

            encoder.CopyTextureToBuffer(mipTexture, readback, region);

            ICommandBuffer[] first = [encoder.Finish()];
            queue.Submit(first, fence, 1);
            Assert.True(fence!.Wait(1, ulong.MaxValue));

            byte* pixel = (byte*)device.Map(readback);
            Assert.True(pixel != null);
            Assert.Equal(0, pixel[0]);
            Assert.Equal(255, pixel[1]);
            Assert.Equal(0, pixel[2]);
            Assert.Equal(255, pixel[3]);
            device.Unmap(readback);

            // The scaling blit: the 8x8 green source into a 4x4 target of a DIFFERENT format,
            // which is the case a copy could not serve.
            TextureDesc blitDesc = TextureDesc.RenderTarget(TextureFormat.BGRA8Unorm, 4, 4);
            blitDesc.Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc;
            Assert.True(device.CreateTexture(blitDesc).TryGetValue(
                out TextureHandle blitTarget));

            Assert.True(pool.CreateEncoder().TryGetValue(out ICommandEncoder? blitEncoder));
            blitEncoder!.Blit(mipTexture, blitTarget);

            BufferTextureCopyRegion blitRegion = new BufferTextureCopyRegion
            {
                BytesPerRow = 256,
                RowsPerImage = 4,
                TextureExtent = new Extent3D(4, 4, 1),
            };

            blitEncoder.CopyTextureToBuffer(blitTarget, readback, blitRegion);

            ICommandBuffer[] second = [blitEncoder.Finish()];
            queue.Submit(second, fence, 2);
            Assert.True(fence.Wait(2, ulong.MaxValue));

            pixel = (byte*)device.Map(readback);
            Assert.True(pixel != null);

            // BGRA order now, so the channels come back swapped from the source's RGBA.
            Assert.Equal(0, pixel[0]);
            Assert.Equal(255, pixel[1]);
            Assert.Equal(0, pixel[2]);
            device.Unmap(readback);

            Assert.False(device.IsLost());

            device.DestroyFence(ref fence);
            device.DestroyBuffer(ref readback);
            device.DestroyCommandPool(ref pool);
            device.DestroyTexture(ref blitTarget);
            device.DestroyTexture(ref mipTexture);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// Blit capability is the ALLOWLIST of WebGPU's renderable colour formats.
    ///
    /// The predicate decides whether texture creation widens usage to RenderAttachment for a
    /// mip chain, so a format WebGPU cannot render must answer no or creation fails outright.
    /// As an exclusion list it named the BC formats and forgot ASTC and the 8 bit snorms.
    [Fact]
    public void BlitCapableIsTheRenderableColourFormatsOnly()
    {
        // No device needed for the predicate itself. Every compressed, depth and stencil
        // format must say no, whatever the enumerator.
        foreach (TextureFormat format in Enum.GetValues<TextureFormat>())
        {
            if (TextureFormats.IsCompressed(format) || TextureFormats.IsDepthFormat(format)
                || (format == TextureFormat.Stencil8)
                || (format == TextureFormat.Undefined))
            {
                Assert.False(WebGpuConversions.IsBlitCapableFormat(format),
                    $"{format} must not be blit capable");
            }
        }

        // ASTC was the fall through the exclusion list missed; BC was always excluded.
        Assert.False(WebGpuConversions.IsBlitCapableFormat(TextureFormat.ASTC4x4Unorm));
        Assert.False(WebGpuConversions.IsBlitCapableFormat(TextureFormat.ASTC8x8UnormSrgb));
        Assert.False(WebGpuConversions.IsBlitCapableFormat(TextureFormat.BC7RGBAUnormSrgb));

        // Not renderable in WebGPU core either.
        Assert.False(WebGpuConversions.IsBlitCapableFormat(TextureFormat.R8Snorm));
        Assert.False(WebGpuConversions.IsBlitCapableFormat(TextureFormat.RG8Snorm));
        Assert.False(WebGpuConversions.IsBlitCapableFormat(TextureFormat.RGBA8Snorm));
        Assert.False(WebGpuConversions.IsBlitCapableFormat(TextureFormat.RGBA16Unorm));
        Assert.False(WebGpuConversions.IsBlitCapableFormat(TextureFormat.RGB9E5Float));
        Assert.False(WebGpuConversions.IsBlitCapableFormat(TextureFormat.RG11B10Float));

        // The renderable set the mip blit actually targets.
        Assert.True(WebGpuConversions.IsBlitCapableFormat(TextureFormat.RGBA8Unorm));
        Assert.True(WebGpuConversions.IsBlitCapableFormat(TextureFormat.RGBA8UnormSrgb));
        Assert.True(WebGpuConversions.IsBlitCapableFormat(TextureFormat.BGRA8UnormSrgb));
        Assert.True(WebGpuConversions.IsBlitCapableFormat(TextureFormat.RGBA16Float));
        Assert.True(WebGpuConversions.IsBlitCapableFormat(TextureFormat.R32Float));
        Assert.True(WebGpuConversions.IsBlitCapableFormat(TextureFormat.RGB10A2Unorm));

        // On a live device: a mip chained texture in a format that is NOT blit capable must
        // still be creatable, usage never widened, and GenerateMipmaps a clean no-op on it.
        WebGpuBackend backend = new WebGpuBackend();
        IDevice? device = WebGpuTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable WebGPU adapter on this machine");
            return;
        }

        try
        {
            TextureDesc desc = new TextureDesc
            {
                Format = TextureFormat.RGBA8Snorm,
                Width = 16,
                Height = 16,
                MipLevelCount = 3,
                Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            };

            Assert.True(device.CreateTexture(desc).TryGetValue(out TextureHandle texture),
                "a non blit capable mip chain still creates");

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

            // Not blit capable: a no-op, and no validation error.
            encoder!.GenerateMipmaps(texture);

            ICommandBuffer[] buffers = [encoder.Finish()];
            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            device.GetQueue(QueueType.Graphics, 0).Submit(buffers, fence, 1);
            Assert.True(fence!.Wait(1, ulong.MaxValue));
            Assert.False(device.IsLost());

            pool.DestroyEncoder(ref encoder);
            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyTexture(ref texture);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }
}
