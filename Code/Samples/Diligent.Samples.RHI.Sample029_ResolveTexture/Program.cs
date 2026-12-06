using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample029_ResolveTexture;

/// Four times multisampling resolved EXPLICITLY, as a command rather than as part of ending the
/// pass.
///
/// The contrast with Sample010: there the pass named a resolve target and the hardware did it on
/// the way out. Here the pass resolves nothing and ResolveTexture does it afterwards, which is
/// what a renderer needs when the multisampled result has to be used for something else before it
/// is flattened.
internal sealed class ResolveTextureSample : SampleApp
{
    private const uint SampleCount = 4;

    /// A star: a centre, five outer points and five inner ones. Every edge is a diagonal, which
    /// is what makes the multisampling visible.
    private static readonly float[] Vertices =
    [
        0.000f, 0.000f, 0.0f, 1.0f, 1.0f, 1.0f, 1.0f,
        0.000f, 0.700f, 0.0f, 1.0f, 0.2f, 0.2f, 1.0f,
        0.665f, 0.216f, 0.0f, 0.2f, 1.0f, 0.2f, 1.0f,
        0.411f, -0.566f, 0.0f, 0.2f, 0.3f, 1.0f, 1.0f,
        -0.411f, -0.566f, 0.0f, 1.0f, 1.0f, 0.2f, 1.0f,
        -0.665f, 0.216f, 0.0f, 1.0f, 0.2f, 1.0f, 1.0f,
        0.238f, 0.327f, 0.0f, 0.8f, 0.7f, 0.5f, 1.0f,
        0.385f, -0.125f, 0.0f, 0.5f, 0.8f, 0.7f, 1.0f,
        0.000f, -0.405f, 0.0f, 0.5f, 0.5f, 0.9f, 1.0f,
        -0.385f, -0.125f, 0.0f, 0.9f, 0.8f, 0.5f, 1.0f,
        -0.238f, 0.327f, 0.0f, 0.9f, 0.5f, 0.8f, 1.0f,
    ];

    private static readonly ushort[] Indices =
    [
        0, 1, 6, 0, 6, 2, 0, 2, 7, 0, 7, 3, 0, 3, 8,
        0, 8, 4, 0, 4, 9, 0, 9, 5, 0, 5, 10, 0, 10, 1,
    ];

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

    protected override string Title => "Sample029 - ResolveTexture (Explicit 4x MSAA)";

    protected override void OnResize(uint width, uint height) =>
        RecreateMultisampleTarget(width, height);

    protected override Result OnInit()
    {
        if (!LoadShader("Sample029_ResolveTexture/Shader.hlsl", Shaders.ShaderStage.Vertex,
            "VSMain", "VS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample029_ResolveTexture/Shader.hlsl", Shaders.ShaderStage.Fragment,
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

        // From CopySrc, which is where the previous frame's resolve left it. The first frame's
        // texture is fresh, and a backend treats an unwritten image as discardable either way.
        encoder!.TransitionTexture(m_multisampleTexture, ResourceState.CopySrc,
            ResourceState.RenderTarget);

        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = m_multisampleView,

            // NO resolve target: that is the whole difference from the automatic path.
            ResolveTarget = TextureViewHandle.Invalid,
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
        pass.DrawIndexed(30);
        pass.End();

        // The resolve is a COPY, so both sides move to copy states. The back buffer is never a
        // render target in this frame at all.
        encoder.TransitionTexture(m_multisampleTexture, ResourceState.RenderTarget,
            ResourceState.CopySrc);
        encoder.TransitionTexture(SwapChain.CurrentTexture, ResourceState.Present,
            ResourceState.CopyDst);
        encoder.ResolveTexture(m_multisampleTexture, SwapChain.CurrentTexture);
        encoder.TransitionTexture(SwapChain.CurrentTexture, ResourceState.CopyDst,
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

        // RenderTarget to draw into and CopySrc because the RESOLVE reads it, which an automatic
        // resolve would not have needed.
        TextureDesc textureDesc = new TextureDesc
        {
            Format = SwapChain!.Format,
            Width = width,
            Height = height,
            SampleCount = SampleCount,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "MsaaRT",
        };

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
        using ResolveTextureSample app = new ResolveTextureSample();
        return app.Run(args);
    }
}
