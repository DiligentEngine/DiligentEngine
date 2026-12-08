using System;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Xunit;

namespace Diligent.Render.Backend.Tests;

/// The VIEW FORMAT probe on real devices: an sRGB render target that declares its UNORM twin
/// (TextureDesc.AlternateViewFormat) is cleared to half grey through each view and read back.
///
/// The UNORM view stores the value as given (128), the sRGB view encodes it (188): the same
/// texture, written with or without the sRGB transfer, which is what lets VG blend encoded
/// values into the targets everything else draws linear light into.
///
/// A THEORY PER BACKEND, where the Beef made all three backends inside one case: an xunit row
/// makes the backend part of the test's NAME rather than only of a failure message.
public sealed class ViewFormatProbeTests
{
    private const uint Size = 4;

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void AnSrgbTargetWrittenThroughItsUnormViewStoresTheValueAsGiven(
        ProbeBackend kind)
    {
        // The fixture, for its device alone: this probe needs no shaders, but sharing the
        // fixture is what keeps the backend selection in ONE place.
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (fixture.Device == null)
        {
            Assert.Skip($"no usable {kind} device on this machine");
            return;
        }

        IDevice device = fixture.Device;
        int unorm = ClearThrough(device, TextureFormat.RGBA8Unorm);
        int srgb = ClearThrough(device, TextureFormat.RGBA8UnormSrgb);

        Assert.True((unorm >= 127) && (unorm <= 128),
            $"{kind}: the UNORM view stored {unorm}, the value as given");

        // Encoded: 0.5 linear is 0.735 sRGB.
        Assert.True((srgb >= 187) && (srgb <= 189),
            $"{kind}: the sRGB view stored {srgb}, encoded");
    }

    /// The red the target holds after a half grey clear through a view in `viewFormat`.
    private static int ClearThrough(IDevice device, TextureFormat viewFormat)
    {
        TextureDesc textureDesc = TextureDesc.RenderTarget(TextureFormat.RGBA8UnormSrgb, Size,
            Size, 1, "viewformat.target");
        textureDesc.Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc;
        textureDesc.AlternateViewFormat = TextureFormat.RGBA8Unorm;
        Assert.True(device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target));

        try
        {
            TextureViewDesc viewDesc = new TextureViewDesc
            {
                Format = viewFormat,
            };

            Assert.True(device.CreateTextureView(target, viewDesc).TryGetValue(
                out TextureViewHandle view));
            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

            encoder!.TransitionTexture(target, ResourceState.Undefined,
                ResourceState.RenderTarget);

            RenderPassDesc passDesc = new RenderPassDesc();
            passDesc.ColorAttachments.Add(new ColorAttachment
            {
                View = view,
                LoadOp = LoadOp.Clear,
                StoreOp = StoreOp.Store,
                ClearValue = new ClearColor
                {
                    R = 0.5f,
                    G = 0.5f,
                    B = 0.5f,
                    A = 1.0f,
                },
            });

            IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc);
            pass.End();

            // Readback expects the target already in the copy source state.
            encoder.TransitionTexture(target, ResourceState.RenderTarget,
                ResourceState.CopySrc);

            ICommandBuffer[] buffers = [encoder.Finish()];
            device.GetQueue(QueueType.Graphics, 0).Submit(buffers);
            device.WaitIdle();

            CapturedImage image = RhiTestSupport.Readback(device, target, Size, Size);
            Assert.True(image.Valid);

            int red = image.At(1, 1)[0];

            pool.DestroyEncoder(ref encoder);
            device.DestroyCommandPool(ref pool);
            device.DestroyTextureView(ref view);
            return red;
        }
        finally
        {
            device.DestroyTexture(ref target);
        }
    }
}
