using System;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample018_Bindless;

/// Four quads sampling four different textures from ONE unbounded array, indexed by a push
/// constant.
///
/// Nothing is rebound between the draws: the bind group is set once and only the index changes.
/// That is what bindless is for, and it is what lets a renderer draw thousands of differently
/// textured objects without a descriptor set per object.
internal sealed unsafe class BindlessSample : SampleApp
{
    private const uint TextureSize = 64;
    private const uint TextureCount = 4;

    /// An unbounded array, which is what the backend turns into its bindless capacity.
    private const uint UnboundedCount = 0xFFFFFFFF;

    private readonly TextureHandle[] m_textures =
    [
        TextureHandle.Invalid, TextureHandle.Invalid, TextureHandle.Invalid,
        TextureHandle.Invalid,
    ];

    private readonly TextureViewHandle[] m_textureViews =
    [
        TextureViewHandle.Invalid, TextureViewHandle.Invalid, TextureViewHandle.Invalid,
        TextureViewHandle.Invalid,
    ];

    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private SamplerHandle m_sampler = SamplerHandle.Invalid;
    private BindGroupLayoutHandle m_bindlessLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupHandle m_bindlessBindGroup = BindGroupHandle.Invalid;
    private BindGroupLayoutHandle m_samplerLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupHandle m_samplerBindGroup = BindGroupHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample018 - Bindless Textures";

    protected override DeviceFeatures RequiredFeatures
    {
        get
        {
            DeviceFeatures features = new DeviceFeatures
            {
                BindlessDescriptors = true,
            };
            return features;
        }
    }

    protected override Result OnInit()
    {
        if (!Device!.Features.BindlessDescriptors)
        {
            Console.Error.WriteLine(
                "Sample018: this device does not support bindless descriptors");
            return ErrorCode.NotSupported;
        }

        if (!LoadShader("Sample018_Bindless/Shader.hlsl", Shaders.ShaderStage.Vertex, "VSMain",
            "BindlessVS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample018_Bindless/Shader.hlsl", Shaders.ShaderStage.Fragment, "PSMain",
            "BindlessPS").TryGetValue(out ShaderModuleHandle pixelShader))
        {
            return ErrorCode.Unknown;
        }

        m_pixelShader = pixelShader;

        if (!CreateTextures().IsOk)
        {
            return ErrorCode.Unknown;
        }

        SamplerDesc samplerDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Linear,
            MagFilter = FilterMode.Linear,
            AddressU = AddressMode.Repeat,
            AddressV = AddressMode.Repeat,
            Label = "BindlessSampler",
        };

        if (!Device.CreateSampler(samplerDesc).TryGetValue(out SamplerHandle sampler))
        {
            return ErrorCode.Unknown;
        }

        m_sampler = sampler;

        if (!CreateBindings().IsOk || !CreatePipeline().IsOk)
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
            ClearValue = new ClearColor(0.08f, 0.06f, 0.12f, 1.0f),
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;
        pass.SetPipeline(m_pipeline);

