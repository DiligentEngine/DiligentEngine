using System;
using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// The sky pass shape, which is three awkward things at once: a fullscreen draw AT the far
/// plane against depth already cleared to 1.0, a READ ONLY depth attachment, and two colour
/// targets.
///
/// Each of them fails quietly on its own. A LessEqual compare read as Less drops the sky
/// entirely; a read only plane that still declares load and store ops is rejected; a second
/// target the pipeline does not describe writes nothing.
public sealed unsafe class SkyDrawTests
{
    private static ReadOnlySpan<byte> SkyWgsl => """
        struct FragmentOutput {
          @location(0) color : vec4f,
          @location(1) velocity : vec2f,
        }
        @vertex fn vertexMain(@builtin(vertex_index) index : u32)
            -> @builtin(position) vec4f {
          let uv = vec2f(f32((index << 1u) & 2u), f32(index & 2u));
          return vec4f(uv * 2.0 - 1.0, 0.0, 1.0); // z = 0: the far plane (reverse-Z, Depth)
        }
        @fragment fn fragmentMain() -> FragmentOutput {
          var output : FragmentOutput;
          output.color = vec4f(0.0, 0.0, 1.0, 1.0);
          output.velocity = vec2f(0.0);
          return output;
        }
        """u8;

    [Fact]
    public void AFarPlaneDrawSurvivesAReadOnlyDepthPassIntoTwoTargets()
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

            TextureDesc depthDesc =
                TextureDesc.DepthBuffer(TextureFormat.Depth32Float, 4, 4);

            // Sampled ON TOP of DepthStencil is REQUIRED for the read only pass below rather
            // than decoration: wgpu treats a depthReadOnly attachment as a readable resource
            // and validates the texture for texture binding. Without it the pass is rejected,
            // and the diagnostic arrives much later and misattributed: "Parent device is
            // lost" out of Finish, then a panic in submit. A real prepass depth reader
            // declares Sampled anyway.
            depthDesc.Usage = TextureUsage.DepthStencil | TextureUsage.Sampled;
            Assert.True(device.CreateTexture(depthDesc).TryGetValue(
                out TextureHandle depthTexture));

            TextureViewDesc depthViewDesc = new TextureViewDesc
            {
                Format = TextureFormat.Depth32Float,
            };

            Assert.True(device.CreateTextureView(depthTexture, depthViewDesc).TryGetValue(
                out TextureViewHandle depthView));

