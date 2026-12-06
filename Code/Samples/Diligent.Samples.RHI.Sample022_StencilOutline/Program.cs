using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample022_StencilOutline;

/// What the vertex shader is handed each draw.
[StructLayout(LayoutKind.Sequential)]
internal struct PushData
{
    public float Scale;
    public float AspectRatio;
    public float Time;
    public float Padding;
}

/// An outlined hexagon, drawn with the stencil buffer.
///
/// The classic two pass trick: draw the shape and stamp the stencil where it covered, then draw it
/// slightly LARGER and let it through only where the stencil was NOT stamped. What remains is a
/// ring exactly the width of the difference.
///
/// The same geometry and the same shaders both times; only the pipeline's stencil state and one
/// push constant differ.
internal sealed unsafe class StencilOutlineSample : SampleApp
{
    /// The value stamped into the stencil by the first pass and tested against by the second.
    private const uint StencilReference = 1;

    /// A hexagon as a fan: the centre, then six corners. Position then RGBA.
    private static readonly float[] Vertices =
    [
        0.00f, 0.00f, 0.5f, 0.9f, 0.9f, 0.9f, 1.0f,
        0.60f, 0.00f, 0.5f, 0.3f, 0.6f, 1.0f, 1.0f,
        0.30f, 0.52f, 0.5f, 0.3f, 1.0f, 0.6f, 1.0f,
        -0.30f, 0.52f, 0.5f, 1.0f, 1.0f, 0.3f, 1.0f,
        -0.60f, 0.00f, 0.5f, 1.0f, 0.6f, 0.3f, 1.0f,
        -0.30f, -0.52f, 0.5f, 1.0f, 0.3f, 0.6f, 1.0f,
        0.30f, -0.52f, 0.5f, 0.6f, 0.3f, 1.0f, 1.0f,
    ];

    private static readonly ushort[] Indices =
    [
        0, 1, 2, 0, 2, 3, 0, 3, 4,
        0, 4, 5, 0, 5, 6, 0, 6, 1,
    ];

    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private BufferHandle m_indexBuffer = BufferHandle.Invalid;
    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_stencilWritePipeline = RenderPipelineHandle.Invalid;
    private RenderPipelineHandle m_stencilTestPipeline = RenderPipelineHandle.Invalid;
    private TextureHandle m_depthStencilTexture = TextureHandle.Invalid;
    private TextureViewHandle m_depthStencilView = TextureViewHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample022 - Stencil Outline";

    protected override void OnResize(uint width, uint height) =>
        RecreateDepthStencil(width, height);

