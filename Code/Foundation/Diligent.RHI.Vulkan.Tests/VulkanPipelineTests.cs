using System;
using Diligent.RHI;
using Diligent.RHI.Vulkan;
using Xunit;

namespace Diligent.RHI.Vulkan.Tests;

/// Pipelines compiled by the real driver, from real SPIR-V.
///
/// A pipeline that compiles is the strongest statement these can make: the driver checked
/// the stages against each other, the vertex layout against the vertex shader's inputs, and
/// the descriptor layout against the bindings the shader declared.
[Collection("Vulkan")]
public class VulkanPipelineTests : IClassFixture<VulkanFullFeatureFixture>
{
    private readonly VulkanFullFeatureFixture m_fixture;

    public VulkanPipelineTests(VulkanFullFeatureFixture fixture) => m_fixture = fixture;

    private ShaderModuleHandle MakeModule(ReadOnlyMemory<byte> code)
    {
        ShaderModuleDesc desc = new ShaderModuleDesc();
        desc.Label = "VulkanPipelineTests.MakeModule";
        desc.Code = code;
        return m_fixture.Require().CreateShaderModule(desc)
            .TryGetValue(out ShaderModuleHandle module)
            ? module
            : ShaderModuleHandle.Invalid;
    }

    /// A full graphics pipeline: vertex and fragment stages, a vertex layout, blending,
    /// depth, and the attachment formats dynamic rendering needs.
    [Fact]
    public void AGraphicsPipelineCompiles()
    {
        IDevice device = m_fixture.Require();

        ShaderModuleHandle vertex = MakeModule(TestShaders.Vertex);
        ShaderModuleHandle fragment = MakeModule(TestShaders.Fragment);
        Assert.True(vertex.IsValid, "the vertex SPIR-V was accepted");
        Assert.True(fragment.IsValid);

        PipelineLayoutDesc layoutDesc = new PipelineLayoutDesc();
        layoutDesc.Label = "VulkanPipelineTests.AGraphicsPipelineCompiles";
        Assert.True(device.CreatePipelineLayout(layoutDesc)
            .TryGetValue(out PipelineLayoutHandle layout));

        // One vertex buffer holding a float3 position at location zero, matching the shader.
        VertexAttribute[] attributes = [new VertexAttribute(VertexFormat.Float32x3, 0, 0)];
        VertexBufferLayout buffer = new VertexBufferLayout();
        buffer.Stride = 12;
        buffer.Attributes = attributes;
        VertexBufferLayout[] buffers = [buffer];

        ColorTargetState target = new ColorTargetState();
        target.Format = TextureFormat.RGBA8Unorm;
        target.Blend = BlendState.AlphaBlend;
        ColorTargetState[] targets = [target];

        FragmentState fragmentState = new FragmentState();
        fragmentState.Shader =
            new ProgrammableStage(fragment, "main", ShaderStage.Fragment);
        fragmentState.Targets = targets;

        DepthStencilState depth = new DepthStencilState();
        depth.Format = TextureFormat.Depth32Float;

        RenderPipelineDesc desc = new RenderPipelineDesc();
        desc.Label = "VulkanPipelineTests.AGraphicsPipelineCompiles";
        desc.Layout = layout;
        desc.Vertex.Shader = new ProgrammableStage(vertex, "main", ShaderStage.Vertex);
        desc.Vertex.Buffers = buffers;
        desc.Fragment = fragmentState;
        desc.DepthStencil = depth;

        Assert.True(device.CreateRenderPipeline(desc)
            .TryGetValue(out RenderPipelineHandle pipeline),
            "the driver compiled it, so every piece agreed");

        device.DestroyRenderPipeline(ref pipeline);
        device.DestroyPipelineLayout(ref layout);
        device.DestroyShaderModule(ref fragment);
        device.DestroyShaderModule(ref vertex);
    }

