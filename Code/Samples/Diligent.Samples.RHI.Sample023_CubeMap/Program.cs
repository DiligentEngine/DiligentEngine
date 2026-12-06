using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample023_CubeMap;

/// What both shaders are handed each frame.
[StructLayout(LayoutKind.Sequential)]
internal struct PushData
{
    public float Time;
    public float AspectRatio;
    public float Pad0;
    public float Pad1;
}

/// Two things a plain 2D sampled texture cannot do: a CUBE MAP sampled by direction, and a
/// COMPARISON sampler that returns a shadow factor rather than a colour.
///
/// The skybox fills the screen by sampling the cube with a rotating direction. The small quad in
/// the corner samples a depth texture through SampleCmp, which is how shadow mapping gets its
/// filtering for free.
internal sealed unsafe class CubeMapSample : SampleApp
{
    private const uint FaceSize = 64;
    private const uint DepthSize = 64;

    /// The value the depth texture is cleared to, which the comparison sweeps across.
    private const float DepthClearValue = 0.5f;

    /// A small quad in the lower right, position then texture coordinate.
    private static readonly float[] QuadVertices =
    [
        0.3f, -0.9f, 0.0f, 0.0f, 1.0f,
        0.9f, -0.9f, 0.0f, 1.0f, 1.0f,
        0.9f, -0.3f, 0.0f, 1.0f, 0.0f,
        0.3f, -0.9f, 0.0f, 0.0f, 1.0f,
        0.9f, -0.3f, 0.0f, 1.0f, 0.0f,
        0.3f, -0.3f, 0.0f, 0.0f, 0.0f,
    ];

    private ShaderModuleHandle m_skyboxVertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_skyboxPixelShader = ShaderModuleHandle.Invalid;
    private TextureHandle m_cubeTexture = TextureHandle.Invalid;
    private TextureViewHandle m_cubeView = TextureViewHandle.Invalid;
    private SamplerHandle m_linearSampler = SamplerHandle.Invalid;
    private BindGroupLayoutHandle m_skyboxLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupHandle m_skyboxBindGroup = BindGroupHandle.Invalid;
    private PipelineLayoutHandle m_skyboxPipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_skyboxPipeline = RenderPipelineHandle.Invalid;

    private ShaderModuleHandle m_shadowVertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_shadowPixelShader = ShaderModuleHandle.Invalid;
    private TextureHandle m_depthTexture = TextureHandle.Invalid;
    private TextureViewHandle m_depthView = TextureViewHandle.Invalid;
    private SamplerHandle m_comparisonSampler = SamplerHandle.Invalid;
    private BufferHandle m_quadVertexBuffer = BufferHandle.Invalid;
    private BindGroupLayoutHandle m_shadowLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupHandle m_shadowBindGroup = BindGroupHandle.Invalid;
    private PipelineLayoutHandle m_shadowPipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_shadowPipeline = RenderPipelineHandle.Invalid;

    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample023 - Cube Map & Comparison Sampler";

