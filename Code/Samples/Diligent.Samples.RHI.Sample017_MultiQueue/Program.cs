using System;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample017_MultiQueue;

/// Compute on a DEDICATED queue, feeding the graphics queue through a fence.
///
/// The same point grid as the compute sample, but the two halves run on different queues. The
/// graphics submission waits on the compute fence rather than on the CPU, so the two queues
/// overlap: the CPU never blocks between them.
///
/// A device without a dedicated compute queue falls back to one queue for both, which is still
/// correct, only not concurrent.
///
/// Running it on a real second queue found two defects in the shared design rather than in this
/// sample, both since fixed: barriers named ALL_GRAPHICS on a compute only family, which is
/// invalid, and the swap chain's device latched semaphores were taken by whichever queue submitted
/// first, so the compute submit signalled the present before the frame was drawn.
internal sealed unsafe class MultiQueueSample : SampleApp
{
    private const uint Grid = 64;
    private const uint PointCount = Grid * Grid;
    private const uint VertexSize = 24;
    private const ulong VertexBufferSize = PointCount * VertexSize;
    private const uint ThreadsPerGroup = 64;

    private readonly DepthBuffer m_depthBuffer = new DepthBuffer();

    private ShaderModuleHandle m_computeShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;

    private IQueue? m_computeQueue;
    private ICommandPool? m_computePool;
    private BindGroupLayoutHandle m_computeLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupHandle m_computeBindGroup = BindGroupHandle.Invalid;
    private PipelineLayoutHandle m_computePipelineLayout = PipelineLayoutHandle.Invalid;
    private ComputePipelineHandle m_computePipeline = ComputePipelineHandle.Invalid;
    private BufferHandle m_paramsBuffer = BufferHandle.Invalid;
    private void* m_paramsMapped;

    private ICommandPool? m_graphicsPool;
    private BindGroupLayoutHandle m_renderLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupHandle m_renderBindGroup = BindGroupHandle.Invalid;
    private PipelineLayoutHandle m_renderPipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_renderPipeline = RenderPipelineHandle.Invalid;
    private BufferHandle m_viewProjectionBuffer = BufferHandle.Invalid;
    private void* m_viewProjectionMapped;

    /// Written by compute, read as geometry: the buffer both queues touch.
    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;

    private IFence? m_computeFence;
    private IFence? m_graphicsFence;
    private ulong m_computeFenceValue;
    private ulong m_graphicsFenceValue;
    private bool m_hasDedicatedCompute;

    protected override string Title => "Sample017 - MultiQueue (Async Compute)";

    protected override void OnResize(uint width, uint height) =>
        _ = m_depthBuffer.Recreate(Device!, width, height);

    protected override Result OnInit()
    {
        SelectComputeQueue();

        if (!LoadShader("Sample017_MultiQueue/Compute.hlsl", Shaders.ShaderStage.Compute,
            "CSMain", "CS").TryGetValue(out ShaderModuleHandle computeShader))
        {
            return ErrorCode.Unknown;
        }

        m_computeShader = computeShader;

        if (!LoadShader("Sample017_MultiQueue/Render.hlsl", Shaders.ShaderStage.Vertex, "VSMain",
            "VS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample017_MultiQueue/Render.hlsl", Shaders.ShaderStage.Fragment,
            "PSMain", "PS").TryGetValue(out ShaderModuleHandle pixelShader))
        {
            return ErrorCode.Unknown;
        }

        m_pixelShader = pixelShader;

        if (!CreateBuffers().IsOk || !CreateComputePipeline().IsOk)
        {
            return ErrorCode.Unknown;
        }

        _ = m_depthBuffer.Recreate(Device!, Width, Height);

        if (!CreateRenderPipeline().IsOk || !CreatePoolsAndFences().IsOk)
        {
            return ErrorCode.Unknown;
        }

        return Result.Ok;
    }

    protected override void OnRender()
    {
        // Only the GRAPHICS fence is waited on by the CPU. The compute work is ordered against it
        // on the GPU rather than here.
        if (m_graphicsFenceValue > 0)
        {
            _ = m_graphicsFence!.Wait(m_graphicsFenceValue);
        }

        if (!SwapChain!.AcquireNextImage().IsOk)
        {
            return;
        }

        UpdateUniforms();
        SubmitCompute();
        SubmitGraphics();

        _ = SwapChain.Present(GraphicsQueue!);
    }

