using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample008_DepthBuffer;

/// Depth testing: three overlapping quads drawn far to near, where what you see is decided by
/// depth rather than by draw order.
///
/// The quads are submitted in the order red, green, blue and their depths agree with that, so the
/// picture looks the same either way. The test is that the depth state is real: without it the
/// last drawn would simply win everywhere it overlaps.
internal sealed class DepthBufferSample : SampleApp
{
    /// Three quads, position then RGBA, one vertex per row. Depth INCREASES with each, so each is
    /// nearer the camera than the one before: the engine's reverse-Z convention (Depth: nearer is
    /// the larger value, the clear is the far plane at 0).
    private static readonly float[] Vertices =
    [
        // Red: large and furthest back.
        -0.6f, -0.6f, 0.2f, 1.0f, 0.2f, 0.2f, 1.0f,
        0.4f, -0.6f, 0.2f, 1.0f, 0.2f, 0.2f, 1.0f,
        0.4f, 0.6f, 0.2f, 1.0f, 0.2f, 0.2f, 1.0f,
        -0.6f, 0.6f, 0.2f, 1.0f, 0.2f, 0.2f, 1.0f,

        // Green: overlaps red, and nearer.
        -0.2f, -0.4f, 0.5f, 0.2f, 1.0f, 0.2f, 1.0f,
        0.6f, -0.4f, 0.5f, 0.2f, 1.0f, 0.2f, 1.0f,
        0.6f, 0.4f, 0.5f, 0.2f, 1.0f, 0.2f, 1.0f,
        -0.2f, 0.4f, 0.5f, 0.2f, 1.0f, 0.2f, 1.0f,

        // Blue: overlaps both, and nearest.
        -0.4f, -0.7f, 0.8f, 0.2f, 0.3f, 1.0f, 1.0f,
        0.2f, -0.7f, 0.8f, 0.2f, 0.3f, 1.0f, 1.0f,
        0.2f, 0.7f, 0.8f, 0.2f, 0.3f, 1.0f, 1.0f,
        -0.4f, 0.7f, 0.8f, 0.2f, 0.3f, 1.0f, 1.0f,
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
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample008 - Depth Buffer";

    protected override void OnResize(uint width, uint height) => RecreateDepth(width, height);

    protected override Result OnInit()
    {
        if (!LoadShader("Sample008_DepthBuffer/Shader.hlsl", Shaders.ShaderStage.Vertex,
            "VSMain", "VS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample008_DepthBuffer/Shader.hlsl", Shaders.ShaderStage.Fragment,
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

        if (!CreatePipeline().IsOk)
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
        encoder.TransitionTexture(m_depthTexture, ResourceState.Undefined,
            ResourceState.DepthStencilWrite);

        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = SwapChain.CurrentTextureView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = new ClearColor(0.05f, 0.05f, 0.08f, 1.0f),
        };

        // Cleared to the far plane, so the first quad drawn always passes.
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

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;
        pass.SetPipeline(m_pipeline);
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);
        pass.SetVertexBuffer(0, m_vertexBuffer, 0);
        pass.SetIndexBuffer(m_indexBuffer, IndexFormat.UInt16, 0);
        pass.DrawIndexed(18);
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

        if (m_depthView.IsValid)
        {
            Device!.DestroyTextureView(ref m_depthView);
        }

        if (m_depthTexture.IsValid)
        {
            Device!.DestroyTexture(ref m_depthTexture);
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

    /// The depth target is built by hand here rather than through the framework's helper, since
    /// this sample is about the depth attachment itself.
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
            TextureFormat.Depth24PlusStencil8, width, height, 1, "DepthTex");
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

        // Writing AND testing: a pipeline that tests without writing would let every quad pass,
        // since nothing would ever have been recorded to test against.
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
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using DepthBufferSample app = new DepthBufferSample();
        return app.Run(args);
    }
}
