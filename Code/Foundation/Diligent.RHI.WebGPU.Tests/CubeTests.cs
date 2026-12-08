using System;
using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// The IBL and sky shape: render INTO per face 2D views of a cube, then sample the CUBE view
/// and prove through a readback that the right face came back.
///
/// Two view dimensions over one texture is the part that goes wrong quietly. A layer view that
/// ignored its base array layer, or a cube view built with the wrong layer count, still creates
/// and still draws; only the pixel says which face was fetched.
///
/// The WGSL binds at 100 and 300, which are the SHIFTED numbers the register space table
/// produces for an SRV and a sampler. So this is also the case that proves the shift the
/// bind group layout declares is the one the shader actually reads.
public sealed unsafe class CubeTests
{
    private static ReadOnlySpan<byte> CubeWgsl => """
        @group(0) @binding(100) var environmentCube : texture_cube<f32>;
        @group(0) @binding(300) var environmentSampler : sampler;
        @vertex fn vertexMain(@builtin(vertex_index) index : u32)
            -> @builtin(position) vec4f {
          let uv = vec2f(f32((index << 1u) & 2u), f32(index & 2u));
          return vec4f(uv * 2.0 - 1.0, 0.0, 1.0);
        }
        @fragment fn fragmentMain() -> @location(0) vec4f {
          return textureSampleLevel(environmentCube, environmentSampler,
                                    vec3f(1.0, 0.0, 0.0), 0.0);
        }
        """u8;

    [Fact]
    public void ACubeViewSamplesTheFaceThatWasRenderedIntoIt()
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

            TextureDesc cubeDesc = new TextureDesc
            {
                Format = TextureFormat.RGBA8Unorm,
                Width = 4,
                Height = 4,
                ArrayLayerCount = 6,
                Usage = TextureUsage.RenderTarget | TextureUsage.Sampled,
            };

            Assert.True(device.CreateTexture(cubeDesc).TryGetValue(out TextureHandle cube));

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

            // Each face is cleared to its OWN red level through its own 2D layer view, so a
            // view that ignored baseArrayLayer would leave five faces at whatever face 0 got.
            TextureViewHandle[] faceViews = new TextureViewHandle[6];
            for (uint face = 0; face < 6; face++)
            {
                TextureViewDesc faceDesc = new TextureViewDesc
                {
                    Format = TextureFormat.RGBA8Unorm,
                    Dimension = TextureViewDimension.Texture2D,
                    BaseArrayLayer = face,
                    ArrayLayerCount = 1,
                };

                Assert.True(device.CreateTextureView(cube, faceDesc).TryGetValue(
                    out faceViews[face]));

                RenderPassDesc pass = new RenderPassDesc();
                ColorAttachment color = new ColorAttachment
                {
                    View = faceViews[face],
                    ClearValue = new ClearColor
                    {
                        R = (face + 1) / 8.0f,
                        G = 0,
                        B = 0,
                        A = 1,
                    },
                };

                pass.ColorAttachments.Add(color);
                encoder!.BeginRenderPass(pass).End();
            }

