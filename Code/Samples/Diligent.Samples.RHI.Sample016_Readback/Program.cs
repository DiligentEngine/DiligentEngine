using System;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample016_Readback;

/// Rendering to a small offscreen texture, copying it back, and printing the pixels.
///
/// The readback is what makes rendering VERIFIABLE from the CPU: a screenshot, a test that checks
/// what was drawn, or a tool that samples the frame all work this way.
internal sealed unsafe class ReadbackSample : SampleApp
{
    /// Small enough that every pixel can be counted, which is the point.
    private const uint TextureSize = 16;

    /// Rows in a copy destination are aligned, to 256 bytes for DX12 compatibility, so the stride
    /// is NOT simply the width in bytes.
    private const uint RowAlignment = 256;
    private const float ReportInterval = 3.0f;

    /// A triangle covering the upper left half of clip space, so the readback has a distinct
    /// filled and empty region rather than a uniform image.
    private static readonly float[] Vertices =
    [
        0.0f, 1.0f, 0.0f, 1.0f, 0.0f, 0.0f, 1.0f,
        1.0f, -1.0f, 0.0f, 0.0f, 1.0f, 0.0f, 1.0f,
        -1.0f, -1.0f, 0.0f, 0.0f, 0.0f, 1.0f, 1.0f,
    ];

    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_offscreenPipeline = RenderPipelineHandle.Invalid;
    private RenderPipelineHandle m_swapChainPipeline = RenderPipelineHandle.Invalid;
    private TextureHandle m_offscreenTexture = TextureHandle.Invalid;
    private TextureViewHandle m_offscreenView = TextureViewHandle.Invalid;
    private BufferHandle m_readbackBuffer = BufferHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;
    private bool m_hasReadback;
    private float m_lastReportTime;

    protected override string Title => "Sample016 - GPU Readback";

    private static uint BytesPerRow =>
        (((TextureSize * 4) + RowAlignment - 1) / RowAlignment) * RowAlignment;