            TextureDesc colorDesc = TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 4, 4);
            colorDesc.Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc;
            Assert.True(device.CreateTexture(colorDesc).TryGetValue(
                out TextureHandle colorTexture));

            TextureViewDesc colorViewDesc = new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            };

            Assert.True(device.CreateTextureView(colorTexture, colorViewDesc).TryGetValue(
                out TextureViewHandle colorView));

            TextureDesc velocityDesc = TextureDesc.RenderTarget(TextureFormat.RG16Float, 4, 4);
            Assert.True(device.CreateTexture(velocityDesc).TryGetValue(
                out TextureHandle velocityTexture));

            TextureViewDesc velocityViewDesc = new TextureViewDesc
            {
                Format = TextureFormat.RG16Float,
                Dimension = TextureViewDimension.Texture2D,
            };

            Assert.True(device
                .CreateTextureView(velocityTexture, velocityViewDesc)
                .TryGetValue(out TextureViewHandle velocityView));

            ShaderModuleDesc moduleDesc = new ShaderModuleDesc
            {
                Code = SkyWgsl.ToArray(),
            };

            Assert.True(device.CreateShaderModule(moduleDesc).TryGetValue(
                out ShaderModuleHandle module));

            Assert.True(device.CreatePipelineLayout(new PipelineLayoutDesc()).TryGetValue(
                out PipelineLayoutHandle pipelineLayout));

            ColorTargetState[] targets =
            [
                new ColorTargetState { Format = TextureFormat.RGBA8Unorm },
                new ColorTargetState { Format = TextureFormat.RG16Float },
            ];

            FragmentState fragment = new FragmentState
            {
                Shader = new ProgrammableStage
                {
                    Module = module,
                    EntryPoint = "fragmentMain",
                    Stage = ShaderStage.Fragment,
                },
                Targets = targets,
            };

            DepthStencilState depthState = new DepthStencilState
            {
                Format = TextureFormat.Depth32Float,
                DepthTestEnabled = true,
                DepthWriteEnabled = false,

                // At the far plane: only a cleared pixel.
                DepthCompare = Depth.NearerOrEqual,
            };

            RenderPipelineDesc pipelineDesc = new RenderPipelineDesc
            {
                Layout = pipelineLayout,
                Fragment = fragment,
                DepthStencil = depthState,
            };

            pipelineDesc.Vertex.Shader = new ProgrammableStage
            {
                Module = module,
                EntryPoint = "vertexMain",
                Stage = ShaderStage.Vertex,
            };

            Assert.True(device.CreateRenderPipeline(pipelineDesc).TryGetValue(
                out RenderPipelineHandle pipeline));

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

            // Pass 1 stands in for the prepass: clear depth to 1.0, and colour to black.
            {
                RenderPassDesc pass = new RenderPassDesc();
                pass.ColorAttachments.Add(new ColorAttachment
                {
                    View = colorView,
                    ClearValue = ClearColor.Black,
                });

                pass.DepthStencilAttachment = new DepthStencilAttachment
                {
                    View = depthView,
                    DepthLoadOp = LoadOp.Clear,
                    DepthClearValue = Depth.ClearValue,
                };

                encoder!.BeginRenderPass(pass).End();
            }

            // Pass 2 is the sky itself: load the colour, read only depth, fullscreen at the
            // far plane.
            {
                RenderPassDesc pass = new RenderPassDesc();
                pass.ColorAttachments.Add(new ColorAttachment
                {
                    View = colorView,
                    LoadOp = LoadOp.Load,
                });

                pass.ColorAttachments.Add(new ColorAttachment
                {
                    View = velocityView,
                    LoadOp = LoadOp.Clear,
                });

                pass.DepthStencilAttachment = new DepthStencilAttachment
                {
                    View = depthView,
                    DepthReadOnly = true,
                };

                IRenderPassEncoder sky = encoder!.BeginRenderPass(pass);
                sky.SetPipeline(pipeline);
                sky.Draw(3, 1, 0, 0);
                sky.End();
            }

            BufferDesc readbackDesc = new BufferDesc
            {
                Size = 4 * 256,
                Usage = BufferUsage.CopyDst,
                Memory = MemoryLocation.GpuToCpu,
            };

            Assert.True(device.CreateBuffer(readbackDesc).TryGetValue(
                out BufferHandle readback));

            BufferTextureCopyRegion region = new BufferTextureCopyRegion
            {
                BytesPerRow = 256,
                RowsPerImage = 4,
                TextureExtent = new Extent3D(4, 4, 1),
            };

            encoder!.CopyTextureToBuffer(colorTexture, readback, region);

            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            ICommandBuffer[] submitted = [encoder.Finish()];
            queue.Submit(submitted, fence, 1);
            Assert.True(fence!.Wait(1, ulong.MaxValue));

            byte* pixel = (byte*)device.Map(readback);
            Assert.True(pixel != null);
            Assert.Equal(255, pixel[2]);
            device.Unmap(readback);

            Assert.False(device.IsLost());

            device.DestroyFence(ref fence);
            device.DestroyBuffer(ref readback);
            device.DestroyCommandPool(ref pool);
            device.DestroyRenderPipeline(ref pipeline);
            device.DestroyPipelineLayout(ref pipelineLayout);
            device.DestroyShaderModule(ref module);
            device.DestroyTextureView(ref velocityView);
            device.DestroyTexture(ref velocityTexture);
            device.DestroyTextureView(ref colorView);
            device.DestroyTexture(ref colorTexture);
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