    protected override void OnShutdown()
    {
        m_depthBuffer.Destroy(Device!);
        if (m_graphicsFence != null)
        {
            Device!.DestroyFence(ref m_graphicsFence);
        }

        if (m_computeFence != null)
        {
            Device!.DestroyFence(ref m_computeFence);
        }

        if (m_computePool != null)
        {
            Device!.DestroyCommandPool(ref m_computePool);
        }

        if (m_graphicsPool != null)
        {
            Device!.DestroyCommandPool(ref m_graphicsPool);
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

    /// A dedicated compute queue where the device has one, the graphics queue otherwise.
    ///
    /// Falling back is correct rather than degraded: the fence still orders the two submissions,
    /// they simply run on the same queue.
    private void SelectComputeQueue()
    {
        if (Device!.GetQueueCount(QueueType.Compute) == 0)
        {
            m_computeQueue = GraphicsQueue;
            m_hasDedicatedCompute = false;
            Console.WriteLine("No dedicated compute queue, so the graphics queue serves both");
            return;
        }

        m_computeQueue = Device.GetQueue(QueueType.Compute, 0);
        m_hasDedicatedCompute = true;
        Console.WriteLine("Using a dedicated compute queue");
    }

    private Result CreateBuffers()
    {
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

    private Result CreatePoolsAndFences()
    {
        if (!Device!.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? graphicsPool))
        {
            return ErrorCode.Unknown;
        }

        m_graphicsPool = graphicsPool;

        // The pool's queue type must MATCH the queue its buffers are submitted to, so it follows
        // whichever queue was selected above.
        QueueType computePoolType = m_hasDedicatedCompute
            ? QueueType.Compute
            : QueueType.Graphics;
        if (!Device.CreateCommandPool(computePoolType).TryGetValue(out ICommandPool? computePool))
        {
            return ErrorCode.Unknown;
        }

        m_computePool = computePool;

        if (!Device.CreateFence(0).TryGetValue(out IFence? computeFence))
        {
            return ErrorCode.Unknown;
        }

        m_computeFence = computeFence;

        if (!Device.CreateFence(0).TryGetValue(out IFence? graphicsFence))
        {
            return ErrorCode.Unknown;
        }

        m_graphicsFence = graphicsFence;
        return Result.Ok;
    }

    private void UpdateUniforms()
    {
        float[] parameters = [TotalTime, 0, 1.0f, 0];
        parameters[1] = BitConverter.UInt32BitsToSingle(PointCount);
        fixed (float* at = parameters)
        {
            Buffer.MemoryCopy(at, m_paramsMapped, 16, 16);
        }

        float aspect = (float)Width / Height;
        float cameraAngle = TotalTime * 0.4f;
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

    private void SubmitCompute()
    {
        m_computePool!.Reset();
        if (!m_computePool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
        {
            return;
        }

        encoder!.TransitionBuffer(m_vertexBuffer, ResourceState.VertexBuffer,
            ResourceState.ShaderWrite);

        IComputePassEncoder pass = encoder.BeginComputePass("AsyncCompute")!;
        pass.SetPipeline(m_computePipeline);
        pass.SetBindGroup(0, m_computeBindGroup);
        pass.Dispatch((PointCount + ThreadsPerGroup - 1) / ThreadsPerGroup);
        pass.End();

        encoder.TransitionBuffer(m_vertexBuffer, ResourceState.ShaderWrite,
            ResourceState.VertexBuffer);

        ICommandBuffer commandBuffer = encoder.Finish()!;
        m_computeFenceValue++;
        ICommandBuffer[] buffers = [commandBuffer];

        // Signals only. Nothing waits on the CPU for this.
        m_computeQueue!.Submit(buffers, m_computeFence!, m_computeFenceValue);
        m_computePool.DestroyEncoder(ref encoder);
    }

    private void SubmitGraphics()
    {
        m_graphicsPool!.Reset();
        if (!m_graphicsPool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
        {
            return;
        }

        encoder!.TransitionTexture(SwapChain!.CurrentTexture, ResourceState.Undefined,
            ResourceState.RenderTarget);
        encoder.TransitionTexture(m_depthBuffer.Texture, ResourceState.Undefined,
            ResourceState.DepthStencilWrite);

        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = SwapChain.CurrentTextureView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = new ClearColor(0.03f, 0.03f, 0.06f, 1.0f),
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

        encoder.TransitionTexture(SwapChain.CurrentTexture, ResourceState.RenderTarget,
            ResourceState.Present);

        ICommandBuffer commandBuffer = encoder.Finish()!;
        m_graphicsFenceValue++;
        ICommandBuffer[] buffers = [commandBuffer];

        // WAITS on the compute fence and signals its own. The wait happens on the GPU, so the two
        // queues overlap and the CPU is already ahead by the time this runs.
        IFence[] waitFences = [m_computeFence!];
        ulong[] waitValues = [m_computeFenceValue];
        GraphicsQueue!.SubmitFrame(buffers, SwapChain, waitFences, waitValues, m_graphicsFence!,
            m_graphicsFenceValue);
        m_graphicsPool.DestroyEncoder(ref encoder);
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using MultiQueueSample app = new MultiQueueSample();
        return app.Run(args);
    }
}
