using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample004_Compute;

/// A grid of points animated by a compute shader and drawn as a point list.
///
/// The buffer is written by compute and then read as vertex data in the same command buffer, so
/// the barriers between the two passes are the point of the sample.
internal sealed unsafe class ComputeSample : SampleApp
{
    private const uint Grid = 64;
    private const uint PointCount = Grid * Grid;

    /// Three floats of position and three of colour.
    private const uint VertexSize = 24;
    private const ulong VertexBufferSize = PointCount * VertexSize;

    /// The compute shader's local size, which the dispatch count is rounded up to.
    private const uint ThreadsPerGroup = 64;

    private readonly DepthBuffer m_depthBuffer = new DepthBuffer();

    private ShaderModuleHandle m_computeShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private BufferHandle m_paramsBuffer = BufferHandle.Invalid;
    private BufferHandle m_viewProjectionBuffer = BufferHandle.Invalid;
    private void* m_paramsMapped;
    private void* m_viewProjectionMapped;
    private BindGroupLayoutHandle m_computeLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupLayoutHandle m_renderLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupHandle m_computeBindGroup = BindGroupHandle.Invalid;
    private BindGroupHandle m_renderBindGroup = BindGroupHandle.Invalid;
    private PipelineLayoutHandle m_computePipelineLayout = PipelineLayoutHandle.Invalid;
    private PipelineLayoutHandle m_renderPipelineLayout = PipelineLayoutHandle.Invalid;
    private ComputePipelineHandle m_computePipeline = ComputePipelineHandle.Invalid;
    private RenderPipelineHandle m_renderPipeline = RenderPipelineHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample004 - Compute (Animated Point Grid)";

    protected override void OnResize(uint width, uint height) =>
        _ = m_depthBuffer.Recreate(Device!, width, height);

    protected override Result OnInit()
    {
        if (!LoadShader("Sample004_Compute/Compute.hlsl", Shaders.ShaderStage.Compute, "CSMain",
            "CS").TryGetValue(out ShaderModuleHandle computeShader))
        {
            return ErrorCode.Unknown;
        }

        m_computeShader = computeShader;

        if (!LoadShader("Sample004_Compute/Render.hlsl", Shaders.ShaderStage.Vertex, "VSMain",
            "VS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample004_Compute/Render.hlsl", Shaders.ShaderStage.Fragment, "PSMain",
            "PS").TryGetValue(out ShaderModuleHandle pixelShader))
        {
            return ErrorCode.Unknown;
        }

        m_pixelShader = pixelShader;

        if (!CreateBuffers().IsOk || !CreateComputePipeline().IsOk)
        {
            return ErrorCode.Unknown;
        }

        _ = m_depthBuffer.Recreate(Device!, Width, Height);

        if (!CreateRenderPipeline().IsOk)
        {
            return ErrorCode.Unknown;
        }

        if (!Device!.CreateCommandPool(QueueType.Graphics).TryGetValue(out ICommandPool? pool))
        {
            return ErrorCode.Unknown;
        }

        m_pool = pool;

        if (!Device.CreateFence(0).TryGetValue(out IFence? fence))
        {
            return ErrorCode.Unknown;
        }

        m_fence = fence;
        return Result.Ok;
    }