    protected override Result OnInit()
    {
        if (!LoadShader("Sample023_CubeMap/SkyboxShader.hlsl", Shaders.ShaderStage.Vertex,
            "VSMain", "SkyboxVS").TryGetValue(out ShaderModuleHandle skyboxVertex))
        {
            return ErrorCode.Unknown;
        }

        m_skyboxVertexShader = skyboxVertex;

        if (!LoadShader("Sample023_CubeMap/SkyboxShader.hlsl", Shaders.ShaderStage.Fragment,
            "PSMain", "SkyboxPS").TryGetValue(out ShaderModuleHandle skyboxPixel))
        {
            return ErrorCode.Unknown;
        }

        m_skyboxPixelShader = skyboxPixel;

        if (!LoadShader("Sample023_CubeMap/ShadowShader.hlsl", Shaders.ShaderStage.Vertex,
            "VSMain", "ShadowVS").TryGetValue(out ShaderModuleHandle shadowVertex))
        {
            return ErrorCode.Unknown;
        }

        m_shadowVertexShader = shadowVertex;

        if (!LoadShader("Sample023_CubeMap/ShadowShader.hlsl", Shaders.ShaderStage.Fragment,
            "PSMain", "ShadowPS").TryGetValue(out ShaderModuleHandle shadowPixel))
        {
            return ErrorCode.Unknown;
        }

        m_shadowPixelShader = shadowPixel;

        if (!CreateCubeMap().IsOk || !CreateDepthTexture().IsOk || !CreateSamplers().IsOk
            || !CreateSkyboxPipeline().IsOk || !CreateShadowPipeline().IsOk)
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

        // A pass with a DEPTH ATTACHMENT AND NOTHING ELSE, which exists only to clear it: the
        // comparison sampler needs something in the texture to compare against.
        encoder!.TransitionTexture(m_depthTexture, ResourceState.Undefined,
            ResourceState.DepthStencilWrite);
        {
            DepthStencilAttachment depthAttachment = new DepthStencilAttachment
            {
                View = m_depthView,
                DepthLoadOp = LoadOp.Clear,
                DepthStoreOp = StoreOp.Store,
                DepthClearValue = DepthClearValue,
            };

            RenderPassDesc depthPassDesc = new RenderPassDesc
            {
                DepthStencilAttachment = depthAttachment,
            };

            IRenderPassEncoder depthPass = encoder.BeginRenderPass(depthPassDesc)!;
            depthPass.End();
        }

        // From written to readable, which is the transition a shadow map makes every frame.
        encoder.TransitionTexture(m_depthTexture, ResourceState.DepthStencilWrite,
            ResourceState.ShaderRead);

        encoder.TransitionTexture(SwapChain.CurrentTexture, ResourceState.Undefined,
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

        PushData pushData = new PushData
        {
            Time = TotalTime,
            AspectRatio = (float)Width / Height,
        };

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);

        // The skybox: a screen covering triangle from the vertex index alone.
        pass.SetPipeline(m_skyboxPipeline);
        pass.SetBindGroup(0, m_skyboxBindGroup);
        pass.SetPushConstants(ShaderStage.Vertex | ShaderStage.Fragment, 0,
            (uint)sizeof(PushData), &pushData);
        pass.Draw(3);

        // The comparison overlay on top of it.
        pass.SetPipeline(m_shadowPipeline);
        pass.SetBindGroup(0, m_shadowBindGroup);
        pass.SetPushConstants(ShaderStage.Vertex | ShaderStage.Fragment, 0,
            (uint)sizeof(PushData), &pushData);
        pass.SetVertexBuffer(0, m_quadVertexBuffer, 0);
        pass.Draw(6);
        pass.End();

        encoder.TransitionTexture(SwapChain.CurrentTexture, ResourceState.RenderTarget,
            ResourceState.Present);

        // Back to writable, so the next frame's clearing pass starts from the state it expects
        // rather than from a shader readable one.
        encoder.TransitionTexture(m_depthTexture, ResourceState.ShaderRead,
            ResourceState.DepthStencilWrite);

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

        if (m_shadowPipeline.IsValid)
        {
            Device!.DestroyRenderPipeline(ref m_shadowPipeline);
        }

        if (m_shadowPipelineLayout.IsValid)
        {
            Device!.DestroyPipelineLayout(ref m_shadowPipelineLayout);
        }

        if (m_shadowBindGroup.IsValid)
        {
            Device!.DestroyBindGroup(ref m_shadowBindGroup);
        }

        if (m_shadowLayout.IsValid)
        {
            Device!.DestroyBindGroupLayout(ref m_shadowLayout);
        }

        if (m_quadVertexBuffer.IsValid)
        {
            Device!.DestroyBuffer(ref m_quadVertexBuffer);
        }

        if (m_comparisonSampler.IsValid)
        {
            Device!.DestroySampler(ref m_comparisonSampler);
        }

        if (m_depthView.IsValid)
        {
            Device!.DestroyTextureView(ref m_depthView);
        }

        if (m_depthTexture.IsValid)
        {
            Device!.DestroyTexture(ref m_depthTexture);
        }

        if (m_skyboxPipeline.IsValid)
        {
            Device!.DestroyRenderPipeline(ref m_skyboxPipeline);
        }

        if (m_skyboxPipelineLayout.IsValid)
        {
            Device!.DestroyPipelineLayout(ref m_skyboxPipelineLayout);
        }

        if (m_skyboxBindGroup.IsValid)
        {
            Device!.DestroyBindGroup(ref m_skyboxBindGroup);
        }

        if (m_skyboxLayout.IsValid)
        {
            Device!.DestroyBindGroupLayout(ref m_skyboxLayout);
        }

        if (m_linearSampler.IsValid)
        {
            Device!.DestroySampler(ref m_linearSampler);
        }

        if (m_cubeView.IsValid)
        {
            Device!.DestroyTextureView(ref m_cubeView);
        }

        if (m_cubeTexture.IsValid)
        {
            Device!.DestroyTexture(ref m_cubeTexture);
        }

        if (m_shadowPixelShader.IsValid)
        {
            Device!.DestroyShaderModule(ref m_shadowPixelShader);
        }

        if (m_shadowVertexShader.IsValid)
        {
            Device!.DestroyShaderModule(ref m_shadowVertexShader);
        }

        if (m_skyboxPixelShader.IsValid)
        {
            Device!.DestroyShaderModule(ref m_skyboxPixelShader);
        }

        if (m_skyboxVertexShader.IsValid)
        {
            Device!.DestroyShaderModule(ref m_skyboxVertexShader);
        }
    }