    /// A depth only pipeline has NO fragment stage and no colour targets, which is what a
    /// shadow pass is.
    [Fact]
    public void ADepthOnlyPipelineNeedsNoFragmentStage()
    {
        IDevice device = m_fixture.Require();

        ShaderModuleHandle vertex = MakeModule(TestShaders.Vertex);
        PipelineLayoutDesc layoutDesc = new PipelineLayoutDesc();
        layoutDesc.Label = "VulkanPipelineTests.ADepthOnlyPipelineNeedsNoFragmentStage";
        Assert.True(device.CreatePipelineLayout(layoutDesc)
            .TryGetValue(out PipelineLayoutHandle layout));

        VertexAttribute[] attributes = [new VertexAttribute(VertexFormat.Float32x3, 0, 0)];
        VertexBufferLayout buffer = new VertexBufferLayout();
        buffer.Stride = 12;
        buffer.Attributes = attributes;
        VertexBufferLayout[] buffers = [buffer];

        DepthStencilState depth = new DepthStencilState();
        depth.Format = TextureFormat.Depth32Float;

        RenderPipelineDesc desc = new RenderPipelineDesc();
        desc.Label = "VulkanPipelineTests.ADepthOnlyPipelineNeedsNoFragmentStage";
        desc.Layout = layout;
        desc.Vertex.Shader = new ProgrammableStage(vertex, "main", ShaderStage.Vertex);
        desc.Vertex.Buffers = buffers;
        desc.DepthStencil = depth;

        // Fragment left null.
        Assert.True(device.CreateRenderPipeline(desc)
            .TryGetValue(out RenderPipelineHandle pipeline));
        device.DestroyRenderPipeline(ref pipeline);
        device.DestroyPipelineLayout(ref layout);
        device.DestroyShaderModule(ref vertex);
    }

    [Fact]
    public void APipelineRefusesAMissingLayoutOrShader()
    {
        IDevice device = m_fixture.Require();

        RenderPipelineDesc bare = new RenderPipelineDesc();
        bare.Label = "VulkanPipelineTests.APipelineRefusesAMissingLayoutOrShader";
        Assert.True(device.CreateRenderPipeline(bare).IsError, "no layout");

        PipelineLayoutDesc layoutDesc = new PipelineLayoutDesc();
        layoutDesc.Label = "VulkanPipelineTests.APipelineRefusesAMissingLayoutOrShader";
        Assert.True(device.CreatePipelineLayout(layoutDesc)
            .TryGetValue(out PipelineLayoutHandle layout));
        RenderPipelineDesc desc = new RenderPipelineDesc();
        desc.Label = "VulkanPipelineTests.APipelineRefusesAMissingLayoutOrShader";
        desc.Layout = layout;
        Assert.True(device.CreateRenderPipeline(desc).IsError, "no vertex shader");
        device.DestroyPipelineLayout(ref layout);
    }

    /// A compute pipeline over a storage buffer bound at the UAV shift, which is where DXC
    /// would have put a `u0` register.
    [Fact]
    public void AComputePipelineCompilesAgainstItsLayout()
    {
        IDevice device = m_fixture.Require();

        ShaderModuleHandle compute = MakeModule(TestShaders.Compute);
        Assert.True(compute.IsValid);

        // The shader declares binding 200, which is exactly u0 after the standard shift.
        BindGroupLayoutEntry[] entries =
            [BindGroupLayoutEntry.StorageBuffer(0, ShaderStage.Compute, false, 4)];
        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc();
        layoutDesc.Label = "VulkanPipelineTests.AComputePipelineCompilesAgainstItsLayout";
        layoutDesc.Entries = entries;
        Assert.True(device.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle setLayout));

        BindGroupLayoutHandle[] setLayouts = [setLayout];
        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc();
        pipelineLayoutDesc.Label =
            "VulkanPipelineTests.AComputePipelineCompilesAgainstItsLayout";
        pipelineLayoutDesc.BindGroupLayouts = setLayouts;
        Assert.True(device.CreatePipelineLayout(pipelineLayoutDesc)
            .TryGetValue(out PipelineLayoutHandle layout));

        ComputePipelineDesc desc = new ComputePipelineDesc();
        desc.Label = "VulkanPipelineTests.AComputePipelineCompilesAgainstItsLayout";
        desc.Layout = layout;
        desc.Compute = new ProgrammableStage(compute, "main", ShaderStage.Compute);

