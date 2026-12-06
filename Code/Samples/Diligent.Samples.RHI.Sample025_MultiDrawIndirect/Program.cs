using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample025_MultiDrawIndirect;

/// One indexed indirect draw's arguments, laid out exactly as the GPU reads them.
///
/// The field ORDER and sizes are the API's, not a choice: the buffer is consumed by the hardware
/// rather than by any code here.
[StructLayout(LayoutKind.Sequential)]
internal struct DrawIndexedIndirectArgs
{
    public uint IndexCountPerInstance;
    public uint InstanceCount;
    public uint StartIndexLocation;
    public int BaseVertexLocation;
    public uint StartInstanceLocation;
}

/// Four quads from ONE indirect draw, with wireframe overlaid as line topology.
///
/// The draw arguments live in a GPU buffer rather than in the command, so a compute shader could
/// have written them and the CPU need never know how many objects there are. Here they are
/// uploaded once, which is enough to show the mechanism.
internal sealed unsafe class MultiDrawIndirectSample : SampleApp
{
    private const uint DrawCount = 4;

    /// Four quads of four edges of two vertices.
    private const uint LineVertexCount = 32;

    /// Four quads, one per screen corner. Position then RGBA.
    private static readonly float[] Vertices =
    [
        -0.9f, 0.1f, 0.5f, 0.8f, 0.2f, 0.2f, 1.0f,
        -0.1f, 0.1f, 0.5f, 0.8f, 0.2f, 0.2f, 1.0f,
        -0.1f, 0.9f, 0.5f, 1.0f, 0.4f, 0.4f, 1.0f,
        -0.9f, 0.9f, 0.5f, 1.0f, 0.4f, 0.4f, 1.0f,
        0.1f, 0.1f, 0.5f, 0.2f, 0.8f, 0.2f, 1.0f,
        0.9f, 0.1f, 0.5f, 0.2f, 0.8f, 0.2f, 1.0f,
        0.9f, 0.9f, 0.5f, 0.4f, 1.0f, 0.4f, 1.0f,
        0.1f, 0.9f, 0.5f, 0.4f, 1.0f, 0.4f, 1.0f,
        -0.9f, -0.9f, 0.5f, 0.2f, 0.2f, 0.8f, 1.0f,
        -0.1f, -0.9f, 0.5f, 0.2f, 0.2f, 0.8f, 1.0f,
        -0.1f, -0.1f, 0.5f, 0.4f, 0.4f, 1.0f, 1.0f,
        -0.9f, -0.1f, 0.5f, 0.4f, 0.4f, 1.0f, 1.0f,
        0.1f, -0.9f, 0.5f, 0.8f, 0.8f, 0.2f, 1.0f,
        0.9f, -0.9f, 0.5f, 0.8f, 0.8f, 0.2f, 1.0f,
        0.9f, -0.1f, 0.5f, 1.0f, 1.0f, 0.4f, 1.0f,
        0.1f, -0.1f, 0.5f, 1.0f, 1.0f, 0.4f, 1.0f,
    ];

    private static readonly ushort[] Indices =
    [
        0, 1, 2, 0, 2, 3,
        4, 5, 6, 4, 6, 7,
        8, 9, 10, 8, 10, 11,
        12, 13, 14, 12, 14, 15,
    ];

    /// The same four quads as line PAIRS: a line list needs both ends of every segment, so each
    /// corner appears twice.
    private static readonly float[] LineVertices =
    [
        -0.9f, 0.1f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        -0.1f, 0.1f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        -0.1f, 0.1f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        -0.1f, 0.9f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        -0.1f, 0.9f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        -0.9f, 0.9f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        -0.9f, 0.9f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        -0.9f, 0.1f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        0.1f, 0.1f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        0.9f, 0.1f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        0.9f, 0.1f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        0.9f, 0.9f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        0.9f, 0.9f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        0.1f, 0.9f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        0.1f, 0.9f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        0.1f, 0.1f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        -0.9f, -0.9f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        -0.1f, -0.9f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        -0.1f, -0.9f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        -0.1f, -0.1f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        -0.1f, -0.1f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        -0.9f, -0.1f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        -0.9f, -0.1f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        -0.9f, -0.9f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        0.1f, -0.9f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        0.9f, -0.9f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        0.9f, -0.9f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        0.9f, -0.1f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        0.9f, -0.1f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        0.1f, -0.1f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        0.1f, -0.1f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
        0.1f, -0.9f, 0.4f, 1.0f, 1.0f, 1.0f, 1.0f,
    ];

    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private BufferHandle m_indexBuffer = BufferHandle.Invalid;
    private BufferHandle m_indirectBuffer = BufferHandle.Invalid;
    private BufferHandle m_lineVertexBuffer = BufferHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_fillPipeline = RenderPipelineHandle.Invalid;
    private RenderPipelineHandle m_linePipeline = RenderPipelineHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample025 - Multi-Draw Indirect & Lines";

    /// Issuing several draws from one indirect call is optional, so a device without it refuses
    /// rather than drawing only the first quad.
    protected override DeviceFeatures RequiredFeatures
    {
        get
        {
            DeviceFeatures features = new DeviceFeatures
            {
                MultiDrawIndirect = true,
            };
            return features;
        }
    }

