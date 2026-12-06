using System;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample024_OcclusionQuery;

/// Occlusion queries counting the pixels two quads actually pass, plus debug labels.
///
/// A near occluder is drawn first, then two test quads: one clear of it and one hidden behind it.
/// The counts come back a frame late and show the difference, which is what a renderer uses to
/// skip work for objects nothing can see.
///
/// The debug labels are for a GPU capture: they are what turns a flat list of commands into a
/// readable tree.
internal sealed unsafe class OcclusionQuerySample : SampleApp
{
    private const uint QueryCount = 2;
    private const float ReportInterval = 2.0f;

    /// Three quads, position then RGBA. The first is the OCCLUDER at depth 0.7, the nearest under
    /// the engine's reverse-Z convention (Depth: nearer is the larger value); the second is off
    /// to the left and clear of it; the third sits directly behind it at 0.3.
    private static readonly float[] Vertices =
    [
        -0.30f, -0.40f, 0.7f, 0.4f, 0.4f, 0.4f, 1.0f,
        0.30f, -0.40f, 0.7f, 0.4f, 0.4f, 0.4f, 1.0f,
        0.30f, 0.40f, 0.7f, 0.5f, 0.5f, 0.5f, 1.0f,
        -0.30f, 0.40f, 0.7f, 0.5f, 0.5f, 0.5f, 1.0f,

        -0.70f, -0.30f, 0.3f, 1.0f, 0.3f, 0.3f, 1.0f,
        0.00f, -0.30f, 0.3f, 1.0f, 0.3f, 0.3f, 1.0f,
        0.00f, 0.30f, 0.3f, 1.0f, 0.5f, 0.5f, 1.0f,
        -0.70f, 0.30f, 0.3f, 1.0f, 0.5f, 0.5f, 1.0f,

        -0.15f, -0.20f, 0.3f, 0.3f, 0.3f, 1.0f, 1.0f,
        0.15f, -0.20f, 0.3f, 0.3f, 0.3f, 1.0f, 1.0f,
        0.15f, 0.20f, 0.3f, 0.5f, 0.5f, 1.0f, 1.0f,
        -0.15f, 0.20f, 0.3f, 0.5f, 0.5f, 1.0f, 1.0f,
    ];

    private static readonly ushort[] Indices =
    [
        0, 1, 2, 0, 2, 3,
        4, 5, 6, 4, 6, 7,
        8, 9, 10, 8, 10, 11,
    ];

    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private BufferHandle m_indexBuffer = BufferHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private TextureHandle m_depthTexture = TextureHandle.Invalid;
    private TextureViewHandle m_depthView = TextureViewHandle.Invalid;
    private QuerySetHandle m_occlusionQueries = QuerySetHandle.Invalid;
    private BufferHandle m_queryResults = BufferHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;
    private int m_frameCount;
    private float m_lastReportTime;

    protected override string Title => "Sample024 - Occlusion Queries & Debug Labels";

    protected override DeviceFeatures RequiredFeatures
    {
        get
        {
            DeviceFeatures features = new DeviceFeatures
            {
                OcclusionQueries = true,
            };
            return features;
        }
    }

    protected override void OnResize(uint width, uint height) => RecreateDepth(width, height);

