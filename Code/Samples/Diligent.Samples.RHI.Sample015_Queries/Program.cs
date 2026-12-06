using System;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample015_Queries;

/// GPU timestamps around a render pass, resolved and read back.
///
/// The result is read a frame LATE, after the fence for that frame has been waited on: a timestamp
/// is only meaningful once the work it brackets has finished, and reading it in the same frame
/// would either stall or return nothing.
internal sealed unsafe class QuerySample : SampleApp
{
    /// One before the pass and one after.
    private const uint QueryCount = 2;

    /// Two 64 bit timestamps.
    private const ulong QueryResultSize = 16;

    /// How often the measurement is printed, so the log stays readable.
    private const float ReportInterval = 2.0f;

    private static readonly float[] Vertices =
    [
        0.0f, 0.5f, 0.0f, 1.0f, 0.3f, 0.3f, 1.0f,
        0.5f, -0.5f, 0.0f, 0.3f, 1.0f, 0.3f, 1.0f,
        -0.5f, -0.5f, 0.0f, 0.3f, 0.3f, 1.0f, 1.0f,
    ];

    private static readonly ushort[] Indices = [0, 1, 2];

    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private BufferHandle m_indexBuffer = BufferHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private QuerySetHandle m_timestampQueries = QuerySetHandle.Invalid;
    private BufferHandle m_queryResults = BufferHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;
    private int m_frameCount;
    private float m_lastReportTime;

    protected override string Title => "Sample015 - GPU Queries";

    /// Timestamps are an optional feature, so a device without them refuses here rather than
    /// returning zeros that look like an impossibly fast pass.
    protected override DeviceFeatures RequiredFeatures
    {
        get
        {
            DeviceFeatures features = new DeviceFeatures
            {
                TimestampQueries = true,
            };
            return features;
        }
    }

    protected override Result OnInit()
    {
        if (!LoadShader("Sample015_Queries/Shader.hlsl", Shaders.ShaderStage.Vertex, "VSMain",
            "VS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample015_Queries/Shader.hlsl", Shaders.ShaderStage.Fragment, "PSMain",
            "PS").TryGetValue(out ShaderModuleHandle pixelShader))
        {
            return ErrorCode.Unknown;
        }

        m_pixelShader = pixelShader;

        if (!CreateBuffers().IsOk || !CreatePipeline().IsOk || !CreateQueries().IsOk)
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

        // Read AFTER the wait, so what is in the buffer is a completed frame's. The first two
        // frames have nothing to read yet.
        if (m_frameCount > 1)
        {
            ReportTimestamps();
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

        // Reset before use: a query that still holds last frame's value would resolve to it
        // rather than to this frame's.
        encoder!.ResetQuerySet(m_timestampQueries, 0, QueryCount);
        encoder.TransitionTexture(SwapChain.CurrentTexture, ResourceState.Undefined,
            ResourceState.RenderTarget);

        encoder.WriteTimestamp(m_timestampQueries, 0);

        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = SwapChain.CurrentTextureView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = new ClearColor(0.08f, 0.08f, 0.12f, 1.0f),
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;
        pass.SetPipeline(m_pipeline);
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);
        pass.SetVertexBuffer(0, m_vertexBuffer, 0);
        pass.SetIndexBuffer(m_indexBuffer, IndexFormat.UInt16, 0);
        pass.DrawIndexed(3);
        pass.End();

        encoder.WriteTimestamp(m_timestampQueries, 1);

        // Resolving copies the query values into a buffer the CPU can map; the query set itself is
        // not readable.
        encoder.ResolveQuerySet(m_timestampQueries, 0, QueryCount, m_queryResults, 0);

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

        if (m_timestampQueries.IsValid)
        {
            Device!.DestroyQuerySet(ref m_timestampQueries);
        }

        if (m_pipeline.IsValid)
        {
            Device!.DestroyRenderPipeline(ref m_pipeline);
        }

        if (m_pipelineLayout.IsValid)
        {
            Device!.DestroyPipelineLayout(ref m_pipelineLayout);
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
        if (!Device!.CreatePipelineLayout(new PipelineLayoutDesc())
            .TryGetValue(out PipelineLayoutHandle pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        m_pipelineLayout = pipelineLayout;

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

        if (!Device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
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
            Type = QueryType.Timestamp,
            Count = QueryCount,
        };

        if (!Device!.CreateQuerySet(querySetDesc).TryGetValue(out QuerySetHandle querySet))
        {
            return ErrorCode.Unknown;
        }

        m_timestampQueries = querySet;

        // GpuToCpu, because reading a timestamp is the whole point and a device local buffer
        // could not be mapped.
        BufferDesc resultDesc = new BufferDesc
        {
            Size = QueryResultSize,
            Usage = BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuToCpu,
        };

        if (!Device.CreateBuffer(resultDesc).TryGetValue(out BufferHandle results))
        {
            return ErrorCode.Unknown;
        }

        m_queryResults = results;
        return Result.Ok;
    }

    /// Turns the two raw timestamps into a duration and prints it, occasionally.
    private void ReportTimestamps()
    {
        ulong* mapped = (ulong*)Device!.Map(m_queryResults);
        if (mapped == null)
        {
            return;
        }

        try
        {
            ulong ticks = mapped[1] - mapped[0];

            // The period is nanoseconds PER TICK, which is what turns a difference into a
            // duration and differs between devices.
            float period = GraphicsQueue!.TimestampPeriod();
            float microseconds = ticks * period / 1000.0f;

            if (TotalTime - m_lastReportTime < ReportInterval)
            {
                return;
            }

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"GPU render pass time: {microseconds:0.00} us ({ticks} ticks, period={period:0.00} ns)"));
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
        using QuerySample app = new QuerySample();
        return app.Run(args);
    }
}
