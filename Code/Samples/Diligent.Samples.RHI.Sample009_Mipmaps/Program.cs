using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample009_Mipmaps;

/// A checkerboard floor receding into the distance, sampled through a full mip chain.
///
/// A receding plane is the case mipmaps exist for: without them the distant end aliases into
/// noise. The chain is GENERATED on the GPU rather than uploaded, which is the part being
/// exercised.
internal sealed unsafe class MipmapSample : SampleApp
{
    private const uint TextureWidth = 256;
    private const uint TextureHeight = 256;

    /// 256 halves down to 1 in nine levels.
    private const uint MipCount = 9;

    /// A floor plane, position then texture coordinate. The far edge runs to z = -20 with texture
    /// coordinates up to 10, so the checker crowds into a few pixels there.
    private static readonly float[] Vertices =
    [
        -4.0f, 0.0f, 0.0f, 0.0f, 0.0f,
        4.0f, 0.0f, 0.0f, 8.0f, 0.0f,
        4.0f, 0.0f, -20.0f, 8.0f, 10.0f,
        -4.0f, 0.0f, -20.0f, 0.0f, 10.0f,
    ];

    private static readonly ushort[] Indices = [0, 1, 2, 0, 2, 3];

    private readonly DepthBuffer m_depthBuffer = new DepthBuffer();

    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private BufferHandle m_indexBuffer = BufferHandle.Invalid;
    private BufferHandle m_uniformBuffer = BufferHandle.Invalid;
    private void* m_uniformMapped;
    private TextureHandle m_texture = TextureHandle.Invalid;
    private TextureViewHandle m_textureView = TextureViewHandle.Invalid;
    private SamplerHandle m_sampler = SamplerHandle.Invalid;
    private BindGroupLayoutHandle m_textureLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupLayoutHandle m_uniformLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupHandle m_textureBindGroup = BindGroupHandle.Invalid;
    private BindGroupHandle m_uniformBindGroup = BindGroupHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample009 - Mipmaps";

    protected override void OnResize(uint width, uint height) =>
        _ = m_depthBuffer.Recreate(Device!, width, height);