    protected override Result OnInit()
    {
        if (!LoadShader("Sample024_OcclusionQuery/Shader.hlsl", Shaders.ShaderStage.Vertex,
            "VSMain", "VS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample024_OcclusionQuery/Shader.hlsl", Shaders.ShaderStage.Fragment,
            "PSMain", "PS").TryGetValue(out ShaderModuleHandle pixelShader))
        {
            return ErrorCode.Unknown;
        }

        m_pixelShader = pixelShader;

        if (!CreateBuffers().IsOk)
        {
            return ErrorCode.Unknown;
        }

        if (!Device!.CreatePipelineLayout(new PipelineLayoutDesc())
            .TryGetValue(out PipelineLayoutHandle pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        m_pipelineLayout = pipelineLayout;

        RecreateDepth(Width, Height);

        if (!CreatePipeline().IsOk || !CreateQueries().IsOk)
        {
            return ErrorCode.Unknown;
        }

        if (!Device.CreateCommandPool(QueueType.Graphics).TryGetValue(out ICommandPool? pool))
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

        if (m_frameCount > 1)
        {
            ReportOcclusion();
        }

        if (!SwapChain!.AcquireNextImage().IsOk)
        {
            return;
        }

        m_pool!.Reset();
        if (!m_pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
        {
            return;
        }

        // Labels bracket the work for a GPU capture. They do nothing at runtime, which is why
        // they can be left in.
        encoder!.InsertDebugLabel("Frame Start", 0, 1, 0);

        encoder.ResetQuerySet(m_occlusionQueries, 0, QueryCount);
        encoder.TransitionTexture(SwapChain.CurrentTexture, ResourceState.Undefined,
            ResourceState.RenderTarget);
        encoder.TransitionTexture(m_depthTexture, ResourceState.Undefined,
            ResourceState.DepthStencilWrite);

        encoder.BeginDebugLabel("Main Render Pass", 0.2f, 0.5f, 1.0f);

        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = SwapChain.CurrentTextureView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = new ClearColor(0.08f, 0.08f, 0.12f, 1.0f),
        };

        DepthStencilAttachment depthAttachment = new DepthStencilAttachment
        {
            View = m_depthView,
            DepthLoadOp = LoadOp.Clear,
            DepthStoreOp = StoreOp.Store,
            DepthClearValue = Depth.ClearValue,
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);
        passDesc.DepthStencilAttachment = depthAttachment;

        // Declared when the pass BEGINS, not when a query starts: WebGPU requires it, and the
        // other backends accept it.
        passDesc.OcclusionQuerySet = m_occlusionQueries;

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;
        pass.SetPipeline(m_pipeline);
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);
        pass.SetVertexBuffer(0, m_vertexBuffer, 0);
        pass.SetIndexBuffer(m_indexBuffer, IndexFormat.UInt16, 0);

        // The occluder first, UNCOUNTED: it is what the others are tested against.
        pass.DrawIndexed(6, 1, 0, 0, 0);

        // Quad A, clear of the occluder, so it should report a large count.
        pass.BeginOcclusionQuery(m_occlusionQueries, 0);
        pass.DrawIndexed(6, 1, 6, 0, 0);
        pass.EndOcclusionQuery(m_occlusionQueries, 0);

        // Quad B, directly behind it, so it should report near zero.
        pass.BeginOcclusionQuery(m_occlusionQueries, 1);
        pass.DrawIndexed(6, 1, 12, 0, 0);
        pass.EndOcclusionQuery(m_occlusionQueries, 1);
        pass.End();

        encoder.EndDebugLabel();

        encoder.ResolveQuerySet(m_occlusionQueries, 0, QueryCount, m_queryResults, 0);
        encoder.TransitionTexture(SwapChain.CurrentTexture, ResourceState.RenderTarget,
            ResourceState.Present);

        ICommandBuffer commandBuffer = encoder.Finish()!;
        m_fenceValue++;
        ICommandBuffer[] buffers = [commandBuffer];
        GraphicsQueue!.SubmitFrame(buffers, SwapChain, m_fence!, m_fenceValue);
        _ = SwapChain.Present(GraphicsQueue);
        m_pool.DestroyEncoder(ref encoder);
        m_frameCount++;
    }

    protected override void OnShutdown()
    {
        if (m_fence != null)
        {
            Device!.DestroyFence(ref m_fence);
        }

        if (m_pool != null)
        {
            Device!.DestroyCommandPool(ref m_pool);
        }

        if (m_queryResults.IsValid)
        {
            Device!.DestroyBuffer(ref m_queryResults);
        }

        if (m_occlusionQueries.IsValid)
        {
            Device!.DestroyQuerySet(ref m_occlusionQueries);
        }

        if (m_pipeline.IsValid)
        {
            Device!.DestroyRenderPipeline(ref m_pipeline);
        }

        if (m_pipelineLayout.IsValid)
        {
            Device!.DestroyPipelineLayout(ref m_pipelineLayout);
        }

        if (m_depthView.IsValid)
        {
            Device!.DestroyTextureView(ref m_depthView);
        }

        if (m_depthTexture.IsValid)
        {
            Device!.DestroyTexture(ref m_depthTexture);
        }

        if (m_indexBuffer.IsValid)
        {
            Device!.DestroyBuffer(ref m_indexBuffer);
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
    }

    private void RecreateDepth(uint width, uint height)
    {
        if (m_depthView.IsValid)
        {
            Device!.DestroyTextureView(ref m_depthView);
        }

        if (m_depthTexture.IsValid)
        {
            Device!.DestroyTexture(ref m_depthTexture);
        }

        TextureDesc textureDesc = TextureDesc.DepthBuffer(
            TextureFormat.Depth24PlusStencil8, width, height, 1, "OcclusionDepth");
        if (!Device!.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
        {
            return;
        }

        m_depthTexture = texture;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.Depth24PlusStencil8,
            Dimension = TextureViewDimension.Texture2D,
            MipLevelCount = 1,
            ArrayLayerCount = 1,
        };

        if (Device.CreateTextureView(m_depthTexture, viewDesc)
            .TryGetValue(out TextureViewHandle view))
        {
            m_depthView = view;
        }
    }

    private Result CreateBuffers()
    {
        BufferDesc vertexDesc = new BufferDesc
        {
            Size = (ulong)(sizeof(float) * Vertices.Length),
            Usage = BufferUsage.Vertex | BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuOnly,
        };

        if (!Device!.CreateBuffer(vertexDesc).TryGetValue(out BufferHandle vertexBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_vertexBuffer = vertexBuffer;

        BufferDesc indexDesc = new BufferDesc
        {
            Size = (ulong)(sizeof(ushort) * Indices.Length),
            Usage = BufferUsage.Index | BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuOnly,
        };

        if (!Device.CreateBuffer(indexDesc).TryGetValue(out BufferHandle indexBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_indexBuffer = indexBuffer;

        if (!GraphicsQueue!.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return ErrorCode.Unknown;
        }

        batch!.WriteBuffer(m_vertexBuffer, 0, MemoryMarshal.AsBytes<float>(Vertices));
        batch.WriteBuffer(m_indexBuffer, 0, MemoryMarshal.AsBytes<ushort>(Indices));
        _ = batch.Submit();
        GraphicsQueue.DestroyTransferBatch(ref batch);
        return Result.Ok;
    }

    private Result CreatePipeline()
    {
        VertexAttribute[] attributes =
        [
            new VertexAttribute
            {
                Format = VertexFormat.Float32x3, Offset = 0, ShaderLocation = 0,
            },
            new VertexAttribute
            {
                Format = VertexFormat.Float32x4, Offset = 12, ShaderLocation = 1,
            },
        ];

        VertexBufferLayout vertexLayout = new VertexBufferLayout
        {
            Stride = 28,
            Attributes = attributes,
        };

        ColorTargetState colorTarget = new ColorTargetState { Format = SwapChain!.Format };

        VertexBufferLayout[] buffers = [vertexLayout];
        ColorTargetState[] targets = [colorTarget];

        RenderPipelineDesc desc = new RenderPipelineDesc();
        desc.Layout = m_pipelineLayout;
        desc.Vertex.Shader = new ProgrammableStage(m_vertexShader, "VSMain", ShaderStage.Vertex);
        desc.Vertex.Buffers = buffers;
        desc.Fragment = new FragmentState
        {
            Shader = new ProgrammableStage(m_pixelShader, "PSMain", ShaderStage.Fragment),
            Targets = targets,
        };

        // Depth WRITING and testing: the occluder has to actually occlude, which it can only do
        // by having been recorded in the depth buffer.
        desc.DepthStencil = new DepthStencilState
        {
            Format = TextureFormat.Depth24PlusStencil8,
            DepthWriteEnabled = true,
            DepthCompare = Depth.Nearer,
        };

        if (!Device!.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return ErrorCode.Unknown;
        }

        m_pipeline = pipeline;
        return Result.Ok;
    }

    private Result CreateQueries()
    {
        QuerySetDesc querySetDesc = new QuerySetDesc
        {
            Type = QueryType.Occlusion,
            Count = QueryCount,
            Label = "OcclusionQS",
        };

        if (!Device!.CreateQuerySet(querySetDesc).TryGetValue(out QuerySetHandle querySet))
        {
            return ErrorCode.Unknown;
        }

        m_occlusionQueries = querySet;

        BufferDesc resultDesc = new BufferDesc
        {
            Size = 16,
            Usage = BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuToCpu,
            Label = "OccResultBuf",
        };

        if (!Device.CreateBuffer(resultDesc).TryGetValue(out BufferHandle results))
        {
            return ErrorCode.Unknown;
        }

        m_queryResults = results;
        return Result.Ok;
    }

    private void ReportOcclusion()
    {
        ulong* mapped = (ulong*)Device!.Map(m_queryResults);
        if (mapped == null)
        {
            return;
        }

        try
        {
            if (TotalTime - m_lastReportTime < ReportInterval)
            {
                return;
            }

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Occlusion: QuadA={mapped[0]} pixels, QuadB={mapped[1]} pixels (B should be ~0)"));
            m_lastReportTime = TotalTime;
        }
        finally
        {
            Device.Unmap(m_queryResults);
        }
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using OcclusionQuerySample app = new OcclusionQuerySample();
        return app.Run(args);
    }
}
