using System;
using System.Collections.Generic;
using Diligent.RHI;
using Diligent.RHI.DX12;
using Diligent.RHI.TestSupport;
using Xunit;

namespace Diligent.Render.Backend.Tests;

/// DX12's descriptor limits, on a real device. The CPU descriptor heaps page, so more views than
/// one page holds all get their descriptors; and bind groups of the same samplers share one
/// shader visible sampler table, so more groups than that heap's 2048 slots still bind.
///
/// WINDOWS ONLY, checked at run time rather than by `#if BF_PLATFORM_WINDOWS` around the file:
/// the C# DX12 backend is one assembly with a platform floor, so the reference compiles
/// everywhere and the case skips where there is no D3D12.
public sealed class DxDescriptorLimitTests
{
    /// 4097 views, each written into a group: one more SRV than the first CPU page holds (a full
    /// heap handed out a zero handle, and the view was written through it). And 4097 groups on
    /// one sampler: more than the shader visible sampler heap has slots (each group took its own
    /// table), and more than the CPU sampler heap has (a sharing group still took slots there).
    [Fact]
    public void ViewsPastAPageAndGroupsPastTheSamplerHeapAllGetTheirDescriptors()
    {
        const int Groups = 4097;

        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
        {
            Assert.Skip("D3D12 is a Windows backend");
            return;
        }

        if (!DxRhi.CreateBackend(false).TryGetValue(out IBackend? backend))
        {
            Assert.Skip("no DX12 on this machine");
            return;
        }

        try
        {
            IDevice? device = RhiTestSupport.MakeTestDevice(backend);
            if (device == null)
            {
                Assert.Skip("no DX12 device on this machine");
                return;
            }

            TextureDesc textureDesc = new TextureDesc
            {
                Label = "DxDescriptorLimitTests.texture",
                Format = TextureFormat.RGBA8Unorm,
                Width = 4,
                Height = 4,
                Usage = TextureUsage.Sampled,
            };

            Assert.True(device.CreateTexture(textureDesc).TryGetValue(
                out TextureHandle texture));
            Assert.True(device.CreateSampler(new SamplerDesc
            {
                Label = "DxDescriptorLimitTests.sampler",
            }).TryGetValue(out SamplerHandle sampler));

            BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc
            {
                Label = "DxDescriptorLimitTests.layout",
                Entries = new BindGroupLayoutEntry[]
                {
                    BindGroupLayoutEntry.SampledTexture(0, ShaderStage.Fragment),
                    BindGroupLayoutEntry.Sampler(0, ShaderStage.Fragment),
                },
            };

            Assert.True(device.CreateBindGroupLayout(layoutDesc).TryGetValue(
                out BindGroupLayoutHandle layout));

            List<TextureViewHandle> views = [];
            List<BindGroupHandle> groups = [];
            bool allMade = true;

            for (int i = 0; i < Groups; i++)
            {
                if (!device.CreateTextureView(texture, new TextureViewDesc
                {
                    Label = "DxDescriptorLimitTests.view",
                }).TryGetValue(out TextureViewHandle view))
                {
                    allMade = false;
                    break;
                }

                views.Add(view);

                BindGroupDesc groupDesc = new BindGroupDesc
                {
                    Label = "DxDescriptorLimitTests.group",
                    Layout = layout,
                    Entries = new BindGroupEntry[]
                    {
                        BindGroupEntry.TextureEntry(view),
                        BindGroupEntry.SamplerEntry(sampler),
                    },
                };

                if (!device.CreateBindGroup(groupDesc).TryGetValue(
                    out BindGroupHandle group))
                {
                    allMade = false;
                    break;
                }

                groups.Add(group);
            }

            Assert.True(allMade, $"{groups.Count} of {Groups} groups made");

            for (int i = 0; i < groups.Count; i++)
            {
                BindGroupHandle group = groups[i];
                device.DestroyBindGroup(ref group);
            }

            for (int i = 0; i < views.Count; i++)
            {
                TextureViewHandle view = views[i];
                device.DestroyTextureView(ref view);
            }

            device.DestroyBindGroupLayout(ref layout);
            device.DestroySampler(ref sampler);
            device.DestroyTexture(ref texture);
            device.Destroy();
        }
        finally
        {
            backend!.Destroy();
        }
    }
}