    protected override Result OnInit()
    {
        if (!LoadShader("Sample009_Mipmaps/Shader.hlsl", Shaders.ShaderStage.Vertex, "VSMain",
            "VS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample009_Mipmaps/Shader.hlsl", Shaders.ShaderStage.Fragment, "PSMain",
            "PS").TryGetValue(out ShaderModuleHandle pixelShader))
        {
            return ErrorCode.Unknown;
        }

        m_pixelShader = pixelShader;

        if (!CreateBuffers().IsOk || !CreateTexture().IsOk || !CreateBindings().IsOk)
        {
            return ErrorCode.Unknown;
        }

        _ = m_depthBuffer.Recreate(Device!, Width, Height);

        if (!CreatePipeline().IsOk)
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

        float aspect = (float)Width / Height;

        // Low and looking down the plane, which is what makes the far end recede sharply enough
        // for the mip levels to matter.
        Float4x4 view = Float4x4.LookAtRH(new Float3(0, 2, 2), new Float3(0, 0, -5),
            new Float3(0, 1, 0));
        Float4x4 projection = Float4x4.PerspectiveFovRH(Core.Math.DegreesToRadians(60.0f),
            aspect, 0.1f, 100.0f);
        Float4x4 mvp = view * projection;
        Buffer.MemoryCopy(&mvp, m_uniformMapped, 64, 64);

        m_pool!.Reset();
        if (!m_pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
        {
            return;
        }

        encoder!.TransitionTexture(SwapChain.CurrentTexture, ResourceState.Undefined,
            ResourceState.RenderTarget);
        encoder.TransitionTexture(m_depthBuffer.Texture, ResourceState.Undefined,
            ResourceState.DepthStencilWrite);

        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = SwapChain.CurrentTextureView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = new ClearColor(0.1f, 0.1f, 0.15f, 1.0f),
        };

        DepthStencilAttachment depthAttachment = new DepthStencilAttachment
        {
            View = m_depthBuffer.View,
            DepthLoadOp = LoadOp.Clear,
            DepthStoreOp = StoreOp.Store,
            DepthClearValue = Depth.ClearValue,
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);
        passDesc.DepthStencilAttachment = depthAttachment;

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;
        pass.SetPipeline(m_pipeline);
        pass.SetBindGroup(0, m_textureBindGroup);
        pass.SetBindGroup(1, m_uniformBindGroup);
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
        m_depthBuffer.Destroy(Device!);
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

        if (m_uniformBindGroup.IsValid)
        {
            Device!.DestroyBindGroup(ref m_uniformBindGroup);
        }

        if (m_textureBindGroup.IsValid)
        {
            Device!.DestroyBindGroup(ref m_textureBindGroup);
        }

        if (m_uniformLayout.IsValid)
        {
            Device!.DestroyBindGroupLayout(ref m_uniformLayout);
        }

        if (m_textureLayout.IsValid)
        {
            Device!.DestroyBindGroupLayout(ref m_textureLayout);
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

        if (m_uniformBuffer.IsValid)
        {
            Device!.DestroyBuffer(ref m_uniformBuffer);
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

        BufferDesc uniformDesc = new BufferDesc
        {
            Size = 64,
            Usage = BufferUsage.Uniform,
            Memory = MemoryLocation.CpuToGpu,
        };

        if (!Device.CreateBuffer(uniformDesc).TryGetValue(out BufferHandle uniformBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_uniformBuffer = uniformBuffer;
        m_uniformMapped = Device.Map(m_uniformBuffer);
        return Result.Ok;
    }

    private Result CreateTexture()
    {
        // CopySrc AND CopyDst: generating the chain blits each level from the one above, so every
        // level is both a source and a destination in turn.
        TextureDesc desc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = TextureWidth,
            Height = TextureHeight,
            MipLevelCount = MipCount,
            Usage = TextureUsage.Sampled | TextureUsage.CopySrc | TextureUsage.CopyDst
                | TextureUsage.RenderTarget,
        };

        if (!Device!.CreateTexture(desc).TryGetValue(out TextureHandle texture))
        {
            return ErrorCode.Unknown;
        }

        m_texture = texture;

        byte[] pixels = new byte[TextureWidth * TextureHeight * 4];
        for (uint y = 0; y < TextureHeight; y++)
        {
            for (uint x = 0; x < TextureWidth; x++)
            {
                bool light = (((x / 16) + (y / 16)) % 2) == 0;
                uint at = ((y * TextureWidth) + x) * 4;
                pixels[at + 0] = light ? (byte)255 : (byte)30;
                pixels[at + 1] = light ? (byte)255 : (byte)30;
                pixels[at + 2] = light ? (byte)255 : (byte)200;
                pixels[at + 3] = 255;
            }
        }

        if (!GraphicsQueue!.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return ErrorCode.Unknown;
        }

        batch!.WriteBuffer(m_vertexBuffer, 0, MemoryMarshal.AsBytes<float>(Vertices));
        batch.WriteBuffer(m_indexBuffer, 0, MemoryMarshal.AsBytes<ushort>(Indices));

        TextureDataLayout layout = new TextureDataLayout
        {
            BytesPerRow = TextureWidth * 4,
            RowsPerImage = TextureHeight,
        };

        // Only the BASE level is uploaded; the rest are derived from it below.
        batch.WriteTexture(m_texture, pixels, layout,
            new Extent3D(TextureWidth, TextureHeight, 1));
        _ = batch.Submit();
        GraphicsQueue.DestroyTransferBatch(ref batch);

        if (!GenerateMipChain().IsOk)
        {
            return ErrorCode.Unknown;
        }

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,

            // The view spans EVERY level, or the sampler has nothing to drop to.
            MipLevelCount = MipCount,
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
            MinFilter = FilterMode.Linear,
            MagFilter = FilterMode.Linear,

            // Linear BETWEEN levels as well as within them, so the transition does not band.
            MipmapFilter = MipmapFilterMode.Linear,
            MaxLod = MipCount,
        };

        if (!Device.CreateSampler(samplerDesc).TryGetValue(out SamplerHandle sampler))
        {
            return ErrorCode.Unknown;
        }

        m_sampler = sampler;
        return Result.Ok;
    }

    /// Builds the chain on the GPU and leaves every level readable by a shader.
    ///
    /// Its own throwaway pool and a blocking wait, because this happens once at startup and the
    /// frame loop's pool has not been created yet.
    private Result GenerateMipChain()
    {
        if (!Device!.CreateCommandPool(QueueType.Graphics).TryGetValue(out ICommandPool? pool))
        {
            return ErrorCode.Unknown;
        }

        try
        {
            if (!pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
            {
                return ErrorCode.Unknown;
            }

            encoder!.GenerateMipmaps(m_texture);

            // Generating leaves EVERY level as a copy source, which is not something a shader can
            // sample, so all of them are transitioned together.
            TextureBarrier barrier = new TextureBarrier
            {
                Texture = m_texture,
                OldState = ResourceState.CopySrc,
                NewState = ResourceState.ShaderRead,
                BaseMipLevel = 0,
                MipLevelCount = MipCount,
                BaseArrayLayer = 0,
                ArrayLayerCount = 1,
            };

            BarrierGroup group = new BarrierGroup();
            TextureBarrier[] barriers = [barrier];
            group.TextureBarriers = barriers;
            encoder.Barrier(group);

            ICommandBuffer[] buffers = [encoder.Finish()!];
            GraphicsQueue!.Submit(buffers);
            GraphicsQueue.WaitIdle();
            pool.DestroyEncoder(ref encoder);
            return Result.Ok;
        }
        finally
        {
            Device.DestroyCommandPool(ref pool);
        }
    }

    private Result CreateBindings()
    {
        BindGroupLayoutEntry[] textureEntries =
        [
            BindGroupLayoutEntry.SampledTexture(0, ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, ShaderStage.Fragment),
        ];

        BindGroupLayoutDesc textureLayoutDesc =
            new BindGroupLayoutDesc { Entries = textureEntries };
        if (!Device!.CreateBindGroupLayout(textureLayoutDesc)
            .TryGetValue(out BindGroupLayoutHandle textureLayout))
        {
            return ErrorCode.Unknown;
        }

        m_textureLayout = textureLayout;

        BindGroupEntry[] textureBindings =
        [
            BindGroupEntry.TextureEntry(m_textureView),
            BindGroupEntry.SamplerEntry(m_sampler),
        ];

        BindGroupDesc textureGroupDesc = new BindGroupDesc
        {
            Layout = m_textureLayout,
            Entries = textureBindings,
        };

        if (!Device.CreateBindGroup(textureGroupDesc)
            .TryGetValue(out BindGroupHandle textureBindGroup))
        {
            return ErrorCode.Unknown;
        }

        m_textureBindGroup = textureBindGroup;

        BindGroupLayoutEntry[] uniformEntries =
            [BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Vertex)];
        BindGroupLayoutDesc uniformLayoutDesc =
            new BindGroupLayoutDesc { Entries = uniformEntries };
        if (!Device.CreateBindGroupLayout(uniformLayoutDesc)
            .TryGetValue(out BindGroupLayoutHandle uniformLayout))
        {
            return ErrorCode.Unknown;
        }

        m_uniformLayout = uniformLayout;

        BindGroupEntry[] uniformBindings =
            [BindGroupEntry.BufferEntry(m_uniformBuffer, 0, 64)];
        BindGroupDesc uniformGroupDesc = new BindGroupDesc
        {
            Layout = m_uniformLayout,
            Entries = uniformBindings,
        };

        if (!Device.CreateBindGroup(uniformGroupDesc)
            .TryGetValue(out BindGroupHandle uniformBindGroup))
        {
            return ErrorCode.Unknown;
        }

        m_uniformBindGroup = uniformBindGroup;
        return Result.Ok;
    }

    private Result CreatePipeline()
    {
        BindGroupLayoutHandle[] layouts = [m_textureLayout, m_uniformLayout];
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
        desc.DepthStencil = new DepthStencilState
        {
            Format = TextureFormat.Depth24PlusStencil8,
            DepthCompare = Depth.Nearer,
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
        using MipmapSample app = new MipmapSample();
        return app.Run(args);
    }
}
