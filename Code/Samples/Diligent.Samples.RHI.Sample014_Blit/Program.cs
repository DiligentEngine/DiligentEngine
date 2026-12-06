using System;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample014_Blit;

/// A spinning triangle rendered small and blitted up to fill the window.
///
/// The blit is a SCALED copy, not a draw: no pipeline, no shader, no pass. A small offscreen
/// target enlarged to the whole window makes the filtering obvious.
internal sealed unsafe class BlitSample : SampleApp
{
    /// Deliberately small, so the blit is scaling UP by a large factor.
    private const uint OffscreenSize = 128;

    /// Three vertices of three position floats and four colour floats.
    private const ulong VertexBufferSize = 84;

    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private TextureHandle m_offscreenTexture = TextureHandle.Invalid;
    private TextureViewHandle m_offscreenView = TextureViewHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample014 - Blit (Scaled Copy)";

    protected override Result OnInit()
    {
        if (!LoadShader("Sample014_Blit/Shader.hlsl", Shaders.ShaderStage.Vertex, "VSMain", "VS")
            .TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample014_Blit/Shader.hlsl", Shaders.ShaderStage.Fragment, "PSMain",
            "PS").TryGetValue(out ShaderModuleHandle pixelShader))
        {
            return ErrorCode.Unknown;
        }

        m_pixelShader = pixelShader;

        // Rewritten every frame with the rotated triangle, so it is host visible.
        BufferDesc vertexDesc = new BufferDesc
        {
            Size = VertexBufferSize,
            Usage = BufferUsage.Vertex,
            Memory = MemoryLocation.CpuToGpu,
        };

        if (!Device!.CreateBuffer(vertexDesc).TryGetValue(out BufferHandle vertexBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_vertexBuffer = vertexBuffer;

        if (!Device.CreatePipelineLayout(new PipelineLayoutDesc())
            .TryGetValue(out PipelineLayoutHandle pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        m_pipelineLayout = pipelineLayout;

        if (!CreateOffscreenTarget().IsOk || !CreatePipeline().IsOk)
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

        UpdateTriangle();

        m_pool!.Reset();
        if (!m_pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
        {
            return;
        }

        // Drawn at the OFFSCREEN size, not the window's: the viewport is what decides how much of
        // the small target the triangle fills.
        encoder!.TransitionTexture(m_offscreenTexture, ResourceState.Undefined,
            ResourceState.RenderTarget);

        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = m_offscreenView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = new ClearColor(0.15f, 0.1f, 0.2f, 1.0f),
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;
        pass.SetPipeline(m_pipeline);
        pass.SetViewport(0, 0, OffscreenSize, OffscreenSize, 0, 1);
        pass.SetScissor(0, 0, OffscreenSize, OffscreenSize);
        pass.SetVertexBuffer(0, m_vertexBuffer, 0);
        pass.Draw(3);
        pass.End();

        // The blit is a COPY, so both sides move to copy states rather than to anything a pass
        // would use. The back buffer is never a render target this frame.
        encoder.TransitionTexture(m_offscreenTexture, ResourceState.RenderTarget,
            ResourceState.CopySrc);
        encoder.TransitionTexture(SwapChain.CurrentTexture, ResourceState.Undefined,
            ResourceState.CopyDst);
        encoder.Blit(m_offscreenTexture, SwapChain.CurrentTexture);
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
        if (m_fence != null)
        {
            Device!.DestroyFence(ref m_fence);
        }

        if (m_pool != null)
        {
            Device!.DestroyCommandPool(ref m_pool);
        }

        if (m_offscreenView.IsValid)
        {
            Device!.DestroyTextureView(ref m_offscreenView);
        }

        if (m_offscreenTexture.IsValid)
        {
            Device!.DestroyTexture(ref m_offscreenTexture);
        }

        if (m_pipeline.IsValid)
        {
            Device!.DestroyRenderPipeline(ref m_pipeline);
        }

        if (m_pipelineLayout.IsValid)
        {
            Device!.DestroyPipelineLayout(ref m_pipelineLayout);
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

    private Result CreateOffscreenTarget()
    {
        // The SWAP CHAIN's format, because a blit between differing formats is not guaranteed and
        // this one is a straight scale.
        TextureDesc desc = new TextureDesc
        {
            Format = SwapChain!.Format,
            Width = OffscreenSize,
            Height = OffscreenSize,
            MipLevelCount = 1,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc | TextureUsage.Sampled,
        };

        if (!Device!.CreateTexture(desc).TryGetValue(out TextureHandle texture))
        {
            return ErrorCode.Unknown;
        }

        m_offscreenTexture = texture;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = SwapChain.Format,
            MipLevelCount = 1,
            ArrayLayerCount = 1,
        };

        if (!Device.CreateTextureView(m_offscreenTexture, viewDesc)
            .TryGetValue(out TextureViewHandle view))
        {
            return ErrorCode.Unknown;
        }

        m_offscreenView = view;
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

        if (!Device!.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return ErrorCode.Unknown;
        }

        m_pipeline = pipeline;
        return Result.Ok;
    }

    /// Rotates the triangle on the CPU and writes it into the mapped buffer.
    ///
    /// There is no uniform buffer here, so the rotation is baked into the positions: the sample is
    /// about the blit, not about transforms.
    private void UpdateTriangle()
    {
        float angle = TotalTime * 2.0f;
        float cosine = float.Cos(angle);
        float sine = float.Sin(angle);

        float[] basePositions = [0.0f, 0.5f, 0.433f, -0.25f, -0.433f, -0.25f];
        float[] colors =
        [
            1.0f, 0.2f, 0.2f, 1.0f,
            0.2f, 1.0f, 0.2f, 1.0f,
            0.2f, 0.4f, 1.0f, 1.0f,
        ];

        float[] vertices = new float[21];
        for (int i = 0; i < 3; i++)
        {
            float x = basePositions[i * 2];
            float y = basePositions[(i * 2) + 1];
            vertices[(i * 7) + 0] = (x * cosine) - (y * sine);
            vertices[(i * 7) + 1] = (x * sine) + (y * cosine);
            vertices[(i * 7) + 2] = 0.0f;
            vertices[(i * 7) + 3] = colors[(i * 4) + 0];
            vertices[(i * 7) + 4] = colors[(i * 4) + 1];
            vertices[(i * 7) + 5] = colors[(i * 4) + 2];
            vertices[(i * 7) + 6] = colors[(i * 4) + 3];
        }

        void* mapped = Device!.Map(m_vertexBuffer);
        if (mapped != null)
        {
            fixed (float* at = vertices)
            {
                Buffer.MemoryCopy(at, mapped, (long)VertexBufferSize, (long)VertexBufferSize);
            }

            Device.Unmap(m_vertexBuffer);
        }
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using BlitSample app = new BlitSample();
        return app.Run(args);
    }
}