    protected override Result OnInit()
    {
        if (!LoadShader("Sample025_MultiDrawIndirect/Shader.hlsl", Shaders.ShaderStage.Vertex,
            "VSMain", "VS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample025_MultiDrawIndirect/Shader.hlsl",
            Shaders.ShaderStage.Fragment, "PSMain", "PS")
            .TryGetValue(out ShaderModuleHandle pixelShader))
        {
            return ErrorCode.Unknown;
        }

        m_pixelShader = pixelShader;

        if (!CreateBuffers().IsOk || !CreatePipelines().IsOk)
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

        m_pool!.Reset();
        if (!m_pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
        {
            return;
        }

        encoder!.TransitionTexture(SwapChain.CurrentTexture, ResourceState.Undefined,
            ResourceState.RenderTarget);

        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = SwapChain.CurrentTextureView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = new ClearColor(0.06f, 0.06f, 0.1f, 1.0f),
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);

        // FOUR quads, ONE call. The stride is what lets the hardware walk from one argument
        // record to the next.
        pass.SetPipeline(m_fillPipeline);
        pass.SetVertexBuffer(0, m_vertexBuffer, 0);
        pass.SetIndexBuffer(m_indexBuffer, IndexFormat.UInt16, 0);
        pass.DrawIndexedIndirect(m_indirectBuffer, 0, DrawCount,
            (uint)sizeof(DrawIndexedIndirectArgs));

        // The wireframe on top, as ordinary lines rather than a wireframe fill mode.
        pass.SetPipeline(m_linePipeline);
        pass.SetVertexBuffer(0, m_lineVertexBuffer, 0);
        pass.Draw(LineVertexCount);
        pass.End();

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
        if (m_fence != null)
        {
            Device!.DestroyFence(ref m_fence);
        }

        if (m_pool != null)
        {
            Device!.DestroyCommandPool(ref m_pool);
        }

        if (m_linePipeline.IsValid)
        {
            Device!.DestroyRenderPipeline(ref m_linePipeline);
        }

        if (m_fillPipeline.IsValid)
        {
            Device!.DestroyRenderPipeline(ref m_fillPipeline);
        }

        if (m_pipelineLayout.IsValid)
        {
            Device!.DestroyPipelineLayout(ref m_pipelineLayout);
        }

        if (m_lineVertexBuffer.IsValid)
        {
            Device!.DestroyBuffer(ref m_lineVertexBuffer);
        }

        if (m_indirectBuffer.IsValid)
        {
            Device!.DestroyBuffer(ref m_indirectBuffer);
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

        BufferDesc lineDesc = new BufferDesc
        {
            Size = (ulong)(sizeof(float) * LineVertices.Length),
            Usage = BufferUsage.Vertex | BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuOnly,
        };

        if (!Device.CreateBuffer(lineDesc).TryGetValue(out BufferHandle lineBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_lineVertexBuffer = lineBuffer;

        // One argument record per quad, all reading the same vertex buffer and differing only in
        // where their indices start.
        DrawIndexedIndirectArgs[] args =
        [
            new DrawIndexedIndirectArgs
            {
                IndexCountPerInstance = 6, InstanceCount = 1, StartIndexLocation = 0,
            },
            new DrawIndexedIndirectArgs
            {
                IndexCountPerInstance = 6, InstanceCount = 1, StartIndexLocation = 6,
            },
            new DrawIndexedIndirectArgs
            {
                IndexCountPerInstance = 6, InstanceCount = 1, StartIndexLocation = 12,
            },
            new DrawIndexedIndirectArgs
            {
                IndexCountPerInstance = 6, InstanceCount = 1, StartIndexLocation = 18,
            },
        ];

        BufferDesc indirectDesc = new BufferDesc
        {
            Size = (ulong)sizeof(DrawIndexedIndirectArgs) * DrawCount,

            // INDIRECT usage: the hardware reads this buffer as commands, which needs saying.
            Usage = BufferUsage.Indirect | BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuOnly,
        };

        if (!Device.CreateBuffer(indirectDesc).TryGetValue(out BufferHandle indirectBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_indirectBuffer = indirectBuffer;

        if (!GraphicsQueue!.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return ErrorCode.Unknown;
        }

        batch!.WriteBuffer(m_vertexBuffer, 0, MemoryMarshal.AsBytes<float>(Vertices));
        batch.WriteBuffer(m_indexBuffer, 0, MemoryMarshal.AsBytes<ushort>(Indices));
        batch.WriteBuffer(m_lineVertexBuffer, 0, MemoryMarshal.AsBytes<float>(LineVertices));
        batch.WriteBuffer(m_indirectBuffer, 0,
            MemoryMarshal.AsBytes<DrawIndexedIndirectArgs>(args));
        _ = batch.Submit();
        GraphicsQueue.DestroyTransferBatch(ref batch);
        return Result.Ok;
    }

    private Result CreatePipelines()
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

        VertexBufferLayout[] buffers = [vertexLayout];

        ColorTargetState colorTarget = new ColorTargetState { Format = SwapChain!.Format };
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

        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        if (!Device.CreateRenderPipeline(desc)
            .TryGetValue(out RenderPipelineHandle fillPipeline))
        {
            return ErrorCode.Unknown;
        }

        m_fillPipeline = fillPipeline;

        // The SAME shaders with a different topology: a line list draws each pair of vertices as
        // a segment rather than each triple as a triangle.
        desc.Primitive.Topology = PrimitiveTopology.LineList;
        if (!Device.CreateRenderPipeline(desc)
            .TryGetValue(out RenderPipelineHandle linePipeline))
        {
            return ErrorCode.Unknown;
        }

        m_linePipeline = linePipeline;
        return Result.Ok;
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using MultiDrawIndirectSample app = new MultiDrawIndirectSample();
        return app.Run(args);
    }
}
