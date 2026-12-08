using System;
using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// Push constants through the UNIFORM BUFFER fallback, verified on a real GPU.
///
/// A browser has no immediates, so push constants there are emulated as a uniform buffer bound
/// at the pipeline's group, binding zero. That path has no runtime to exercise it yet, so it is
/// FORCED on the wgpu-native device here and the readback proves a value set through
/// SetPushConstants actually reaches the shader.
public sealed unsafe class PushConstantTests
{
    /// Reads the emulated block at group 1 and copies it into a storage buffer at the UAV
    /// shifted binding. Binding the wrong buffer or the wrong group shows up in the readback
    /// and nowhere earlier.
    private static ReadOnlySpan<byte> ComputeWgsl => """
        struct PushBlock { data : vec4<u32> };
        @group(1) @binding(0) var<uniform> pc : PushBlock;
        @group(0) @binding(200) var<storage, read_write> outBuf : array<u32>;
        @compute @workgroup_size(1) fn computeMain() {
            outBuf[0] = pc.data.x; outBuf[1] = pc.data.y;
            outBuf[2] = pc.data.z; outBuf[3] = pc.data.w;
        }
        """u8;

    /// No bind groups at all, so the push block lives at GROUP 0 rather than the default 1.
    private static ReadOnlySpan<byte> RenderWgsl => """
        struct PushBlock { color : vec4f };
        @group(0) @binding(0) var<uniform> pc : PushBlock;
        @vertex fn vertexMain(@builtin(vertex_index) index : u32)
            -> @builtin(position) vec4f {
          let uv = vec2f(f32((index << 1u) & 2u), f32(index & 2u));
          return vec4f(uv * 4.0 - 1.0, 0.0, 1.0);
        }
        @fragment fn fragmentMain() -> @location(0) vec4f { return pc.color; }
        """u8;

    [Fact]
    public void AComputePushReachesTheShaderThroughTheEmulation()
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
            // Forced even though this device HAS immediates, which is the whole point: the
            // browser path gets exercised against a real GPU.
            ((WebGpuDevice)device).SetForceUniformPushConstants(true);

            ShaderModuleDesc moduleDesc = new ShaderModuleDesc
            {
                Code = ComputeWgsl.ToArray(),
            };

            Assert.True(device.CreateShaderModule(moduleDesc).TryGetValue(
                out ShaderModuleHandle module));

            BindGroupLayoutDesc bglDesc = new BindGroupLayoutDesc
            {
                Entries = new BindGroupLayoutEntry[]
                {
                    BindGroupLayoutEntry.StorageBuffer(0, ShaderStage.Compute, false),
                },
            };

            Assert.True(device.CreateBindGroupLayout(bglDesc).TryGetValue(
                out BindGroupLayoutHandle bgl));

            BufferDesc storageDesc = new BufferDesc
            {
                Size = 16,
                Usage = BufferUsage.Storage | BufferUsage.CopySrc,
                Memory = MemoryLocation.GpuOnly,
            };

            Assert.True(device.CreateBuffer(storageDesc).TryGetValue(
                out BufferHandle storage));

            BindGroupDesc groupDesc = new BindGroupDesc
            {
                Layout = bgl,
                Entries = new BindGroupEntry[]
                {
                    BindGroupEntry.BufferEntry(storage, 0, 16),
                },
            };

            Assert.True(device.CreateBindGroup(groupDesc).TryGetValue(
                out BindGroupHandle bindGroup));

            // The range targets group 1, so the layout has to SYNTHESISE the emulated
            // uniform bind group layout there rather than declaring immediates.
            PushConstantRange pushRange = new PushConstantRange
            {
                Stages = ShaderStage.Compute,
                Offset = 0,
                Size = 16,
                BindGroupIndex = 1,
            };

            PipelineLayoutDesc plDesc = new PipelineLayoutDesc
            {
                BindGroupLayouts = new BindGroupLayoutHandle[] { bgl },
                PushConstantRanges = new PushConstantRange[] { pushRange },
            };

