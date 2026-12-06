using System;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Diligent.RHI.Vulkan;
using Xunit;

namespace Diligent.RHI.Vulkan.Integration.Tests;

/// The readback substrate against a REAL device.
///
/// A pixel probe is only worth anything if the pixels it reads are the ones the GPU wrote, so
/// this clears a target to a colour nothing else would produce and checks that exact colour
/// comes back. Everything above it, the whole structural probe idea, rests on this one fact.
///
/// SKIPS rather than fails where there is no Vulkan device: a machine that cannot answer the
/// question has not answered it wrongly.
public class ReadbackSmokeTests
{
    [Fact]
    public void AClearedTargetReadsBackAsTheColourItWasCleared()
    {
        if (!VulkanRhi.CreateBackend(false).TryGetValue(out IBackend? backend))
        {
            Assert.Skip("no Vulkan on this machine");
        }

        try
        {
            IDevice? device = RhiTestSupport.MakeTestDevice(backend);
            if (device == null)
            {
                Assert.Skip("no Vulkan device on this machine");
            }

            try
            {
                const uint Size = 64;

                TextureDesc textureDesc = TextureDesc.RenderTarget(
                    TextureFormat.RGBA8Unorm, Size, Size, 1, "readback.smoke");
                textureDesc.Usage |= TextureUsage.CopySrc;
                Assert.True(device!.CreateTexture(textureDesc)
                    .TryGetValue(out TextureHandle target));

                TextureViewDesc viewDesc = new TextureViewDesc();
                viewDesc.Format = TextureFormat.RGBA8Unorm;
                Assert.True(device.CreateTextureView(target, viewDesc)
                    .TryGetValue(out TextureViewHandle targetView));

                Assert.True(device.CreateCommandPool(QueueType.Graphics)
                    .TryGetValue(out ICommandPool? pool));
                Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

                // A colour no default clear would land on, so a target that was never written
                // cannot pass by accident.
                ClearColor expected = new ClearColor(0.25f, 0.5f, 0.75f, 1.0f);

                encoder!.TransitionTexture(target, ResourceState.Undefined,
                    ResourceState.RenderTarget);

                ColorAttachment attachment = new ColorAttachment();
                attachment.View = targetView;
                attachment.LoadOp = LoadOp.Clear;
                attachment.StoreOp = StoreOp.Store;
                attachment.ClearValue = expected;

                RenderPassDesc passDesc = new RenderPassDesc();
                passDesc.ColorAttachments.Add(attachment);
                passDesc.Label = "readback.smoke";

                IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc);
                Assert.NotNull(pass);
                pass.End();

                // Readback expects the target already in the copy source state.
                encoder.TransitionTexture(target, ResourceState.RenderTarget,
                    ResourceState.CopySrc);

                ICommandBuffer commandBuffer = encoder.Finish();
                Assert.NotNull(commandBuffer);

                IQueue queue = device.GetQueue(QueueType.Graphics);
                Assert.NotNull(queue);

                ICommandBuffer[] buffers = [commandBuffer];
                queue.Submit(buffers);
                device.WaitIdle();

                CapturedImage image = RhiTestSupport.Readback(device, target, Size, Size);

                Assert.True(image.Valid, "the readback completed");
                Assert.Equal(Size, image.Width);
                Assert.Equal(Size, image.Height);

                // Unorm rounding, so within a count or so of the encoded value rather than
                // exact.
                Span<byte> centre = image.At(Size / 2, Size / 2);
                Assert.True(Math.Abs(centre[0] - 64) <= 2, "red");
                Assert.True(Math.Abs(centre[1] - 128) <= 2, "green");
                Assert.True(Math.Abs(centre[2] - 191) <= 2, "blue");
                Assert.Equal(255, centre[3]);

                // And the WHOLE target carries it, so this is a real clear rather than one
                // stray texel.
                uint matching = image.CountWhere(Matches);
                Assert.Equal(Size * Size, matching);

                pool.DestroyEncoder(ref encoder);
                device.DestroyCommandPool(ref pool);
                device.DestroyTextureView(ref targetView);
                device.DestroyTexture(ref target);
            }
            finally
            {
                device!.Destroy();
            }
        }
        finally
        {
            backend!.Destroy();
        }
    }

    /// A named method rather than a lambda, because a `Func` cannot take a span: the same
    /// reason RhiTestSupport's own predicate is a delegate type.
    private static bool Matches(ReadOnlySpan<byte> rgba) =>
        (Math.Abs(rgba[0] - 64) <= 2) && (Math.Abs(rgba[1] - 128) <= 2)
        && (Math.Abs(rgba[2] - 191) <= 2);
}
