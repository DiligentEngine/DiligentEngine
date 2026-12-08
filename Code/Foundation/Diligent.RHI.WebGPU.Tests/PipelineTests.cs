using System;
using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// The DXC register shift scheme end to end, against a real WGSL pipeline.
///
/// BindingShiftTests pins the ARITHMETIC. This pins that the shifted layout and a shader
/// written against the shifted numbers actually agree: if they did not, pipeline creation is
/// where it would show, and nowhere earlier.
public sealed unsafe class PipelineTests
{
    /// The compact WebGPU profile: a CBV stays at its register, an SRV shifts by 100 and a
    /// sampler by 300, which is what the WGSL below is written against.
    private static ReadOnlySpan<byte> ShiftedWgsl => """
        @group(0) @binding(0) var<uniform> tintUniform : vec4f;
        @group(0) @binding(100) var sceneTexture : texture_2d<f32>;
        @group(0) @binding(300) var sceneSampler : sampler;
        @vertex fn vertexMain(@builtin(vertex_index) i : u32) -> @builtin(position) vec4f
        { return vec4f(f32(i), 0.0, 0.0, 1.0); }
        @fragment fn fragmentMain() -> @location(0) vec4f
        { return textureSampleLevel(sceneTexture, sceneSampler, vec2f(0.5), 0.0)
            * tintUniform; }
        """u8;

    private static ReadOnlySpan<byte> ComputeWgsl =>
        "@compute @workgroup_size(1) fn computeMain() { }"u8;

    [Fact]
    public void AShiftedLayoutAndItsShaderAgree()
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
            // One layout carrying all three shift classes.
            BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc
            {
                Entries = new BindGroupLayoutEntry[]
                {
                    BindGroupLayoutEntry.UniformBuffer(0,
                        ShaderStage.Vertex | ShaderStage.Fragment),
                    BindGroupLayoutEntry.SampledTexture(0, ShaderStage.Fragment),
                    BindGroupLayoutEntry.Sampler(0, ShaderStage.Fragment),
                },
            };

            Assert.True(device.CreateBindGroupLayout(layoutDesc).TryGetValue(
                out BindGroupLayoutHandle layout));

            // The resources the group binds.
            BufferDesc uboDesc = new BufferDesc
            {
                Size = 16,
                Usage = BufferUsage.Uniform,
                Memory = MemoryLocation.CpuToGpu,
            };

            Assert.True(device.CreateBuffer(uboDesc).TryGetValue(out BufferHandle ubo));

            TextureDesc texDesc = TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 4, 4);
            texDesc.Usage = TextureUsage.Sampled | TextureUsage.CopyDst;
            Assert.True(device.CreateTexture(texDesc).TryGetValue(out TextureHandle texture));

            TextureViewDesc viewDesc = new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            };

            Assert.True(device.CreateTextureView(texture, viewDesc).TryGetValue(
                out TextureViewHandle view));

            Assert.True(device.CreateSampler(new SamplerDesc()).TryGetValue(
                out SamplerHandle sampler));

            BindGroupDesc groupDesc = new BindGroupDesc
            {
                Layout = layout,
                Entries = new BindGroupEntry[]
                {
                    BindGroupEntry.BufferEntry(ubo, 0, 16),
                    BindGroupEntry.TextureEntry(view),
                    BindGroupEntry.SamplerEntry(sampler),
                },
            };

            Assert.True(device.CreateBindGroup(groupDesc).TryGetValue(
                out BindGroupHandle group));

            PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
            {
                BindGroupLayouts = new BindGroupLayoutHandle[] { layout },
            };

            Assert.True(device.CreatePipelineLayout(pipelineLayoutDesc).TryGetValue(
                out PipelineLayoutHandle pipelineLayout));

            ShaderModuleDesc moduleDesc = new ShaderModuleDesc
            {
                Code = ShiftedWgsl.ToArray(),
            };

            Assert.True(device.CreateShaderModule(moduleDesc).TryGetValue(
                out ShaderModuleHandle module));

            ColorTargetState target = new ColorTargetState
            {
                Format = TextureFormat.RGBA8Unorm,
                Blend = BlendState.AlphaBlend,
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

            RenderPipelineDesc rpDesc = new RenderPipelineDesc
            {
                Layout = pipelineLayout,
                Fragment = fragment,
            };

            rpDesc.Vertex.Shader = new ProgrammableStage
            {
                Module = module,
                EntryPoint = "vertexMain",
                Stage = ShaderStage.Vertex,
            };

            Assert.True(device.CreateRenderPipeline(rpDesc).TryGetValue(
                out RenderPipelineHandle renderPipeline),
                "the shifted shader and the shifted layout agree");

            // Wireframe has no WebGPU shape at all, polygon mode not being in the API.
            RenderPipelineDesc wireframeDesc = rpDesc;
            wireframeDesc.Primitive.FillMode = FillMode.Wireframe;
            Assert.True(device.CreateRenderPipeline(wireframeDesc).IsError,
                "a wireframe fill is refused rather than silently filled");

            device.DestroyRenderPipeline(ref renderPipeline);
            device.DestroyShaderModule(ref module);
            device.DestroyPipelineLayout(ref pipelineLayout);
            device.DestroyBindGroup(ref group);
            device.DestroyBindGroupLayout(ref layout);
            device.DestroySampler(ref sampler);
            device.DestroyTextureView(ref view);
            device.DestroyTexture(ref texture);
            device.DestroyBuffer(ref ubo);

            device.WaitIdle();
            Assert.False(device.IsLost());
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    [Fact]
    public void AComputePipelineBuildsOnAnEmptyLayout()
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
            ShaderModuleDesc moduleDesc = new ShaderModuleDesc
            {
                Code = ComputeWgsl.ToArray(),
            };

            Assert.True(device.CreateShaderModule(moduleDesc).TryGetValue(
                out ShaderModuleHandle module));

            Assert.True(device.CreatePipelineLayout(new PipelineLayoutDesc()).TryGetValue(
                out PipelineLayoutHandle emptyLayout),
                "a layout binding nothing is still a layout");

            ComputePipelineDesc cpDesc = new ComputePipelineDesc
            {
                Layout = emptyLayout,
                Compute = new ProgrammableStage
                {
                    Module = module,
                    EntryPoint = "computeMain",
                    Stage = ShaderStage.Compute,
                },
            };

            Assert.True(device.CreateComputePipeline(cpDesc).TryGetValue(
                out ComputePipelineHandle pipeline));

            device.DestroyComputePipeline(ref pipeline);
            device.DestroyPipelineLayout(ref emptyLayout);
            device.DestroyShaderModule(ref module);

            device.WaitIdle();
            Assert.False(device.IsLost());
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }
}