    /// A cube map is a 2D texture with SIX ARRAY LAYERS and a view that says so.
    ///
    /// Nothing about the texture itself is special: the view's dimension is what makes the shader
    /// able to sample it by direction.
    private Result CreateCubeMap()
    {
        TextureDesc textureDesc = new TextureDesc
        {
            Dimension = TextureDimension.Texture2D,
            Format = TextureFormat.RGBA8UnormSrgb,
            Width = FaceSize,
            Height = FaceSize,
            ArrayLayerCount = 6,
            MipLevelCount = 1,
            SampleCount = 1,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "CubeMapTex",
        };

        if (!Device!.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
        {
            return ErrorCode.Unknown;
        }

        m_cubeTexture = texture;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8UnormSrgb,
            Dimension = TextureViewDimension.TextureCube,
            BaseMipLevel = 0,
            MipLevelCount = 1,
            BaseArrayLayer = 0,
            ArrayLayerCount = 6,
        };

        if (!Device.CreateTextureView(m_cubeTexture, viewDesc)
            .TryGetValue(out TextureViewHandle view))
        {
            return ErrorCode.Unknown;
        }

        m_cubeView = view;

        // One colour per face, so which way the camera is pointing is unmistakable:
        // +X red, -X cyan, +Y green, -Y magenta, +Z blue, -Z yellow.
        byte[][] faceColors =
        [
            [200, 60, 60, 255],
            [60, 200, 200, 255],
            [60, 200, 60, 255],
            [200, 60, 200, 255],
            [60, 60, 200, 255],
            [200, 200, 60, 255],
        ];

        uint faceBytes = FaceSize * FaceSize * 4;
        byte[] pixels = new byte[faceBytes];

        if (!GraphicsQueue!.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return ErrorCode.Unknown;
        }

        for (uint face = 0; face < 6; face++)
        {
            for (uint y = 0; y < FaceSize; y++)
            {
                for (uint x = 0; x < FaceSize; x++)
                {
                    // A radial falloff, so the faces are shaded rather than flat and the seams
                    // between them are visible.
                    float fx = ((float)x / FaceSize * 2.0f) - 1.0f;
                    float fy = ((float)y / FaceSize * 2.0f) - 1.0f;
                    float distance = float.Min(1.0f, float.Sqrt((fx * fx) + (fy * fy)));
                    float t = 1.0f - (distance * 0.5f);

                    uint at = ((y * FaceSize) + x) * 4;
                    pixels[at + 0] = (byte)((faceColors[face][0] * t) + (40 * (1.0f - t)));
                    pixels[at + 1] = (byte)((faceColors[face][1] * t) + (40 * (1.0f - t)));
                    pixels[at + 2] = (byte)((faceColors[face][2] * t) + (40 * (1.0f - t)));
                    pixels[at + 3] = 255;
                }
            }

            TextureDataLayout layout = new TextureDataLayout
            {
                BytesPerRow = FaceSize * 4,
                RowsPerImage = FaceSize,
            };

            // The ARRAY LAYER selects the face, which is the last argument.
            batch!.WriteTexture(m_cubeTexture, pixels, layout,
                new Extent3D(FaceSize, FaceSize, 1), 0, face);
        }

        _ = batch!.Submit();
        GraphicsQueue.DestroyTransferBatch(ref batch);
        return Result.Ok;
    }

