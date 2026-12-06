using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample006_Blending;

/// Alpha blending: an opaque background with three translucent quads over it.
///
/// TWO pipelines from ONE pair of shaders. Blending is pipeline state, not shader code, so the
/// only difference between them is the colour target's blend, and switching between them mid pass
/// is what draws the opaque quad without blending and the rest with.
internal sealed class BlendingSample : SampleApp
{
    /// Four quads: an opaque backdrop, then three translucent ones at decreasing depth so they
    /// overlap. Position then RGBA, one vertex per row.
    private static readonly float[] Vertices =
    [
        // Backdrop, opaque and furthest back.
        -0.9f, -0.9f, 0.5f, 0.15f, 0.15f, 0.2f, 1.0f,
        0.9f, -0.9f, 0.5f, 0.15f, 0.15f, 0.2f, 1.0f,
        0.9f, 0.9f, 0.5f, 0.15f, 0.15f, 0.2f, 1.0f,
        -0.9f, 0.9f, 0.5f, 0.15f, 0.15f, 0.2f, 1.0f,

        // Red, half transparent.
        -0.6f, -0.4f, 0.3f, 1.0f, 0.2f, 0.2f, 0.5f,
        0.1f, -0.4f, 0.3f, 1.0f, 0.2f, 0.2f, 0.5f,
        0.1f, 0.4f, 0.3f, 1.0f, 0.2f, 0.2f, 0.5f,
        -0.6f, 0.4f, 0.3f, 1.0f, 0.2f, 0.2f, 0.5f,

        // Green.
        -0.3f, -0.5f, 0.2f, 0.2f, 1.0f, 0.2f, 0.5f,
        0.4f, -0.5f, 0.2f, 0.2f, 1.0f, 0.2f, 0.5f,
        0.4f, 0.3f, 0.2f, 0.2f, 1.0f, 0.2f, 0.5f,
        -0.3f, 0.3f, 0.2f, 0.2f, 1.0f, 0.2f, 0.5f,

        // Blue, nearest.
        -0.1f, -0.3f, 0.1f, 0.2f, 0.3f, 1.0f, 0.5f,
        0.6f, -0.3f, 0.1f, 0.2f, 0.3f, 1.0f, 0.5f,
        0.6f, 0.5f, 0.1f, 0.2f, 0.3f, 1.0f, 0.5f,
        -0.1f, 0.5f, 0.1f, 0.2f, 0.3f, 1.0f, 0.5f,
    ];

    private static readonly ushort[] Indices =
    [
        0, 1, 2, 0, 2, 3,
        4, 5, 6, 4, 6, 7,
        8, 9, 10, 8, 10, 11,
        12, 13, 14, 12, 14, 15,
    ];

    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private BufferHandle m_indexBuffer = BufferHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_opaquePipeline = RenderPipelineHandle.Invalid;
    private RenderPipelineHandle m_blendPipeline = RenderPipelineHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample006 - Alpha Blending";

    protected override Result OnInit()
    {
        if (!LoadShader("Sample006_Blending/Shader.hlsl", Shaders.ShaderStage.Vertex, "VSMain",
            "VS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample006_Blending/Shader.hlsl", Shaders.ShaderStage.Fragment, "PSMain",
            "PS").TryGetValue(out ShaderModuleHandle pixelShader))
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
            ClearValue = new ClearColor(0.05f, 0.05f, 0.08f, 1.0f),
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);
        pass.SetVertexBuffer(0, m_vertexBuffer, 0);
        pass.SetIndexBuffer(m_indexBuffer, IndexFormat.UInt16, 0);

        // The backdrop first and unblended, so the translucent quads have something to blend
        // against. There is no depth buffer here, so submission order IS draw order.
        pass.SetPipeline(m_opaquePipeline);
        pass.DrawIndexed(6, 1, 0, 0, 0);

        // The three translucent quads in one call, back to front by construction.
        pass.SetPipeline(m_blendPipeline);
        pass.DrawIndexed(18, 1, 6, 0, 0);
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

        if (m_blendPipeline.IsValid)
        {
            Device!.DestroyRenderPipeline(ref m_blendPipeline);
        }

        if (m_opaquePipeline.IsValid)
        {
            Device!.DestroyRenderPipeline(ref m_opaquePipeline);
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

    private Result CreatePipelines()
    {
        // The shaders bind nothing, so the layout is empty.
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

        RenderPipelineDesc desc = new RenderPipelineDesc();
        desc.Layout = m_pipelineLayout;
        desc.Vertex.Shader = new ProgrammableStage(m_vertexShader, "VSMain", ShaderStage.Vertex);
        desc.Vertex.Buffers = buffers;

        ColorTargetState opaqueTarget = new ColorTargetState { Format = SwapChain!.Format };
        ColorTargetState[] opaqueTargets = [opaqueTarget];
        desc.Fragment = new FragmentState
        {
            Shader = new ProgrammableStage(m_pixelShader, "PSMain", ShaderStage.Fragment),
            Targets = opaqueTargets,
        };

        if (!Device.CreateRenderPipeline(desc)
            .TryGetValue(out RenderPipelineHandle opaquePipeline))
        {
            return ErrorCode.Unknown;
        }

        m_opaquePipeline = opaquePipeline;

        // The SAME description with one field changed, which is the point: blending is pipeline
        // state rather than anything the shader knows about.
        ColorTargetState blendTarget = new ColorTargetState
        {
            Format = SwapChain.Format,
            Blend = BlendState.AlphaBlend,
        };

        ColorTargetState[] blendTargets = [blendTarget];
        desc.Fragment = new FragmentState
        {
            Shader = new ProgrammableStage(m_pixelShader, "PSMain", ShaderStage.Fragment),
            Targets = blendTargets,
        };

        if (!Device.CreateRenderPipeline(desc)
            .TryGetValue(out RenderPipelineHandle blendPipeline))
        {
            return ErrorCode.Unknown;
        }

        m_blendPipeline = blendPipeline;
        return Result.Ok;
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using BlendingSample app = new BlendingSample();
        return app.Run(args);
    }
}
