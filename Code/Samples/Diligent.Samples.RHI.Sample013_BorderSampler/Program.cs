using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample013_BorderSampler;

/// Three quads sampled with ClampToBorder and three different border colours.
///
/// The quads' texture coordinates run from -0.5 to 1.5, so most of each quad is OUTSIDE the
/// texture and the border colour is what fills it. Side by side, transparent black, opaque black
/// and opaque white make the difference plain.
internal sealed unsafe class BorderSamplerSample : SampleApp
{
    private const uint TextureWidth = 8;
    private const uint TextureHeight = 8;

    /// DX12's constant buffer view alignment, which is the stride between the three slots.
    private const uint UniformStride = 256;

    /// Texture coordinates from -0.5 to 1.5, so the texture occupies the middle half of each quad
    /// and the border fills the rest.
    private static readonly float[] QuadVertices =
    [
        -0.25f, -0.25f, 0.0f, -0.5f, -0.5f,
        0.25f, -0.25f, 0.0f, 1.5f, -0.5f,
        0.25f, 0.25f, 0.0f, 1.5f, 1.5f,
        -0.25f, 0.25f, 0.0f, -0.5f, 1.5f,
    ];

    private static readonly ushort[] QuadIndices = [0, 1, 2, 0, 2, 3];

    private readonly SamplerHandle[] m_samplers =
        [SamplerHandle.Invalid, SamplerHandle.Invalid, SamplerHandle.Invalid];

    private readonly BindGroupHandle[] m_textureBindGroups =
        [BindGroupHandle.Invalid, BindGroupHandle.Invalid, BindGroupHandle.Invalid];

    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private BufferHandle m_indexBuffer = BufferHandle.Invalid;
    private BufferHandle m_uniformBuffer = BufferHandle.Invalid;
    private void* m_uniformMapped;
    private TextureHandle m_texture = TextureHandle.Invalid;
    private TextureViewHandle m_textureView = TextureViewHandle.Invalid;
    private BindGroupLayoutHandle m_textureLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupLayoutHandle m_uniformLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupHandle m_uniformBindGroup = BindGroupHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample013 - Border Sampler";

    protected override DeviceFeatures RequiredFeatures
    {
        get
        {
            DeviceFeatures features = new DeviceFeatures
            {
                BorderSampling = true,
            };
            return features;
        }
    }

    protected override Result OnInit()
    {
        // Checked as well as requested: a backend that ignored the request would otherwise fail
        // later at sampler creation with nothing explaining why.
        if (!Device!.Features.BorderSampling)
        {
            Console.Error.WriteLine("Sample013: this device does not support border sampling");
            return ErrorCode.NotSupported;
        }

        if (!LoadShader("Sample013_BorderSampler/Shader.hlsl", Shaders.ShaderStage.Vertex,
            "VSMain", "VS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample013_BorderSampler/Shader.hlsl", Shaders.ShaderStage.Fragment,
            "PSMain", "PS").TryGetValue(out ShaderModuleHandle pixelShader))
        {
            return ErrorCode.Unknown;
        }

        m_pixelShader = pixelShader;

        if (!CreateBuffers().IsOk || !CreateTexture().IsOk || !CreateSamplersAndBindings().IsOk
            || !CreatePipeline().IsOk)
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
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);
        pass.SetVertexBuffer(0, m_vertexBuffer, 0);
        pass.SetIndexBuffer(m_indexBuffer, IndexFormat.UInt16, 0);

        // The SAME geometry three times: only the sampler and the position offset change.
        for (int i = 0; i < 3; i++)
        {
            pass.SetBindGroup(0, m_textureBindGroups[i]);
            uint dynamicOffset = (uint)i * UniformStride;
            pass.SetBindGroup(1, m_uniformBindGroup, new ReadOnlySpan<uint>(&dynamicOffset, 1));
            pass.DrawIndexed(6);
        }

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

        if (m_uniformBindGroup.IsValid)
        {
            Device!.DestroyBindGroup(ref m_uniformBindGroup);
        }

        for (int i = 0; i < 3; i++)
        {
            if (m_textureBindGroups[i].IsValid)
            {
                Device!.DestroyBindGroup(ref m_textureBindGroups[i]);
            }

            if (m_samplers[i].IsValid)
            {
                Device!.DestroySampler(ref m_samplers[i]);
            }
        }

        if (m_uniformLayout.IsValid)
        {
            Device!.DestroyBindGroupLayout(ref m_uniformLayout);
        }

        if (m_textureLayout.IsValid)
        {
            Device!.DestroyBindGroupLayout(ref m_textureLayout);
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
            Size = (ulong)(sizeof(float) * QuadVertices.Length),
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
            Size = (ulong)(sizeof(ushort) * QuadIndices.Length),
            Usage = BufferUsage.Index | BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuOnly,
        };