            TextureViewDesc cubeViewDesc = new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
                Dimension = TextureViewDimension.TextureCube,
                ArrayLayerCount = 6,
            };

            Assert.True(device.CreateTextureView(cube, cubeViewDesc).TryGetValue(
                out TextureViewHandle cubeView));

            Assert.True(device.CreateSampler(new SamplerDesc()).TryGetValue(
                out SamplerHandle sampler));

            BindGroupLayoutEntry[] layoutEntries =
            [
                BindGroupLayoutEntry.SampledTexture(0, ShaderStage.Fragment,
                    TextureViewDimension.TextureCube),
                BindGroupLayoutEntry.Sampler(0, ShaderStage.Fragment),
            ];

            BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc
            {
                Entries = layoutEntries,
            };

            Assert.True(device.CreateBindGroupLayout(layoutDesc).TryGetValue(
                out BindGroupLayoutHandle layout));

            BindGroupEntry[] groupEntries =
            [
                BindGroupEntry.TextureEntry(cubeView),
                BindGroupEntry.SamplerEntry(sampler),
            ];

            BindGroupDesc groupDesc = new BindGroupDesc
            {
                Layout = layout,
                Entries = groupEntries,
            };

            Assert.True(device.CreateBindGroup(groupDesc).TryGetValue(
                out BindGroupHandle group));

            ShaderModuleDesc moduleDesc = new ShaderModuleDesc
            {
                Code = CubeWgsl.ToArray(),
            };

            Assert.True(device.CreateShaderModule(moduleDesc).TryGetValue(
                out ShaderModuleHandle module));

            PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
            {
                BindGroupLayouts = new BindGroupLayoutHandle[] { layout },
            };

            Assert.True(device.CreatePipelineLayout(pipelineLayoutDesc).TryGetValue(
                out PipelineLayoutHandle pipelineLayout));

            ColorTargetState target = new ColorTargetState
            {
                Format = TextureFormat.RGBA8Unorm,
            };

            FragmentState fragment = new FragmentState
            {
                Shader = new ProgrammableStage
                {
                    Module = module,
                    EntryPoint = "fragmentMain",
                    Stage = ShaderStage.Fragment,
                },
                Targets = new ColorTargetState[] { target },
            };

            RenderPipelineDesc pipelineDesc = new RenderPipelineDesc
            {
                Layout = pipelineLayout,
                Fragment = fragment,
            };

            pipelineDesc.Vertex.Shader = new ProgrammableStage
            {
                Module = module,
                EntryPoint = "vertexMain",
                Stage = ShaderStage.Vertex,
            };

            Assert.True(device.CreateRenderPipeline(pipelineDesc).TryGetValue(
                out RenderPipelineHandle pipeline));

            TextureDesc outDesc = TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 1, 1);
            outDesc.Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc;
            Assert.True(device.CreateTexture(outDesc).TryGetValue(
                out TextureHandle outTexture));

            TextureViewDesc outViewDesc = new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            };

            Assert.True(device.CreateTextureView(outTexture, outViewDesc).TryGetValue(
                out TextureViewHandle outView));

            RenderPassDesc samplePass = new RenderPassDesc();
            samplePass.ColorAttachments.Add(new ColorAttachment { View = outView });

            IRenderPassEncoder pass2 = encoder!.BeginRenderPass(samplePass);
            pass2.SetPipeline(pipeline);
            pass2.SetBindGroup(0, group);
            pass2.Draw(3, 1, 0, 0);
            pass2.End();

            BufferDesc readbackDesc = new BufferDesc
            {
                Size = 256,
                Usage = BufferUsage.CopyDst,
                Memory = MemoryLocation.GpuToCpu,
            };

            Assert.True(device.CreateBuffer(readbackDesc).TryGetValue(
                out BufferHandle readback));

            BufferTextureCopyRegion region = new BufferTextureCopyRegion
            {
                BytesPerRow = 256,
                RowsPerImage = 1,
                TextureExtent = new Extent3D(1, 1, 1),
            };

            encoder.CopyTextureToBuffer(outTexture, readback, region);

            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            ICommandBuffer[] submitted = [encoder.Finish()];
            queue.Submit(submitted, fence, 1);
            Assert.True(fence!.Wait(1, ulong.MaxValue));

            byte* pixel = (byte*)device.Map(readback);
            Assert.True(pixel != null);

            // Direction +X is face 0, whose red is 1/8, which quantises to 32.
            Assert.Equal(32, pixel[0]);
            device.Unmap(readback);

            Assert.False(device.IsLost());

            device.DestroyFence(ref fence);
            device.DestroyBuffer(ref readback);
            device.DestroyTextureView(ref outView);
            device.DestroyTexture(ref outTexture);
            device.DestroyRenderPipeline(ref pipeline);
            device.DestroyPipelineLayout(ref pipelineLayout);
            device.DestroyShaderModule(ref module);
            device.DestroyBindGroup(ref group);
            device.DestroyBindGroupLayout(ref layout);
            device.DestroySampler(ref sampler);
            device.DestroyTextureView(ref cubeView);

            for (int face = 0; face < 6; face++)
            {
                device.DestroyTextureView(ref faceViews[face]);
            }

            device.DestroyTexture(ref cube);
            device.DestroyCommandPool(ref pool);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }
}