            Assert.True(device.CreatePipelineLayout(plDesc).TryGetValue(
                out PipelineLayoutHandle pipelineLayout));

            ComputePipelineDesc cpDesc = new ComputePipelineDesc
            {
                Layout = pipelineLayout,
                Compute = new ProgrammableStage
                {
                    Module = module,
                    EntryPoint = "computeMain",
                    Stage = ShaderStage.Compute,
                },
            };

            Assert.True(device.CreateComputePipeline(cpDesc).TryGetValue(
                out ComputePipelineHandle pipeline));

            BufferDesc readbackDesc = new BufferDesc
            {
                Size = 16,
                Usage = BufferUsage.CopyDst,
                Memory = MemoryLocation.GpuToCpu,
            };

            Assert.True(device.CreateBuffer(readbackDesc).TryGetValue(
                out BufferHandle readback));

            Assert.True(device.CreateCommandPool(QueueType.Compute).TryGetValue(
                out ICommandPool? pool));
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

            uint[] pushValues = [0xA1A1A1A1, 0xB2B2B2B2, 0xC3C3C3C3, 0xD4D4D4D4];

            IComputePassEncoder computePass = encoder!.BeginComputePass();
            Assert.NotNull(computePass);
            computePass.SetPipeline(pipeline);
            computePass.SetBindGroup(0, bindGroup);

            fixed (uint* first = pushValues)
            {
                computePass.SetPushConstants(ShaderStage.Compute, 0, 16, first);
            }

            computePass.Dispatch(1, 1, 1);
            computePass.End();
            encoder.CopyBufferToBuffer(storage, 0, readback, 0, 16);

            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            ICommandBuffer[] submitted = [encoder.Finish()];
            device.GetQueue(QueueType.Compute, 0).Submit(submitted, fence, 1);
            Assert.True(fence!.Wait(1, ulong.MaxValue));

            uint* result = (uint*)device.Map(readback);
            Assert.True(result != null);
            Assert.Equal(pushValues[0], result[0]);
            Assert.Equal(pushValues[1], result[1]);
            Assert.Equal(pushValues[2], result[2]);
            Assert.Equal(pushValues[3], result[3]);
            device.Unmap(readback);

            device.DestroyFence(ref fence);
            device.DestroyBuffer(ref readback);
            device.DestroyCommandPool(ref pool);
            device.DestroyComputePipeline(ref pipeline);
            device.DestroyPipelineLayout(ref pipelineLayout);
            device.DestroyBuffer(ref storage);
            device.DestroyBindGroup(ref bindGroup);
            device.DestroyBindGroupLayout(ref bgl);
            device.DestroyShaderModule(ref module);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// The debug geometry shape: a pipeline with NO bind groups and its push block at group 0,
    /// so the emulation has to synthesise the uniform there.
    ///
    /// Two draws with different push values into two pixels also prove the FRESH BUFFER PER
    /// DRAW design: the second SetPushConstants must not reach back and clobber what the first
    /// draw has not issued yet.
    [Fact]
    public void TwoDrawsKeepTheirOwnPushValues()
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
            ((WebGpuDevice)device).SetForceUniformPushConstants(true);

            ShaderModuleDesc moduleDesc = new ShaderModuleDesc
            {
                Code = RenderWgsl.ToArray(),
            };

            Assert.True(device.CreateShaderModule(moduleDesc).TryGetValue(
                out ShaderModuleHandle module));

            PushConstantRange pushRange = new PushConstantRange
            {
                Stages = ShaderStage.Fragment,
                Offset = 0,
                Size = 16,

                // No bind groups, so the block lives at group 0.
                BindGroupIndex = 0,
            };

            PipelineLayoutDesc plDesc = new PipelineLayoutDesc
            {
                PushConstantRanges = new PushConstantRange[] { pushRange },
            };

            Assert.True(device.CreatePipelineLayout(plDesc).TryGetValue(
                out PipelineLayoutHandle pipelineLayout));

