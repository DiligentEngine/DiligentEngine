using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample010_MSAA;

/// Four times multisampling, resolved to the swap chain.
///
/// A single triangle, because what is on show is the EDGES: drawn without multisampling they step,
/// and with it they do not. The pass renders into a four sample target and names the back buffer
/// as its resolve target, so the resolve happens as the pass ends rather than as a separate
/// command.
internal sealed class MSAASample : SampleApp
{
    private const uint SampleCount = 4;

    /// Position then colour. Deliberately not axis aligned, so every edge is a diagonal and
    /// aliasing has somewhere to show.
    private static readonly float[] Vertices =
    [
        0.0f, 0.7f, 0.0f, 1.0f, 0.0f, 0.0f,
        0.7f, -0.5f, 0.0f, 0.0f, 1.0f, 0.0f,
        -0.7f, -0.5f, 0.0f, 0.0f, 0.0f, 1.0f,
    ];

    private static readonly ushort[] Indices = [0, 1, 2];

    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private BufferHandle m_indexBuffer = BufferHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private TextureHandle m_multisampleTexture = TextureHandle.Invalid;
    private TextureViewHandle m_multisampleView = TextureViewHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample010 - MSAA (4x)";

    protected override void OnResize(uint width, uint height) =>
        RecreateMultisampleTarget(width, height);

    protected override Result OnInit()
    {
        if (!LoadShader("Sample010_MSAA/Shader.hlsl", Shaders.ShaderStage.Vertex, "VSMain", "VS")
            .TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample010_MSAA/Shader.hlsl", Shaders.ShaderStage.Fragment, "PSMain",
            "PS").TryGetValue(out ShaderModuleHandle pixelShader))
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

        if (!CreatePipeline().IsOk)
        {
            return ErrorCode.Unknown;
        }

        RecreateMultisampleTarget(Width, Height);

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
        encoder.TransitionTexture(m_multisampleTexture, ResourceState.Undefined,
            ResourceState.RenderTarget);

        // Rendered into the MULTISAMPLED view, with the back buffer named as the resolve target.
        // The resolve is then part of ending the pass, which is cheaper than a separate resolve
        // command and is what the hardware is built for.
        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = m_multisampleView,
            ResolveTarget = SwapChain.CurrentTextureView,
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
        if (m_multisampleView.IsValid)
        {
            Device!.DestroyTextureView(ref m_multisampleView);
        }

        if (m_multisampleTexture.IsValid)
        {
            Device!.DestroyTexture(ref m_multisampleTexture);
        }

        if (m_fence != null)
        {
            Device!.DestroyFence(ref m_fence);
        }

        if (m_pool != null)
        {
            Device!.DestroyCommandPool(ref m_pool);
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

    /// The multisampled colour target, which is what is actually rendered into.
    private void RecreateMultisampleTarget(uint width, uint height)
    {
        if (m_multisampleView.IsValid)
        {
            Device!.DestroyTextureView(ref m_multisampleView);
        }

        if (m_multisampleTexture.IsValid)
        {
            Device!.DestroyTexture(ref m_multisampleTexture);
        }

        TextureDesc textureDesc = TextureDesc.RenderTarget(SwapChain!.Format, width, height,
            SampleCount, "MSAATarget");
        if (!Device!.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
        {
            return;
        }

        m_multisampleTexture = texture;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = SwapChain.Format,
            MipLevelCount = 1,
            ArrayLayerCount = 1,
        };

        if (Device.CreateTextureView(m_multisampleTexture, viewDesc)
            .TryGetValue(out TextureViewHandle view))
        {
            m_multisampleView = view;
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
                Format = VertexFormat.Float32x3, Offset = 12, ShaderLocation = 1,
            },
        ];

        VertexBufferLayout vertexLayout = new VertexBufferLayout
        {
            Stride = 24,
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

        // The pipeline's sample count must MATCH the attachment's, or the pass is refused.
        desc.Multisample.Count = SampleCount;

        if (!Device!.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return ErrorCode.Unknown;
        }

        m_pipeline = pipeline;
        return Result.Ok;
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using MSAASample app = new MSAASample();
        return app.Run(args);
    }
}