    protected override void OnRender()
    {
        if (m_fenceValue > 0)
        {
            _ = m_fence!.Wait(m_fenceValue);
        }

        if (!SwapChain!.AcquireNextImage().IsOk)
        {
            return;
        }

        UpdateUniforms();

        m_pool!.Reset();
        if (!m_pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
        {
            return;
        }

        RecordComputePass(encoder!);
        RecordRenderPass(encoder);

        encoder.TransitionTexture(SwapChain.CurrentTexture, ResourceState.RenderTarget,
            ResourceState.Present);

        ICommandBuffer commandBuffer = encoder.Finish()!;
        m_fenceValue++;
        ICommandBuffer[] buffers = [commandBuffer];
        GraphicsQueue!.SubmitFrame(buffers, SwapChain, m_fence!, m_fenceValue);
        _ = SwapChain.Present(GraphicsQueue);
        m_pool.DestroyEncoder(ref encoder);
    }

    protected override void OnShutdown()
    {
        m_depthBuffer.Destroy(Device!);
        if (m_fence != null)
        {
            Device!.DestroyFence(ref m_fence);
        }

        if (m_pool != null)
        {
            Device!.DestroyCommandPool(ref m_pool);
        }

        if (m_renderPipeline.IsValid)
        {
            Device!.DestroyRenderPipeline(ref m_renderPipeline);
        }

        if (m_computePipeline.IsValid)
        {
            Device!.DestroyComputePipeline(ref m_computePipeline);
        }

        if (m_renderPipelineLayout.IsValid)
        {
            Device!.DestroyPipelineLayout(ref m_renderPipelineLayout);
        }

        if (m_computePipelineLayout.IsValid)
        {
            Device!.DestroyPipelineLayout(ref m_computePipelineLayout);
        }

        if (m_renderBindGroup.IsValid)
        {
            Device!.DestroyBindGroup(ref m_renderBindGroup);
        }

        if (m_computeBindGroup.IsValid)
        {
            Device!.DestroyBindGroup(ref m_computeBindGroup);
        }

        if (m_renderLayout.IsValid)
        {
            Device!.DestroyBindGroupLayout(ref m_renderLayout);
        }

        if (m_computeLayout.IsValid)
        {
            Device!.DestroyBindGroupLayout(ref m_computeLayout);
        }

        if (m_viewProjectionBuffer.IsValid)
        {
            Device!.DestroyBuffer(ref m_viewProjectionBuffer);
        }

        if (m_paramsBuffer.IsValid)
        {
            Device!.DestroyBuffer(ref m_paramsBuffer);
        }

        if (m_vertexBuffer.IsValid)
        {
            Device!.DestroyBuffer(ref m_vertexBuffer);
        }

        if (m_pixelShader.IsValid)
        {
            Device!.DestroyShaderModule(ref m_pixelShader);
        }

        if (m_vertexShader.IsValid)
        {
            Device!.DestroyShaderModule(ref m_vertexShader);
        }

        if (m_computeShader.IsValid)
        {
            Device!.DestroyShaderModule(ref m_computeShader);
        }
    }

    private Result CreateBuffers()
    {
        // BOTH storage and vertex: compute writes it, then the draw reads it as geometry without a
        // copy in between.
        BufferDesc vertexDesc = new BufferDesc
        {
            Size = VertexBufferSize,
            Usage = BufferUsage.Storage | BufferUsage.Vertex,
            Memory = MemoryLocation.GpuOnly,
        };

        if (!Device!.CreateBuffer(vertexDesc).TryGetValue(out BufferHandle vertexBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_vertexBuffer = vertexBuffer;

        BufferDesc paramsDesc = new BufferDesc
        {
            Size = 16,
            Usage = BufferUsage.Uniform,
            Memory = MemoryLocation.CpuToGpu,
        };

        if (!Device.CreateBuffer(paramsDesc).TryGetValue(out BufferHandle paramsBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_paramsBuffer = paramsBuffer;
        m_paramsMapped = Device.Map(m_paramsBuffer);

        BufferDesc viewProjectionDesc = new BufferDesc
        {
            Size = 64,
            Usage = BufferUsage.Uniform,
            Memory = MemoryLocation.CpuToGpu,
        };

        if (!Device.CreateBuffer(viewProjectionDesc)
            .TryGetValue(out BufferHandle viewProjectionBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_viewProjectionBuffer = viewProjectionBuffer;
        m_viewProjectionMapped = Device.Map(m_viewProjectionBuffer);
        return Result.Ok;
    }

    private Result CreateComputePipeline()
    {
        BindGroupLayoutEntry[] layoutEntries =
        [
            BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Compute),
            BindGroupLayoutEntry.StorageBuffer(0, ShaderStage.Compute, false),
        ];

        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc { Entries = layoutEntries };
        if (!Device!.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle layout))
        {
            return ErrorCode.Unknown;
        }

        m_computeLayout = layout;

        BindGroupEntry[] entries =
        [
            BindGroupEntry.BufferEntry(m_paramsBuffer, 0, 16),
            BindGroupEntry.BufferEntry(m_vertexBuffer, 0, VertexBufferSize),
        ];

        BindGroupDesc groupDesc = new BindGroupDesc
        {
            Layout = m_computeLayout,
            Entries = entries,
        };

        if (!Device.CreateBindGroup(groupDesc).TryGetValue(out BindGroupHandle bindGroup))
        {
            return ErrorCode.Unknown;
        }

        m_computeBindGroup = bindGroup;

        BindGroupLayoutHandle[] layouts = [m_computeLayout];
        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
        };

        if (!Device.CreatePipelineLayout(pipelineLayoutDesc)
            .TryGetValue(out PipelineLayoutHandle pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        m_computePipelineLayout = pipelineLayout;

        ComputePipelineDesc desc = new ComputePipelineDesc
        {
            Layout = m_computePipelineLayout,
            Compute = new ProgrammableStage(m_computeShader, "CSMain", ShaderStage.Compute),
        };

        if (!Device.CreateComputePipeline(desc)
            .TryGetValue(out ComputePipelineHandle pipeline))
        {
            return ErrorCode.Unknown;
        }

        m_computePipeline = pipeline;
        return Result.Ok;
    }

    private Result CreateRenderPipeline()
    {
        BindGroupLayoutEntry[] layoutEntries =
            [BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Vertex)];

        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc { Entries = layoutEntries };
        if (!Device!.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle layout))
        {
            return ErrorCode.Unknown;
        }

        m_renderLayout = layout;

        BindGroupEntry[] entries =
            [BindGroupEntry.BufferEntry(m_viewProjectionBuffer, 0, 64)];
        BindGroupDesc groupDesc = new BindGroupDesc
        {
            Layout = m_renderLayout,
            Entries = entries,
        };

        if (!Device.CreateBindGroup(groupDesc).TryGetValue(out BindGroupHandle bindGroup))
        {
            return ErrorCode.Unknown;
        }

        m_renderBindGroup = bindGroup;

        BindGroupLayoutHandle[] layouts = [m_renderLayout];
        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
        };

        if (!Device.CreatePipelineLayout(pipelineLayoutDesc)
            .TryGetValue(out PipelineLayoutHandle pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        m_renderPipelineLayout = pipelineLayout;

        VertexAttribute[] attributes =
        [
            new VertexAttribute
            {
                Format = VertexFormat.Float32x3, Offset = 0, ShaderLocation = 0,
            },
            new VertexAttribute
            {
                Format = VertexFormat.Float32x3, Offset = 12, ShaderLocation = 1,
            },
        ];

        VertexBufferLayout vertexLayout = new VertexBufferLayout
        {
            Stride = VertexSize,
            Attributes = attributes,
        };

        ColorTargetState colorTarget = new ColorTargetState { Format = SwapChain!.Format };

        VertexBufferLayout[] buffers = [vertexLayout];
        ColorTargetState[] targets = [colorTarget];

        RenderPipelineDesc desc = new RenderPipelineDesc();
        desc.Layout = m_renderPipelineLayout;
        desc.Vertex.Shader = new ProgrammableStage(m_vertexShader, "VSMain", ShaderStage.Vertex);
        desc.Vertex.Buffers = buffers;
        desc.Fragment = new FragmentState
        {
            Shader = new ProgrammableStage(m_pixelShader, "PSMain", ShaderStage.Fragment),
            Targets = targets,
        };
        desc.Primitive.Topology = PrimitiveTopology.PointList;
        desc.DepthStencil = new DepthStencilState
        {
            Format = TextureFormat.Depth24PlusStencil8,
            DepthCompare = Depth.Nearer,
        };

        if (!Device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return ErrorCode.Unknown;
        }

        m_renderPipeline = pipeline;
        return Result.Ok;
    }

    private void UpdateUniforms()
    {
        // Time, then the point count as raw bits in the second slot, since the shader declares it
        // as a uint next to floats.
        float[] parameters = [TotalTime, 0, 1.0f, 0];
        uint pointCount = PointCount;
        parameters[1] = BitConverter.UInt32BitsToSingle(pointCount);
        fixed (float* at = parameters)
        {
            Buffer.MemoryCopy(at, m_paramsMapped, 16, 16);
        }

        float aspect = (float)Width / Height;
        float cameraAngle = TotalTime * 0.3f;
        const float cameraDistance = 2.5f;
        Float4x4 view = Float4x4.LookAtRH(
            new Float3(float.Sin(cameraAngle) * cameraDistance, 1.2f,
                float.Cos(cameraAngle) * cameraDistance),
            new Float3(0, 0, 0), new Float3(0, 1, 0));
        Float4x4 projection = Float4x4.PerspectiveFovRH(Core.Math.DegreesToRadians(45.0f),
            aspect, 0.1f, 100.0f);
        Float4x4 viewProjection = view * projection;
        Buffer.MemoryCopy(&viewProjection, m_viewProjectionMapped, 64, 64);
    }

    /// The compute half, bracketed by the barriers that make the handover legal.
    ///
    /// The buffer alternates between being written by compute and read as geometry, so it is
    /// transitioned both ways every frame: the first barrier is what stops the dispatch racing the
    /// previous frame's draw.
    private void RecordComputePass(ICommandEncoder encoder)
    {
        encoder.TransitionBuffer(m_vertexBuffer, ResourceState.VertexBuffer,
            ResourceState.ShaderWrite);

        IComputePassEncoder pass = encoder.BeginComputePass("GenerateVertices")!;
        pass.SetPipeline(m_computePipeline);
        pass.SetBindGroup(0, m_computeBindGroup);

        // Rounded UP, so a count that is not a multiple of the group size still covers every
        // point; the shader discards the overshoot.
        pass.Dispatch((PointCount + ThreadsPerGroup - 1) / ThreadsPerGroup);
        pass.End();

        encoder.TransitionBuffer(m_vertexBuffer, ResourceState.ShaderWrite,
            ResourceState.VertexBuffer);
    }

    private void RecordRenderPass(ICommandEncoder encoder)
    {
        encoder.TransitionTexture(SwapChain!.CurrentTexture, ResourceState.Undefined,
            ResourceState.RenderTarget);
        encoder.TransitionTexture(m_depthBuffer.Texture, ResourceState.Undefined,
            ResourceState.DepthStencilWrite);

        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = SwapChain.CurrentTextureView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = new ClearColor(0.05f, 0.05f, 0.08f, 1.0f),
        };

        DepthStencilAttachment depthAttachment = new DepthStencilAttachment
        {
            View = m_depthBuffer.View,
            DepthLoadOp = LoadOp.Clear,
            DepthStoreOp = StoreOp.Store,
            DepthClearValue = Depth.ClearValue,
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);
        passDesc.DepthStencilAttachment = depthAttachment;

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;
        pass.SetPipeline(m_renderPipeline);
        pass.SetBindGroup(0, m_renderBindGroup);
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);
        pass.SetVertexBuffer(0, m_vertexBuffer, 0);
        pass.Draw(PointCount);
        pass.End();
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using ComputeSample app = new ComputeSample();
        return app.Run(args);
    }
}