    /// A depth texture that is both rendered into and SAMPLED, which is what a shadow map is.
    private Result CreateDepthTexture()
    {
        TextureDesc textureDesc = new TextureDesc
        {
            Dimension = TextureDimension.Texture2D,
            Format = TextureFormat.Depth32Float,
            Width = DepthSize,
            Height = DepthSize,
            ArrayLayerCount = 1,
            MipLevelCount = 1,
            SampleCount = 1,
            Usage = TextureUsage.DepthStencil | TextureUsage.Sampled,
            Label = "ShadowDepthTex",
        };

        if (!Device!.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
        {
            return ErrorCode.Unknown;
        }

        m_depthTexture = texture;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.Depth32Float,
            Dimension = TextureViewDimension.Texture2D,
        };

        if (!Device.CreateTextureView(m_depthTexture, viewDesc)
            .TryGetValue(out TextureViewHandle view))
        {
            return ErrorCode.Unknown;
        }

        m_depthView = view;

        // Nothing is drawn into it: the frame clears it to a constant, which is enough for the
        // comparison to have something to compare against.
        return Result.Ok;
    }

    private Result CreateSamplers()
    {
        SamplerDesc linearDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Linear,
            MagFilter = FilterMode.Linear,
            Label = "LinearSampler",
        };

        if (!Device!.CreateSampler(linearDesc).TryGetValue(out SamplerHandle linear))
        {
            return ErrorCode.Unknown;
        }

        m_linearSampler = linear;