    protected override Result OnInit()
    {
        if (!LoadShader("Sample016_Readback/Shader.hlsl", Shaders.ShaderStage.Vertex, "VSMain",
            "VS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample016_Readback/Shader.hlsl", Shaders.ShaderStage.Fragment, "PSMain",
            "PS").TryGetValue(out ShaderModuleHandle pixelShader))
        {
            return ErrorCode.Unknown;
        }

        m_pixelShader = pixelShader;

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

        if (!GraphicsQueue!.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return ErrorCode.Unknown;
        }

        batch!.WriteBuffer(m_vertexBuffer, 0, MemoryMarshal.AsBytes<float>(Vertices));
        _ = batch.Submit();
        GraphicsQueue.DestroyTransferBatch(ref batch);

        if (!Device.CreatePipelineLayout(new PipelineLayoutDesc())
            .TryGetValue(out PipelineLayoutHandle pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        m_pipelineLayout = pipelineLayout;

        if (!CreateOffscreenTarget().IsOk || !CreatePipelines().IsOk)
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

        // Read AFTER the wait: the copy has to have completed for the buffer to hold anything.
        if (m_hasReadback && (TotalTime - m_lastReportTime >= ReportInterval))
        {
            ReadbackPixels();
            m_lastReportTime = TotalTime;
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

        RecordOffscreenPass(encoder!);
        RecordSwapChainPass(encoder);

        encoder.TransitionTexture(SwapChain.CurrentTexture, ResourceState.RenderTarget,
            ResourceState.Present);

        ICommandBuffer commandBuffer = encoder.Finish()!;
        m_fenceValue++;
        ICommandBuffer[] buffers = [commandBuffer];
        GraphicsQueue!.SubmitFrame(buffers, SwapChain, m_fence!, m_fenceValue);
        _ = SwapChain.Present(GraphicsQueue);
        m_pool.DestroyEncoder(ref encoder);
        m_hasReadback = true;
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

        if (m_readbackBuffer.IsValid)
        {
            Device!.DestroyBuffer(ref m_readbackBuffer);
        }

        if (m_offscreenView.IsValid)
        {
            Device!.DestroyTextureView(ref m_offscreenView);
        }

        if (m_offscreenTexture.IsValid)
        {
            Device!.DestroyTexture(ref m_offscreenTexture);
        }

        if (m_swapChainPipeline.IsValid)
        {
            Device!.DestroyRenderPipeline(ref m_swapChainPipeline);
        }

        if (m_offscreenPipeline.IsValid)
        {
            Device!.DestroyRenderPipeline(ref m_offscreenPipeline);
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
        TextureDesc desc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = TextureSize,
            Height = TextureSize,
            MipLevelCount = 1,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
        };

        if (!Device!.CreateTexture(desc).TryGetValue(out TextureHandle texture))
        {
            return ErrorCode.Unknown;
        }

        m_offscreenTexture = texture;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            MipLevelCount = 1,
            ArrayLayerCount = 1,
        };

        if (!Device.CreateTextureView(m_offscreenTexture, viewDesc)
            .TryGetValue(out TextureViewHandle view))
        {
            return ErrorCode.Unknown;
        }

        m_offscreenView = view;

        // Sized by the ALIGNED stride, which is larger than the image itself.
        BufferDesc readbackDesc = new BufferDesc
        {
            Size = (ulong)BytesPerRow * TextureSize,
            Usage = BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuToCpu,
        };

        if (!Device.CreateBuffer(readbackDesc).TryGetValue(out BufferHandle readback))
        {
            return ErrorCode.Unknown;
        }

        m_readbackBuffer = readback;
        return Result.Ok;
    }

    /// Two pipelines from one pair of shaders.
    ///
    /// The offscreen target and the swap chain have different FORMATS, and a pipeline is built
    /// against a specific one, so the same shaders need two.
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

        RenderPipelineDesc desc = new RenderPipelineDesc();
        desc.Layout = m_pipelineLayout;
        desc.Vertex.Shader = new ProgrammableStage(m_vertexShader, "VSMain", ShaderStage.Vertex);
        desc.Vertex.Buffers = buffers;

        ColorTargetState[] offscreenTargets =
            [new ColorTargetState { Format = TextureFormat.RGBA8Unorm }];
        desc.Fragment = new FragmentState
        {
            Shader = new ProgrammableStage(m_pixelShader, "PSMain", ShaderStage.Fragment),
            Targets = offscreenTargets,
        };

        if (!Device!.CreateRenderPipeline(desc)
            .TryGetValue(out RenderPipelineHandle offscreenPipeline))
        {
            return ErrorCode.Unknown;
        }

        m_offscreenPipeline = offscreenPipeline;

        ColorTargetState[] swapChainTargets =
            [new ColorTargetState { Format = SwapChain!.Format }];
        desc.Fragment = new FragmentState
        {
            Shader = new ProgrammableStage(m_pixelShader, "PSMain", ShaderStage.Fragment),
            Targets = swapChainTargets,
        };

        if (!Device.CreateRenderPipeline(desc)
            .TryGetValue(out RenderPipelineHandle swapChainPipeline))
        {
            return ErrorCode.Unknown;
        }

        m_swapChainPipeline = swapChainPipeline;
        return Result.Ok;
    }

    private void RecordOffscreenPass(ICommandEncoder encoder)
    {
        encoder.TransitionTexture(m_offscreenTexture, ResourceState.Undefined,
            ResourceState.RenderTarget);

        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = m_offscreenView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,

            // Cleared to BLACK, so counting non-black pixels counts what the triangle covered.
            ClearValue = new ClearColor(0.0f, 0.0f, 0.0f, 1.0f),
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;
        pass.SetPipeline(m_offscreenPipeline);
        pass.SetViewport(0, 0, TextureSize, TextureSize, 0, 1);
        pass.SetScissor(0, 0, TextureSize, TextureSize);
        pass.SetVertexBuffer(0, m_vertexBuffer, 0);
        pass.Draw(3);
        pass.End();

        encoder.TransitionTexture(m_offscreenTexture, ResourceState.RenderTarget,
            ResourceState.CopySrc);

        BufferTextureCopyRegion region = new BufferTextureCopyRegion
        {
            BufferOffset = 0,
            BytesPerRow = BytesPerRow,
            RowsPerImage = TextureSize,
            TextureExtent = new Extent3D(TextureSize, TextureSize, 1),
        };

        encoder.CopyTextureToBuffer(m_offscreenTexture, m_readbackBuffer, region);
    }

    /// The same triangle again, at window size, so there is something on screen while the readback
    /// runs.
    private void RecordSwapChainPass(ICommandEncoder encoder)
    {
        encoder.TransitionTexture(SwapChain!.CurrentTexture, ResourceState.Undefined,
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
        pass.SetPipeline(m_swapChainPipeline);
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);
        pass.SetVertexBuffer(0, m_vertexBuffer, 0);
        pass.Draw(3);
        pass.End();
    }

    /// Prints the corners, the centre, and how much of the image the triangle covered.
    private void ReadbackPixels()
    {
        byte* mapped = (byte*)Device!.Map(m_readbackBuffer);
        if (mapped == null)
        {
            return;
        }

        try
        {
            uint stride = BytesPerRow;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"=== Readback: {TextureSize}x{TextureSize} RGBA8 texture ==="));

            void PrintPixel(uint x, uint y, string label)
            {
                // Indexed by the ALIGNED stride, not the width: a reader using the width would
                // drift a little further into the wrong row with every line.
                uint at = (y * stride) + (x * 4);
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"  {label} ({x},{y}): R={mapped[at]} G={mapped[at + 1]} B={mapped[at + 2]} A={mapped[at + 3]}"));
            }

            PrintPixel(0, 0, "Top-left");
            PrintPixel(TextureSize - 1, 0, "Top-right");
            PrintPixel(TextureSize / 2, TextureSize / 2, "Center");
            PrintPixel(0, TextureSize - 1, "Bottom-left");
            PrintPixel(TextureSize - 1, TextureSize - 1, "Bottom-right");

            int nonBlack = 0;
            for (uint y = 0; y < TextureSize; y++)
            {
                for (uint x = 0; x < TextureSize; x++)
                {
                    uint at = (y * stride) + (x * 4);
                    if ((mapped[at] > 0) || (mapped[at + 1] > 0) || (mapped[at + 2] > 0))
                    {
                        nonBlack++;
                    }
                }
            }

            uint total = TextureSize * TextureSize;
            float percent = 100.0f * nonBlack / total;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Non-black pixels: {nonBlack} / {total} ({percent:0}%)"));
        }
        finally
        {
            Device.Unmap(m_readbackBuffer);
        }
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using ReadbackSample app = new ReadbackSample();
        return app.Run(args);
    }
}