        // Bound ONCE for all four draws. Nothing below rebinds anything.
        pass.SetBindGroup(0, m_bindlessBindGroup);
        pass.SetBindGroup(1, m_samplerBindGroup);
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);

        // A two by two grid, one quad per texture.
        float[] offsets =
        [
            -0.45f, 0.45f,
            0.45f, 0.45f,
            -0.45f, -0.45f,
            0.45f, -0.45f,
        ];

        for (uint i = 0; i < TextureCount; i++)
        {
            // The index is a uint and the offsets are floats, so the push block is built as raw
            // words rather than as one typed struct.
            uint[] pushData =
            [
                i,
                BitConverter.SingleToUInt32Bits(offsets[i * 2]),
                BitConverter.SingleToUInt32Bits(offsets[(i * 2) + 1]),
                0,
            ];

            fixed (uint* at = pushData)
            {
                pass.SetPushConstants(ShaderStage.Vertex | ShaderStage.Fragment, 0, 16, at);
            }

            pass.Draw(4);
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

        if (m_samplerBindGroup.IsValid)
        {
            Device!.DestroyBindGroup(ref m_samplerBindGroup);
        }

        if (m_bindlessBindGroup.IsValid)
        {
            Device!.DestroyBindGroup(ref m_bindlessBindGroup);
        }

        if (m_samplerLayout.IsValid)
        {
            Device!.DestroyBindGroupLayout(ref m_samplerLayout);
        }

        if (m_bindlessLayout.IsValid)
        {
            Device!.DestroyBindGroupLayout(ref m_bindlessLayout);
        }

        if (m_sampler.IsValid)
        {
            Device!.DestroySampler(ref m_sampler);
        }

        for (uint i = 0; i < TextureCount; i++)
        {
            if (m_textureViews[i].IsValid)
            {
                Device!.DestroyTextureView(ref m_textureViews[i]);
            }

            if (m_textures[i].IsValid)
            {
                Device!.DestroyTexture(ref m_textures[i]);
            }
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

    /// Four visibly different patterns, so which slot a quad sampled is unmistakable.
    private static void GeneratePixel(uint textureIndex, uint x, uint y, byte* rgba)
    {
        float fx = (float)x / TextureSize;
        float fy = (float)y / TextureSize;

        switch (textureIndex)
        {
            case 0:
            {
                // A red and white checkerboard.
                bool check = (((x / 8) + (y / 8)) % 2) == 0;
                rgba[0] = check ? (byte)220 : (byte)255;
                rgba[1] = check ? (byte)30 : (byte)255;
                rgba[2] = check ? (byte)30 : (byte)255;
                rgba[3] = 255;
                break;
            }

            case 1:
            {
                // A green gradient under horizontal stripes.
                byte g = (byte)(fx * 255.0f);
                bool stripe = (y % 16) < 8;
                rgba[0] = stripe ? (byte)30 : (byte)10;
                rgba[1] = stripe ? g : (byte)(g / 2);
                rgba[2] = stripe ? (byte)50 : (byte)30;
                rgba[3] = 255;
                break;
            }

            case 2:
            {
                // Blue concentric rings.
                float cx = fx - 0.5f;
                float cy = fy - 0.5f;
                float distance = float.Sqrt((cx * cx) + (cy * cy));
                float rings = (float.Sin(distance * 30.0f) * 0.5f) + 0.5f;
                rgba[0] = (byte)(rings * 60);
                rgba[1] = (byte)(rings * 100);
                rgba[2] = (byte)(rings * 255);
                rgba[3] = 255;
                break;
            }

            default:
            {
                // Yellow and purple diagonals.
                float diagonal = (float.Sin((fx + fy) * 10.0f) * 0.5f) + 0.5f;
                rgba[0] = (byte)((diagonal * 255) + ((1.0f - diagonal) * 120));
                rgba[1] = (byte)(diagonal * 220);
                rgba[2] = (byte)((1.0f - diagonal) * 200);
                rgba[3] = 255;
                break;
            }
        }
    }

    private Result CreateTextures()
    {
        uint rowBytes = TextureSize * 4;
        byte[] pixels = new byte[rowBytes * TextureSize];

        // One batch for all four, since they are all uploaded once at startup.
        if (!GraphicsQueue!.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return ErrorCode.Unknown;
        }

        try
        {
            for (uint t = 0; t < TextureCount; t++)
            {
                fixed (byte* at = pixels)
                {
                    for (uint y = 0; y < TextureSize; y++)
                    {
                        for (uint x = 0; x < TextureSize; x++)
                        {
                            GeneratePixel(t, x, y, at + (((y * TextureSize) + x) * 4));
                        }
                    }
                }

                TextureDesc textureDesc = new TextureDesc
                {
                    Format = TextureFormat.RGBA8Unorm,
                    Width = TextureSize,
                    Height = TextureSize,
                    MipLevelCount = 1,
                    Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
                    Label = "BindlessTex",
                };

                if (!Device!.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
                {
                    return ErrorCode.Unknown;
                }

                m_textures[t] = texture;

                TextureDataLayout layout = new TextureDataLayout
                {
                    BytesPerRow = rowBytes,
                    RowsPerImage = TextureSize,
                };

                batch!.WriteTexture(m_textures[t], pixels, layout,
                    new Extent3D(TextureSize, TextureSize, 1));

                TextureViewDesc viewDesc = new TextureViewDesc
                {
                    Format = TextureFormat.RGBA8Unorm,
                    MipLevelCount = 1,
                    ArrayLayerCount = 1,
                };

                if (!Device.CreateTextureView(m_textures[t], viewDesc)
                    .TryGetValue(out TextureViewHandle view))
                {
                    return ErrorCode.Unknown;
                }

                m_textureViews[t] = view;
            }

            _ = batch!.Submit();
            return Result.Ok;
        }
        finally
        {
            GraphicsQueue.DestroyTransferBatch(ref batch);
        }
    }

    private Result CreateBindings()
    {
        // An UNBOUNDED entry: the shader declares Texture2D[] with no size, and the layout says
        // so with a count the backend reads as "as many as this device allows".
        BindGroupLayoutEntry bindlessEntry = new BindGroupLayoutEntry
        {
            Binding = 0,
            Visibility = ShaderStage.Fragment,
            Type = BindingType.BindlessTextures,
            TextureDimension = TextureViewDimension.Texture2D,
            Count = UnboundedCount,
        };

        BindGroupLayoutEntry[] bindlessEntries = [bindlessEntry];

        BindGroupLayoutDesc bindlessLayoutDesc = new BindGroupLayoutDesc
        {
            Entries = bindlessEntries,
            Label = "BindlessBGL",
        };

        if (!Device!.CreateBindGroupLayout(bindlessLayoutDesc)
            .TryGetValue(out BindGroupLayoutHandle bindlessLayout))
        {
            return ErrorCode.Unknown;
        }

        m_bindlessLayout = bindlessLayout;

        // Created EMPTY. A bindless group's contents are written by index afterwards rather than
        // listed up front, which is what lets slots change without rebuilding the group.
        BindGroupDesc bindlessGroupDesc = new BindGroupDesc
        {
            Layout = m_bindlessLayout,
            Label = "BindlessBG",
        };

        if (!Device.CreateBindGroup(bindlessGroupDesc)
            .TryGetValue(out BindGroupHandle bindlessBindGroup))
        {
            return ErrorCode.Unknown;
        }

        m_bindlessBindGroup = bindlessBindGroup;

        BindlessUpdateEntry[] updates = new BindlessUpdateEntry[TextureCount];
        for (uint i = 0; i < TextureCount; i++)
        {
            updates[i] = new BindlessUpdateEntry
            {
                LayoutIndex = 0,
                ArrayIndex = i,
                TextureView = m_textureViews[i],
            };
        }

        Device.UpdateBindless(m_bindlessBindGroup, updates);

        // The sampler is an ORDINARY binding in its own group: it is shared by every texture, so
        // there is nothing bindless about it.
        BindGroupLayoutEntry[] samplerEntries =
            [BindGroupLayoutEntry.Sampler(0, ShaderStage.Fragment)];
        BindGroupLayoutDesc samplerLayoutDesc = new BindGroupLayoutDesc
        {
            Entries = samplerEntries,
            Label = "SamplerBGL",
        };

        if (!Device.CreateBindGroupLayout(samplerLayoutDesc)
            .TryGetValue(out BindGroupLayoutHandle samplerLayout))
        {
            return ErrorCode.Unknown;
        }

        m_samplerLayout = samplerLayout;

        BindGroupEntry[] samplerBindings = [BindGroupEntry.SamplerEntry(m_sampler)];
        BindGroupDesc samplerGroupDesc = new BindGroupDesc
        {
            Layout = m_samplerLayout,
            Entries = samplerBindings,
            Label = "SamplerBG",
        };

        if (!Device.CreateBindGroup(samplerGroupDesc)
            .TryGetValue(out BindGroupHandle samplerBindGroup))
        {
            return ErrorCode.Unknown;
        }

        m_samplerBindGroup = samplerBindGroup;
        return Result.Ok;
    }

    private Result CreatePipeline()
    {
        BindGroupLayoutHandle[] layouts = [m_bindlessLayout, m_samplerLayout];
        PushConstantRange[] pushConstants =
        [
            new PushConstantRange
            {
                Stages = ShaderStage.Vertex | ShaderStage.Fragment, Offset = 0, Size = 16,
            },
        ];

        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
            PushConstantRanges = pushConstants,
            Label = "BindlessPL",
        };

        if (!Device!.CreatePipelineLayout(pipelineLayoutDesc)
            .TryGetValue(out PipelineLayoutHandle pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        m_pipelineLayout = pipelineLayout;

        ColorTargetState colorTarget = new ColorTargetState { Format = SwapChain!.Format };
        ColorTargetState[] targets = [colorTarget];

        // NO vertex buffers: the quad's corners come from the vertex index.
        RenderPipelineDesc desc = new RenderPipelineDesc();
        desc.Layout = m_pipelineLayout;
        desc.Vertex.Shader = new ProgrammableStage(m_vertexShader, "VSMain", ShaderStage.Vertex);
        desc.Fragment = new FragmentState
        {
            Shader = new ProgrammableStage(m_pixelShader, "PSMain", ShaderStage.Fragment),
            Targets = targets,
        };
        desc.Primitive.Topology = PrimitiveTopology.TriangleStrip;
        desc.Label = "BindlessPipeline";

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
        using BindlessSample app = new BindlessSample();
        return app.Run(args);
    }
}
