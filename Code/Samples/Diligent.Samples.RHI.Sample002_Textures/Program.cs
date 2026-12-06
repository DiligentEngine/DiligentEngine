using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample002_Textures;

/// A textured quad: a checkerboard sampled through a bind group.
///
/// What Sample001 adds up to plus the binding model, which is the part every later sample builds
/// on.
internal sealed class TextureSample : SampleApp
{
    private const uint TextureWidth = 64;
    private const uint TextureHeight = 64;

    /// Position then texture coordinate, one vertex per row.
    private static readonly float[] VertexData =
    [
        -0.5f, 0.5f, 0.0f, 0.0f, 0.0f,
        0.5f, 0.5f, 0.0f, 1.0f, 0.0f,
        0.5f, -0.5f, 0.0f, 1.0f, 1.0f,
        -0.5f, -0.5f, 0.0f, 0.0f, 1.0f,
    ];

    private static readonly ushort[] IndexData = [0, 1, 2, 0, 2, 3];

    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private BufferHandle m_indexBuffer = BufferHandle.Invalid;
    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private TextureHandle m_texture = TextureHandle.Invalid;
    private TextureViewHandle m_textureView = TextureViewHandle.Invalid;
    private SamplerHandle m_sampler = SamplerHandle.Invalid;
    private BindGroupLayoutHandle m_bindGroupLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupHandle m_bindGroup = BindGroupHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample002 - Textures";

    protected override Result OnInit()
    {
        if (!LoadShader("Sample002_Textures/Shader.hlsl", Shaders.ShaderStage.Vertex, "VSMain",
            "QuadVS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample002_Textures/Shader.hlsl", Shaders.ShaderStage.Fragment, "PSMain",
            "QuadPS").TryGetValue(out ShaderModuleHandle pixelShader))
        {
            return ErrorCode.Unknown;
        }

        m_pixelShader = pixelShader;

        if (!CreateGeometry().IsOk || !CreateTexture().IsOk || !CreateBindings().IsOk
            || !CreatePipeline().IsOk)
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
            ClearValue = new ClearColor(0.2f, 0.2f, 0.25f, 1.0f),
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;
        pass.SetPipeline(m_pipeline);
        pass.SetBindGroup(0, m_bindGroup);
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);
        pass.SetVertexBuffer(0, m_vertexBuffer, 0);
        pass.SetIndexBuffer(m_indexBuffer, IndexFormat.UInt16, 0);
        pass.DrawIndexed(6);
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

        if (m_pipeline.IsValid)
        {
            Device!.DestroyRenderPipeline(ref m_pipeline);
        }

        if (m_pipelineLayout.IsValid)
        {
            Device!.DestroyPipelineLayout(ref m_pipelineLayout);
        }

        if (m_bindGroup.IsValid)
        {
            Device!.DestroyBindGroup(ref m_bindGroup);
        }

        if (m_bindGroupLayout.IsValid)
        {
            Device!.DestroyBindGroupLayout(ref m_bindGroupLayout);
        }

        if (m_sampler.IsValid)
        {
            Device!.DestroySampler(ref m_sampler);
        }

        if (m_textureView.IsValid)
        {
            Device!.DestroyTextureView(ref m_textureView);
        }

        if (m_texture.IsValid)
        {
            Device!.DestroyTexture(ref m_texture);
        }

        if (m_pixelShader.IsValid)
        {
            Device!.DestroyShaderModule(ref m_pixelShader);
        }

        if (m_vertexShader.IsValid)
        {
            Device!.DestroyShaderModule(ref m_vertexShader);
        }

        if (m_indexBuffer.IsValid)
        {
            Device!.DestroyBuffer(ref m_indexBuffer);
        }

