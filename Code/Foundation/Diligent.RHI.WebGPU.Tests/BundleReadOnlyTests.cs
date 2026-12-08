using System;
using Diligent.Core.Logging;
using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// A render bundle that may write depth, executed in a pass that holds depth read-only, is
/// named with its pass: a browser's WebGPU refuses it and fails the whole submit, while native
/// wgpu lets it through, so nothing else here would say which bundle and which pass.
///
/// It takes the shared collection: swapping the global logger is process wide state, and a
/// suite running beside it would have its own records land in this ring.
[Collection(SharedGlobals.Name)]
public sealed class BundleReadOnlyTests
{
    [Fact]
    public void ABundleThatMayWriteDepthInAReadOnlyDepthPassIsNamed()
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
            TextureDesc depthDesc =
                TextureDesc.DepthBuffer(TextureFormat.Depth32Float, 4, 4);

            // A read-only depth pass needs Sampled.
            depthDesc.Usage = TextureUsage.DepthStencil | TextureUsage.Sampled;
            Assert.True(device.CreateTexture(depthDesc).TryGetValue(
                out TextureHandle depthTexture));

            TextureViewDesc depthViewDesc = new TextureViewDesc
            {
                Format = TextureFormat.Depth32Float,
            };

            Assert.True(device.CreateTextureView(depthTexture, depthViewDesc).TryGetValue(
                out TextureViewHandle depthView));

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));

            void Run(bool bundleDepthReadOnly, string bundleLabel)
            {
                Assert.True(pool!.CreateEncoder().TryGetValue(
                    out ICommandEncoder? encoder));

                RenderBundleDesc bundleDesc = new RenderBundleDesc
                {
                    DepthStencilFormat = TextureFormat.Depth32Float,
                    DepthReadOnly = bundleDepthReadOnly,
                    Width = 4,
                    Height = 4,
                    Label = bundleLabel,
                };

                IRenderBundleEncoder? bundleEncoder =
                    encoder!.CreateRenderBundleEncoder(bundleDesc);
                Assert.NotNull(bundleEncoder);
                IRenderBundle bundle = bundleEncoder!.Finish();

                RenderPassDesc pass = new RenderPassDesc
                {
                    Label = "overlay",
                    DepthStencilAttachment = new DepthStencilAttachment
                    {
                        View = depthView,
                        DepthReadOnly = true,
                    },
                };

                IRenderPassEncoder passEncoder = encoder.BeginRenderPass(pass);
                IRenderBundle[] bundles = [bundle];
                passEncoder.ExecuteBundles(bundles);
                passEncoder.End();
                _ = encoder.Finish();
            }

            RingLogger ring = new RingLogger(32, LogLevel.Error, "bundle-read-only");
            ILogger? previous = GlobalLogger.Detach();
            GlobalLogger.Init(ring);

            try
            {
                Run(true, "reader");
                int afterMatching = ring.Count;
                Run(false, "writer");

                Assert.Equal(0, afterMatching);
                Assert.Equal(1, ring.Count);

                string message = new string(ring.GetMessage(0));
                Assert.Contains("'writer'", message, StringComparison.Ordinal);
                Assert.Contains("depth", message, StringComparison.Ordinal);
                Assert.Contains("'overlay'", message, StringComparison.Ordinal);
            }
            finally
            {
                // The ring is the test's; put back whatever was installed.
                _ = GlobalLogger.Detach();
                if (previous != null)
                {
                    GlobalLogger.Init(previous);
                }
            }

            Assert.False(device.IsLost());
            device.DestroyCommandPool(ref pool);
            device.DestroyTextureView(ref depthView);
            device.DestroyTexture(ref depthTexture);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }
}