            FragmentState frag = new FragmentState
            {
                Shader = new ProgrammableStage
                {
                    Module = module,
                    EntryPoint = "fragmentMain",
                    Stage = ShaderStage.Fragment,
                },
                Targets = new ColorTargetState[]
                {
                    new ColorTargetState { Format = TextureFormat.RGBA8Unorm },
                },
            };

            RenderPipelineDesc rpDesc = new RenderPipelineDesc
            {
                Layout = pipelineLayout,
                Fragment = frag,
            };

            rpDesc.Vertex.Shader = new ProgrammableStage
            {
                Module = module,
                EntryPoint = "vertexMain",
                Stage = ShaderStage.Vertex,
            };

            rpDesc.Primitive.Topology = PrimitiveTopology.TriangleList;

            Assert.True(device.CreateRenderPipeline(rpDesc).TryGetValue(
                out RenderPipelineHandle pipeline));

            TextureDesc texDesc = new TextureDesc
            {
                Format = TextureFormat.RGBA8Unorm,
                Width = 2,
                Height = 1,
                Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            };

            Assert.True(device.CreateTexture(texDesc).TryGetValue(out TextureHandle tex));

            TextureViewDesc viewDesc = new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            };

            Assert.True(device.CreateTextureView(tex, viewDesc).TryGetValue(
                out TextureViewHandle view));

            BufferDesc readbackDesc = new BufferDesc
            {
                // One row, aligned.
                Size = 256,
                Usage = BufferUsage.CopyDst,
                Memory = MemoryLocation.GpuToCpu,
            };

            Assert.True(device.CreateBuffer(readbackDesc).TryGetValue(
                out BufferHandle readback));

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

            RenderPassDesc pass = new RenderPassDesc();
            pass.ColorAttachments.Add(new ColorAttachment
            {
                View = view,
                ClearValue = new ClearColor { R = 0, G = 0, B = 0, A = 0 },
            });

            IRenderPassEncoder rp = encoder!.BeginRenderPass(pass);
            Assert.NotNull(rp);
            rp.SetPipeline(pipeline);

            float[] red = [1.0f, 0.0f, 0.0f, 1.0f];
            float[] green = [0.0f, 1.0f, 0.0f, 1.0f];

            fixed (float* first = red)
            {
                rp.SetPushConstants(ShaderStage.Fragment, 0, 16, first);
            }

            // The left pixel.
            rp.SetScissor(0, 0, 1, 1);
            rp.Draw(3, 1, 0, 0);

            fixed (float* first = green)
            {
                rp.SetPushConstants(ShaderStage.Fragment, 0, 16, first);
            }

            // The right one.
            rp.SetScissor(1, 0, 1, 1);
            rp.Draw(3, 1, 0, 0);
            rp.End();

            BufferTextureCopyRegion region = new BufferTextureCopyRegion
            {
                BytesPerRow = 256,
                RowsPerImage = 1,
                TextureExtent = new Extent3D(2, 1, 1),
            };

            encoder.CopyTextureToBuffer(tex, readback, region);

            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            ICommandBuffer[] submitted = [encoder.Finish()];
            device.GetQueue(QueueType.Graphics, 0).Submit(submitted, fence, 1);
            Assert.True(fence!.Wait(1, ulong.MaxValue));

            byte* pixels = (byte*)device.Map(readback);
            Assert.True(pixels != null);
            Assert.Equal(255, pixels[0]);
            Assert.Equal(0, pixels[1]);
            Assert.Equal(0, pixels[4]);
            Assert.Equal(255, pixels[5]);
            device.Unmap(readback);

            device.DestroyFence(ref fence);
            device.DestroyBuffer(ref readback);
            device.DestroyCommandPool(ref pool);
            device.DestroyRenderPipeline(ref pipeline);
            device.DestroyPipelineLayout(ref pipelineLayout);
            device.DestroyShaderModule(ref module);
            device.DestroyTextureView(ref view);
            device.DestroyTexture(ref tex);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }
}