        // A COMPARISON sampler: setting Compare is what turns it from one that returns a value
        // into one that returns the fraction of samples passing the test.
        SamplerDesc comparisonDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Linear,
            MagFilter = FilterMode.Linear,
            Compare = CompareFunction.LessEqual,
            Label = "ComparisonSampler",
        };

        if (!Device.CreateSampler(comparisonDesc).TryGetValue(out SamplerHandle comparison))
        {
            return ErrorCode.Unknown;
        }

        m_comparisonSampler = comparison;
        return Result.Ok;
    }

    private Result CreateSkyboxPipeline()
    {
        BindGroupLayoutEntry[] layoutEntries =
        [
            BindGroupLayoutEntry.SampledTexture(0, ShaderStage.Vertex | ShaderStage.Fragment,
                TextureViewDimension.TextureCube),
            BindGroupLayoutEntry.Sampler(0, ShaderStage.Fragment),
        ];

        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc
        {
            Entries = layoutEntries,
            Label = "SkyboxBGL",
        };

        if (!Device!.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle layout))
        {
            return ErrorCode.Unknown;
        }

        m_skyboxLayout = layout;

        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(m_cubeView),
            BindGroupEntry.SamplerEntry(m_linearSampler),
        ];

        BindGroupDesc groupDesc = new BindGroupDesc
        {
            Layout = m_skyboxLayout,
            Entries = entries,
            Label = "SkyboxBG",
        };

        if (!Device.CreateBindGroup(groupDesc).TryGetValue(out BindGroupHandle bindGroup))
        {
            return ErrorCode.Unknown;
        }

        m_skyboxBindGroup = bindGroup;

        BindGroupLayoutHandle[] layouts = [m_skyboxLayout];
        PushConstantRange[] pushConstants =
        [
            new PushConstantRange
            {
                Stages = ShaderStage.Vertex | ShaderStage.Fragment,
                Offset = 0,
                Size = (uint)sizeof(PushData),
            },
        ];

        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
            PushConstantRanges = pushConstants,
            Label = "SkyboxPL",
        };

        if (!Device.CreatePipelineLayout(pipelineLayoutDesc)
            .TryGetValue(out PipelineLayoutHandle pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        m_skyboxPipelineLayout = pipelineLayout;

        ColorTargetState colorTarget = new ColorTargetState { Format = SwapChain!.Format };
        ColorTargetState[] targets = [colorTarget];

        RenderPipelineDesc desc = new RenderPipelineDesc();
        desc.Layout = m_skyboxPipelineLayout;
        desc.Vertex.Shader =
            new ProgrammableStage(m_skyboxVertexShader, "VSMain", ShaderStage.Vertex);
        desc.Fragment = new FragmentState
        {
            Shader = new ProgrammableStage(m_skyboxPixelShader, "PSMain",
                ShaderStage.Fragment),
            Targets = targets,
        };
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Label = "SkyboxPipeline";

        if (!Device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return ErrorCode.Unknown;
        }

        m_skyboxPipeline = pipeline;
        return Result.Ok;
    }

    private Result CreateShadowPipeline()
    {
        BufferDesc vertexDesc = new BufferDesc
        {
            Size = (ulong)(sizeof(float) * QuadVertices.Length),
            Usage = BufferUsage.Vertex | BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuOnly,
            Label = "ShadowQuadVB",
        };

        if (!Device!.CreateBuffer(vertexDesc).TryGetValue(out BufferHandle vertexBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_quadVertexBuffer = vertexBuffer;

        if (!GraphicsQueue!.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return ErrorCode.Unknown;
        }

        batch!.WriteBuffer(m_quadVertexBuffer, 0, MemoryMarshal.AsBytes<float>(QuadVertices));
        _ = batch.Submit();
        GraphicsQueue.DestroyTransferBatch(ref batch);

        // The texture is declared as a DEPTH sample type and the sampler as a COMPARISON one.
        // Both are needed: an ordinary sampler cannot be used with SampleCmp, and a comparison
        // sampler cannot read an ordinary colour texture.
        BindGroupLayoutEntry[] layoutEntries =
        [
            BindGroupLayoutEntry.SampledTexture(0, ShaderStage.Fragment,
                TextureViewDimension.Texture2D),
            new BindGroupLayoutEntry(),
        ];

        layoutEntries[0].TextureSampleType = TextureSampleType.Depth;
        layoutEntries[1].Binding = 0;
        layoutEntries[1].Visibility = ShaderStage.Fragment;
        layoutEntries[1].Type = BindingType.ComparisonSampler;

        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc
        {
            Entries = layoutEntries,
            Label = "ShadowBGL",
        };

        if (!Device.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle layout))
        {
            return ErrorCode.Unknown;
        }

        m_shadowLayout = layout;

        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(m_depthView),
            BindGroupEntry.SamplerEntry(m_comparisonSampler),
        ];

        BindGroupDesc groupDesc = new BindGroupDesc
        {
            Layout = m_shadowLayout,
            Entries = entries,
            Label = "ShadowBG",
        };

        if (!Device.CreateBindGroup(groupDesc).TryGetValue(out BindGroupHandle bindGroup))
        {
            return ErrorCode.Unknown;
        }

        m_shadowBindGroup = bindGroup;

        BindGroupLayoutHandle[] layouts = [m_shadowLayout];
        PushConstantRange[] pushConstants =
        [
            new PushConstantRange
            {
                Stages = ShaderStage.Vertex | ShaderStage.Fragment,
                Offset = 0,
                Size = (uint)sizeof(PushData),
            },
        ];

        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
            PushConstantRanges = pushConstants,
            Label = "ShadowPL",
        };

        if (!Device.CreatePipelineLayout(pipelineLayoutDesc)
            .TryGetValue(out PipelineLayoutHandle pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        m_shadowPipelineLayout = pipelineLayout;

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
        desc.Layout = m_shadowPipelineLayout;
        desc.Vertex.Shader =
            new ProgrammableStage(m_shadowVertexShader, "VSMain", ShaderStage.Vertex);
        desc.Vertex.Buffers = buffers;
        desc.Fragment = new FragmentState
        {
            Shader = new ProgrammableStage(m_shadowPixelShader, "PSMain",
                ShaderStage.Fragment),
            Targets = targets,
        };
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Label = "ShadowPipeline";

        if (!Device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return ErrorCode.Unknown;
        }

        m_shadowPipeline = pipeline;
        return Result.Ok;
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using CubeMapSample app = new CubeMapSample();
        return app.Run(args);
    }
}