        if (!Device.CreateBuffer(indexDesc).TryGetValue(out BufferHandle indexBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_indexBuffer = indexBuffer;

        // Three slots, one per quad, written ONCE: the offsets never change, so only the dynamic
        // offset differs between the three draws.
        BufferDesc uniformDesc = new BufferDesc
        {
            Size = 3 * UniformStride,
            Usage = BufferUsage.Uniform,
            Memory = MemoryLocation.CpuToGpu,
        };

        if (!Device.CreateBuffer(uniformDesc).TryGetValue(out BufferHandle uniformBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_uniformBuffer = uniformBuffer;
        m_uniformMapped = Device.Map(m_uniformBuffer);

        float[] left = [-0.55f, 0.0f, 0.0f, 0.0f];
        float[] middle = [0.0f, 0.0f, 0.0f, 0.0f];
        float[] right = [0.55f, 0.0f, 0.0f, 0.0f];
        fixed (float* l = left)
        fixed (float* m = middle)
        fixed (float* r = right)
        {
            Buffer.MemoryCopy(l, m_uniformMapped, 16, 16);
            Buffer.MemoryCopy(m, (byte*)m_uniformMapped + UniformStride, 16, 16);
            Buffer.MemoryCopy(r, (byte*)m_uniformMapped + (UniformStride * 2), 16, 16);
        }

        return Result.Ok;
    }

    private Result CreateTexture()
    {
        TextureDesc desc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = TextureWidth,
            Height = TextureHeight,
            MipLevelCount = 1,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
        };

        if (!Device!.CreateTexture(desc).TryGetValue(out TextureHandle texture))
        {
            return ErrorCode.Unknown;
        }

        m_texture = texture;

        // Small and high contrast, so where the texture ends and the border begins is
        // unmistakable.
        byte[] pixels = new byte[TextureWidth * TextureHeight * 4];
        for (uint y = 0; y < TextureHeight; y++)
        {
            for (uint x = 0; x < TextureWidth; x++)
            {
                uint at = ((y * TextureWidth) + x) * 4;
                bool white = ((x + y) % 2) == 0;
                pixels[at + 0] = white ? (byte)255 : (byte)220;
                pixels[at + 1] = white ? (byte)255 : (byte)60;
                pixels[at + 2] = white ? (byte)255 : (byte)60;
                pixels[at + 3] = 255;
            }
        }

        if (!GraphicsQueue!.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return ErrorCode.Unknown;
        }

        batch!.WriteBuffer(m_vertexBuffer, 0, MemoryMarshal.AsBytes<float>(QuadVertices));
        batch.WriteBuffer(m_indexBuffer, 0, MemoryMarshal.AsBytes<ushort>(QuadIndices));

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
        return Result.Ok;
    }

    private Result CreateSamplersAndBindings()
    {
        SamplerBorderColor[] borderColors =
        [
            SamplerBorderColor.TransparentBlack,
            SamplerBorderColor.OpaqueBlack,
            SamplerBorderColor.OpaqueWhite,
        ];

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

        for (int i = 0; i < 3; i++)
        {
            SamplerDesc samplerDesc = new SamplerDesc
            {
                // Nearest, so the border does not blend into the texture and blur exactly the
                // edge under examination.
                MinFilter = FilterMode.Nearest,
                MagFilter = FilterMode.Nearest,
                AddressU = AddressMode.ClampToBorder,
                AddressV = AddressMode.ClampToBorder,
                AddressW = AddressMode.ClampToBorder,
                BorderColor = borderColors[i],
            };

            if (!Device.CreateSampler(samplerDesc).TryGetValue(out SamplerHandle sampler))
            {
                return ErrorCode.Unknown;
            }

            m_samplers[i] = sampler;

            BindGroupEntry[] entries =
            [
                BindGroupEntry.TextureEntry(m_textureView),
                BindGroupEntry.SamplerEntry(m_samplers[i]),
            ];

            BindGroupDesc groupDesc = new BindGroupDesc
            {
                Layout = m_textureLayout,
                Entries = entries,
            };

            if (!Device.CreateBindGroup(groupDesc).TryGetValue(out BindGroupHandle bindGroup))
            {
                return ErrorCode.Unknown;
            }

            m_textureBindGroups[i] = bindGroup;
        }

        BindGroupLayoutEntry uniformEntry =
            BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Vertex);
        uniformEntry.HasDynamicOffset = true;
        BindGroupLayoutEntry[] uniformEntries = [uniformEntry];
        BindGroupLayoutDesc uniformLayoutDesc =
            new BindGroupLayoutDesc { Entries = uniformEntries };
        if (!Device.CreateBindGroupLayout(uniformLayoutDesc)
            .TryGetValue(out BindGroupLayoutHandle uniformLayout))
        {
            return ErrorCode.Unknown;
        }

        m_uniformLayout = uniformLayout;

        BindGroupEntry[] uniformBindings =
            [BindGroupEntry.BufferEntry(m_uniformBuffer, 0, 16)];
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

        // BLENDED, so the transparent black border shows as the clear colour rather than as
        // black. Without it all three quads would look the same in the border region.
        ColorTargetState colorTarget = new ColorTargetState
        {
            Format = SwapChain!.Format,
            Blend = BlendState.AlphaBlend,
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
        using BorderSamplerSample app = new BorderSamplerSample();
        return app.Run(args);
    }
}