    protected override Result OnInit()
    {
        if (!LoadShader("Sample022_StencilOutline/Shader.hlsl", Shaders.ShaderStage.Vertex,
            "VSMain", "StencilVS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample022_StencilOutline/Shader.hlsl", Shaders.ShaderStage.Fragment,
            "PSMain", "StencilPS").TryGetValue(out ShaderModuleHandle pixelShader))
        {
            return ErrorCode.Unknown;
        }

        m_pixelShader = pixelShader;

        if (!CreateBuffers().IsOk)
        {
            return ErrorCode.Unknown;
        }

        PushConstantRange[] pushConstants =
        [
            new PushConstantRange
            {
                Stages = ShaderStage.Vertex, Offset = 0, Size = (uint)sizeof(PushData),
            },
        ];

        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
        {
            PushConstantRanges = pushConstants,
        };

        if (!Device!.CreatePipelineLayout(pipelineLayoutDesc)
            .TryGetValue(out PipelineLayoutHandle pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        m_pipelineLayout = pipelineLayout;

        RecreateDepthStencil(Width, Height);

        if (!CreatePipelines().IsOk)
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
        encoder.TransitionTexture(m_depthStencilTexture, ResourceState.Undefined,
            ResourceState.DepthStencilWrite);

        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = SwapChain.CurrentTextureView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = new ClearColor(0.08f, 0.08f, 0.12f, 1.0f),
        };

        DepthStencilAttachment depthAttachment = new DepthStencilAttachment
        {
            View = m_depthStencilView,
            DepthLoadOp = LoadOp.Clear,
            DepthStoreOp = StoreOp.Store,
            DepthClearValue = Depth.ClearValue,
            StencilLoadOp = LoadOp.Clear,
            StencilStoreOp = StoreOp.Store,

            // Cleared to ZERO, which is what makes "not equal to one" mean "not covered".
            StencilClearValue = 0,
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);
        passDesc.DepthStencilAttachment = depthAttachment;

        float aspect = (float)Width / Height;
        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);
        pass.SetVertexBuffer(0, m_vertexBuffer, 0);
        pass.SetIndexBuffer(m_indexBuffer, IndexFormat.UInt16, 0);

        // One: the hexagon at its own size, stamping the stencil.
        pass.SetPipeline(m_stencilWritePipeline);
        pass.SetStencilReference(StencilReference);
        PushData inner = new PushData
        {
            Scale = 1.0f,
            AspectRatio = aspect,
            Time = TotalTime,
        };

        pass.SetPushConstants(ShaderStage.Vertex, 0, (uint)sizeof(PushData), &inner);
        pass.DrawIndexed(18);

        // Two: the same hexagon FIFTEEN PERCENT larger, kept only outside the stamp. The
        // reference is the same, since it is what the test compares against.
        pass.SetPipeline(m_stencilTestPipeline);
        pass.SetStencilReference(StencilReference);
        PushData outer = new PushData
        {
            Scale = 1.15f,
            AspectRatio = aspect,
            Time = TotalTime,
        };

        pass.SetPushConstants(ShaderStage.Vertex, 0, (uint)sizeof(PushData), &outer);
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

        if (m_stencilTestPipeline.IsValid)
        {
            Device!.DestroyRenderPipeline(ref m_stencilTestPipeline);
        }

        if (m_stencilWritePipeline.IsValid)
        {
            Device!.DestroyRenderPipeline(ref m_stencilWritePipeline);
        }

        if (m_depthStencilView.IsValid)
        {
            Device!.DestroyTextureView(ref m_depthStencilView);
        }

        if (m_depthStencilTexture.IsValid)
        {
            Device!.DestroyTexture(ref m_depthStencilTexture);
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

    private void RecreateDepthStencil(uint width, uint height)
    {
        if (m_depthStencilView.IsValid)
        {
            Device!.DestroyTextureView(ref m_depthStencilView);
        }

        if (m_depthStencilTexture.IsValid)
        {
            Device!.DestroyTexture(ref m_depthStencilTexture);
        }

        // A format with a STENCIL component, not just depth: the whole sample depends on the
        // eight stencil bits.
        TextureDesc textureDesc = TextureDesc.DepthBuffer(
            TextureFormat.Depth24PlusStencil8, width, height, 1, "StencilDSTex");
        if (!Device!.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
        {
            return;
        }

        m_depthStencilTexture = texture;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.Depth24PlusStencil8,
            Dimension = TextureViewDimension.Texture2D,
            MipLevelCount = 1,
            ArrayLayerCount = 1,
        };

        if (Device.CreateTextureView(m_depthStencilTexture, viewDesc)
            .TryGetValue(out TextureViewHandle view))
        {
            m_depthStencilView = view;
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

        // Pass one: draw everywhere, and REPLACE the stencil with the reference wherever a
        // fragment lands. Depth always passes, since what is being recorded is coverage, not
        // visibility.
        StencilFaceState writeFace = new StencilFaceState
        {
            Compare = CompareFunction.Always,
            FailOp = StencilOperation.Keep,
            DepthFailOp = StencilOperation.Keep,
            PassOp = StencilOperation.Replace,
        };

        DepthStencilState write = new DepthStencilState
        {
            Format = TextureFormat.Depth24PlusStencil8,
            DepthWriteEnabled = true,
            DepthCompare = CompareFunction.Always,
            StencilEnabled = true,
            StencilReadMask = 0xFF,
            StencilWriteMask = 0xFF,
            StencilFront = writeFace,
            StencilBack = writeFace,
        };

        desc.DepthStencil = write;
        if (!Device!.CreateRenderPipeline(desc)
            .TryGetValue(out RenderPipelineHandle writePipeline))
        {
            return ErrorCode.Unknown;
        }

        m_stencilWritePipeline = writePipeline;

        // Pass two: draw only where the stencil is NOT the reference, which is everywhere the
        // first pass did not cover. The write mask is zero, so this pass records nothing and a
        // third pass would see the same stencil.
        StencilFaceState testFace = new StencilFaceState
        {
            Compare = CompareFunction.NotEqual,
            FailOp = StencilOperation.Keep,
            DepthFailOp = StencilOperation.Keep,
            PassOp = StencilOperation.Keep,
        };

        DepthStencilState test = new DepthStencilState
        {
            Format = TextureFormat.Depth24PlusStencil8,
            DepthWriteEnabled = false,
            DepthCompare = CompareFunction.Always,
            StencilEnabled = true,
            StencilReadMask = 0xFF,
            StencilWriteMask = 0x00,
            StencilFront = testFace,
            StencilBack = testFace,
        };

        desc.DepthStencil = test;
        if (!Device.CreateRenderPipeline(desc)
            .TryGetValue(out RenderPipelineHandle testPipeline))
        {
            return ErrorCode.Unknown;
        }

        m_stencilTestPipeline = testPipeline;
        return Result.Ok;
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using StencilOutlineSample app = new StencilOutlineSample();
        return app.Run(args);
    }
}