        if (m_vertexBuffer.IsValid)
        {
            Device!.DestroyBuffer(ref m_vertexBuffer);
        }
    }

    private Result CreateGeometry()
    {
        BufferDesc vertexDesc = new BufferDesc
        {
            Size = (ulong)(sizeof(float) * VertexData.Length),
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
            Size = (ulong)(sizeof(ushort) * IndexData.Length),
            Usage = BufferUsage.Index | BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuOnly,
        };

        if (!Device.CreateBuffer(indexDesc).TryGetValue(out BufferHandle indexBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_indexBuffer = indexBuffer;
        return Result.Ok;
    }

    private Result CreateTexture()
    {
        TextureDesc desc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = TextureWidth,
            Height = TextureHeight,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
        };

        if (!Device!.CreateTexture(desc).TryGetValue(out TextureHandle texture))
        {
            return ErrorCode.Unknown;
        }

        m_texture = texture;

        // Eight pixel squares, so nearest filtering shows crisp edges and a wrong sampler or a
        // wrong stride is obvious rather than subtle.
        byte[] pixels = new byte[TextureWidth * TextureHeight * 4];
        for (uint y = 0; y < TextureHeight; y++)
        {
            for (uint x = 0; x < TextureWidth; x++)
            {
                bool light = (((x / 8) + (y / 8)) % 2) == 0;
                uint at = ((y * TextureWidth) + x) * 4;
                pixels[at + 0] = light ? (byte)255 : (byte)50;
                pixels[at + 1] = light ? (byte)255 : (byte)50;
                pixels[at + 2] = light ? (byte)255 : (byte)200;
                pixels[at + 3] = 255;
            }
        }

        // One batch for everything, which is what it is for: three writes and one submission
        // rather than three.
        if (!GraphicsQueue!.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return ErrorCode.Unknown;
        }

        batch!.WriteBuffer(m_vertexBuffer, 0, MemoryMarshal.AsBytes<float>(VertexData));
        batch.WriteBuffer(m_indexBuffer, 0, MemoryMarshal.AsBytes<ushort>(IndexData));

        TextureDataLayout layout = new TextureDataLayout
        {
            BytesPerRow = TextureWidth * 4,
            RowsPerImage = TextureHeight,
        };

        batch.WriteTexture(m_texture, pixels, layout,
            new Extent3D(TextureWidth, TextureHeight, 1));
        _ = batch.Submit();
        GraphicsQueue.DestroyTransferBatch(ref batch);

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            MipLevelCount = 1,
            ArrayLayerCount = 1,
        };

        if (!Device.CreateTextureView(m_texture, viewDesc)
            .TryGetValue(out TextureViewHandle view))
        {
            return ErrorCode.Unknown;
        }

        m_textureView = view;

        SamplerDesc samplerDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Nearest,
            MagFilter = FilterMode.Nearest,
        };

        if (!Device.CreateSampler(samplerDesc).TryGetValue(out SamplerHandle sampler))
        {
            return ErrorCode.Unknown;
        }

        m_sampler = sampler;
        return Result.Ok;
    }

    private Result CreateBindings()
    {
        // A texture and a sampler both at binding zero: they are different HLSL register classes,
        // t0 and s0, which the backend's shifts push apart.
        BindGroupLayoutEntry[] layoutEntries =
        [
            BindGroupLayoutEntry.SampledTexture(0, ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, ShaderStage.Fragment),
        ];

        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc { Entries = layoutEntries };
        if (!Device!.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle bindGroupLayout))
        {
            return ErrorCode.Unknown;
        }

        m_bindGroupLayout = bindGroupLayout;

        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(m_textureView),
            BindGroupEntry.SamplerEntry(m_sampler),
        ];

        BindGroupDesc groupDesc = new BindGroupDesc
        {
            Layout = m_bindGroupLayout,
            Entries = entries,
        };

        if (!Device.CreateBindGroup(groupDesc).TryGetValue(out BindGroupHandle bindGroup))
        {
            return ErrorCode.Unknown;
        }

        m_bindGroup = bindGroup;
        return Result.Ok;
    }

    private Result CreatePipeline()
    {
        BindGroupLayoutHandle[] layouts = [m_bindGroupLayout];
        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
        };

        if (!Device!.CreatePipelineLayout(pipelineLayoutDesc)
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
                Format = VertexFormat.Float32x2, Offset = 12, ShaderLocation = 1,
            },
        ];

        VertexBufferLayout vertexLayout = new VertexBufferLayout
        {
            Stride = 20,
            Attributes = attributes,
        };

        ColorTargetState colorTarget = new ColorTargetState
        {
            Format = SwapChain!.Format,
            WriteMask = ColorWriteMask.All,
        };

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
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using TextureSample app = new TextureSample();
        return app.Run(args);
    }
}