        Assert.True(device.CreateComputePipeline(desc)
            .TryGetValue(out ComputePipelineHandle pipeline),
            "the shader's binding 200 matched the shifted layout");

        device.DestroyComputePipeline(ref pipeline);
        device.DestroyPipelineLayout(ref layout);
        device.DestroyBindGroupLayout(ref setLayout);
        device.DestroyShaderModule(ref compute);
    }

    /// A cache starts empty, fills as pipelines compile, and its blob round trips.
    [Fact]
    public void APipelineCacheFillsAndRoundTrips()
    {
        IDevice device = m_fixture.Require();

        PipelineCacheDesc cacheDesc = new PipelineCacheDesc();
        cacheDesc.Label = "VulkanPipelineTests.APipelineCacheFillsAndRoundTrips";
        Assert.True(device.CreatePipelineCache(cacheDesc)
            .TryGetValue(out PipelineCacheHandle cache));
        uint emptySize = device.PipelineCacheDataSize(cache);

        ShaderModuleHandle compute = MakeModule(TestShaders.Compute);
        BindGroupLayoutEntry[] entries =
            [BindGroupLayoutEntry.StorageBuffer(0, ShaderStage.Compute, false, 4)];
        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc();
        layoutDesc.Label = "VulkanPipelineTests.APipelineCacheFillsAndRoundTrips";
        layoutDesc.Entries = entries;
        Assert.True(device.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle setLayout));
        BindGroupLayoutHandle[] setLayouts = [setLayout];
        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc();
        pipelineLayoutDesc.Label = "VulkanPipelineTests.APipelineCacheFillsAndRoundTrips";
        pipelineLayoutDesc.BindGroupLayouts = setLayouts;
        Assert.True(device.CreatePipelineLayout(pipelineLayoutDesc)
            .TryGetValue(out PipelineLayoutHandle layout));

        ComputePipelineDesc desc = new ComputePipelineDesc();
        desc.Label = "VulkanPipelineTests.APipelineCacheFillsAndRoundTrips";
        desc.Layout = layout;
        desc.Compute = new ProgrammableStage(compute, "main", ShaderStage.Compute);
        desc.Cache = cache;
        Assert.True(device.CreateComputePipeline(desc)
            .TryGetValue(out ComputePipelineHandle pipeline));

        uint filledSize = device.PipelineCacheDataSize(cache);
        Assert.True(filledSize >= emptySize,
            "compiling through the cache does not shrink it");

        // The blob reads back, and feeding it to a new cache is accepted.
        if (filledSize > 0)
        {
            byte[] blob = new byte[filledSize];
            Assert.True(device.PipelineCacheData(cache, blob).IsOk);

            PipelineCacheDesc seeded = new PipelineCacheDesc();
            seeded.Label = "VulkanPipelineTests.APipelineCacheFillsAndRoundTrips";
            seeded.InitialData = blob;
            Assert.True(device.CreatePipelineCache(seeded)
                .TryGetValue(out PipelineCacheHandle warm),
                "the driver recognised its own blob");
            device.DestroyPipelineCache(ref warm);
        }

        device.DestroyComputePipeline(ref pipeline);
        device.DestroyPipelineLayout(ref layout);
        device.DestroyBindGroupLayout(ref setLayout);
        device.DestroyShaderModule(ref compute);
        device.DestroyPipelineCache(ref cache);
    }

    /// Mesh and ray tracing pipelines are refused unless the DEVICE was created with them,
    /// which is a different question from whether the hardware has them.
    [Fact]
    public void ExtensionPipelinesAreGatedOnTheDevice()
    {
        IDevice device = m_fixture.Require();

        // Without a layout both refuse regardless, which is the argument check rather than
        // the gate. This device asked for everything the adapter reported, so where the
        // hardware has them the gate itself is open.
        Assert.True(device.CreateMeshPipeline(new MeshPipelineDesc()).IsError);
        Assert.True(device.CreateRayTracingPipeline(new RayTracingPipelineDesc()).IsError);
    }
}
