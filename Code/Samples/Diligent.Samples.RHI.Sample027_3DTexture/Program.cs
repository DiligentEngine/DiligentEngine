using System;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample027_3DTexture;

/// What the fragment shader is handed each frame.
[System.Runtime.InteropServices.StructLayout(
    System.Runtime.InteropServices.LayoutKind.Sequential)]
internal struct PushData
{
    public float SliceZ;
    public float Time;
    public float Pad0;
    public float Pad1;
}

/// A volume sampled slice by slice, coloured through a 1D lookup table.
///
/// The two texture DIMENSIONS a sample usually skips: a 3D texture read with three coordinates,
/// and a 1D one used as a palette. The slice sweeps back and forth so the volume's interior is
/// visible over time.
internal sealed unsafe class Texture3DSample : SampleApp
{
    private const uint VolumeSize = 32;
    private const uint LutSize = 64;

    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private TextureHandle m_volumeTexture = TextureHandle.Invalid;
    private TextureViewHandle m_volumeView = TextureViewHandle.Invalid;
    private TextureHandle m_lutTexture = TextureHandle.Invalid;
    private TextureViewHandle m_lutView = TextureViewHandle.Invalid;
    private SamplerHandle m_sampler = SamplerHandle.Invalid;
    private BindGroupLayoutHandle m_bindGroupLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupHandle m_bindGroup = BindGroupHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample027 - 3D Texture & 1D LUT";

    protected override Result OnInit()
    {
        if (!LoadShader("Sample027_3DTexture/Shader.hlsl", Shaders.ShaderStage.Vertex, "VSMain",
            "VS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample027_3DTexture/Shader.hlsl", Shaders.ShaderStage.Fragment,
            "PSMain", "PS").TryGetValue(out ShaderModuleHandle pixelShader))
        {
            return ErrorCode.Unknown;
        }

        m_pixelShader = pixelShader;

        if (!CreateVolumeTexture().IsOk || !CreateLutTexture().IsOk)
        {
            return ErrorCode.Unknown;
        }

        SamplerDesc samplerDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Linear,
            MagFilter = FilterMode.Linear,
            AddressU = AddressMode.ClampToEdge,
            AddressV = AddressMode.ClampToEdge,
            AddressW = AddressMode.ClampToEdge,
        };

        if (!Device!.CreateSampler(samplerDesc).TryGetValue(out SamplerHandle sampler))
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
            ClearValue = new ClearColor(0.02f, 0.02f, 0.05f, 1.0f),
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;
        pass.SetPipeline(m_pipeline);
        pass.SetBindGroup(0, m_bindGroup);
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);

        // The slice sweeps back and forth, so the whole volume is seen over time rather than one
        // still cross section.
        PushData pushData = new PushData
        {
            SliceZ = 0.5f + (0.5f * float.Sin(TotalTime * 0.5f)),
            Time = TotalTime,
        };

        pass.SetPushConstants(ShaderStage.Vertex | ShaderStage.Fragment, 0,
            (uint)sizeof(PushData), &pushData);
        pass.Draw(3);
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

        if (m_lutView.IsValid)
        {
            Device!.DestroyTextureView(ref m_lutView);
        }

        if (m_lutTexture.IsValid)
        {
            Device!.DestroyTexture(ref m_lutTexture);
        }

        if (m_volumeView.IsValid)
        {
            Device!.DestroyTextureView(ref m_volumeView);
        }

        if (m_volumeTexture.IsValid)
        {
            Device!.DestroyTexture(ref m_volumeTexture);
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

    /// A single channel volume: a sphere with a sine lattice through it, so slices differ from
    /// one another rather than looking like one image.
    private Result CreateVolumeTexture()
    {
        TextureDesc textureDesc = new TextureDesc
        {
            Dimension = TextureDimension.Texture3D,
            Format = TextureFormat.R8Unorm,
            Width = VolumeSize,
            Height = VolumeSize,

            // DEPTH, which is what makes it a volume rather than an array of slices.
            Depth = VolumeSize,
            MipLevelCount = 1,
            SampleCount = 1,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "VolumeTex3D",
        };

        if (!Device!.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
        {
            return ErrorCode.Unknown;
        }

        m_volumeTexture = texture;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.R8Unorm,
            Dimension = TextureViewDimension.Texture3D,
        };

        if (!Device.CreateTextureView(m_volumeTexture, viewDesc)
            .TryGetValue(out TextureViewHandle view))
        {
            return ErrorCode.Unknown;
        }

        m_volumeView = view;

        byte[] data = new byte[VolumeSize * VolumeSize * VolumeSize];
        for (uint z = 0; z < VolumeSize; z++)
        {
            for (uint y = 0; y < VolumeSize; y++)
            {
                for (uint x = 0; x < VolumeSize; x++)
                {
                    float fx = (float)x / VolumeSize;
                    float fy = (float)y / VolumeSize;
                    float fz = (float)z / VolumeSize;

                    float cx = fx - 0.5f;
                    float cy = fy - 0.5f;
                    float cz = fz - 0.5f;
                    float distance = float.Sqrt((cx * cx) + (cy * cy) + (cz * cz));
                    float sphere = float.Max(0.0f, 1.0f - (distance * 3.0f));
                    float lattice = float.Sin(fx * 12.0f) * float.Sin(fy * 12.0f)
                        * float.Sin(fz * 12.0f);
                    float value = Core.Math.Clamp(sphere + (lattice * 0.3f), 0.0f, 1.0f);

                    data[(z * VolumeSize * VolumeSize) + (y * VolumeSize) + x] =
                        (byte)(value * 255.0f);
                }
            }
        }

        if (!GraphicsQueue!.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return ErrorCode.Unknown;
        }

        TextureDataLayout layout = new TextureDataLayout
        {
            BytesPerRow = VolumeSize,
            RowsPerImage = VolumeSize,
        };

        // The extent's DEPTH is what makes this one write cover every slice rather than only the
        // first.
        batch!.WriteTexture(m_volumeTexture, data, layout,
            new Extent3D(VolumeSize, VolumeSize, VolumeSize));
        _ = batch.Submit();
        GraphicsQueue.DestroyTransferBatch(ref batch);
        return Result.Ok;
    }

    /// A 1D palette from deep blue through green and yellow to white.
    private Result CreateLutTexture()
    {
        TextureDesc textureDesc = new TextureDesc
        {
            Dimension = TextureDimension.Texture1D,
            Format = TextureFormat.RGBA8UnormSrgb,
            Width = LutSize,
            Height = 1,
            ArrayLayerCount = 1,
            MipLevelCount = 1,
            SampleCount = 1,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "LUTTex1D",
        };

        if (!Device!.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
        {
            return ErrorCode.Unknown;
        }

        m_lutTexture = texture;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8UnormSrgb,
            Dimension = TextureViewDimension.Texture1D,
        };

        if (!Device.CreateTextureView(m_lutTexture, viewDesc)
            .TryGetValue(out TextureViewHandle view))
        {
            return ErrorCode.Unknown;
        }

        m_lutView = view;

        byte[] data = new byte[LutSize * 4];
        for (uint i = 0; i < LutSize; i++)
        {
            float t = (float)i / (LutSize - 1);
            float r;
            float g;
            float b;

            // Five bands, each interpolating within itself, which is what makes the ramp read as
            // a heat scale rather than a single gradient.
            if (t < 0.2f)
            {
                float s = t / 0.2f;
                r = 0.05f;
                g = 0.05f + (s * 0.4f);
                b = 0.3f + (s * 0.5f);
            }
            else if (t < 0.4f)
            {
                float s = (t - 0.2f) / 0.2f;
                r = 0.05f;
                g = 0.45f + (s * 0.5f);
                b = 0.8f - (s * 0.5f);
            }
            else if (t < 0.6f)
            {
                float s = (t - 0.4f) / 0.2f;
                r = s * 0.8f;
                g = 0.95f;
                b = 0.3f - (s * 0.3f);
            }
            else if (t < 0.8f)
            {
                float s = (t - 0.6f) / 0.2f;
                r = 0.8f + (s * 0.2f);
                g = 0.95f - (s * 0.6f);
                b = 0.0f;
            }
            else
            {
                float s = (t - 0.8f) / 0.2f;
                r = 1.0f;
                g = 0.35f + (s * 0.65f);
                b = s * 0.8f;
            }

            uint at = i * 4;
            data[at + 0] = (byte)(r * 255.0f);
            data[at + 1] = (byte)(g * 255.0f);
            data[at + 2] = (byte)(b * 255.0f);
            data[at + 3] = 255;
        }

        if (!GraphicsQueue!.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return ErrorCode.Unknown;
        }

        TextureDataLayout layout = new TextureDataLayout
        {
            BytesPerRow = LutSize * 4,
            RowsPerImage = 1,
        };

        batch!.WriteTexture(m_lutTexture, data, layout, new Extent3D(LutSize, 1, 1));
        _ = batch.Submit();
        GraphicsQueue.DestroyTransferBatch(ref batch);
        return Result.Ok;
    }

    private Result CreateBindings()
    {
        BindGroupLayoutEntry[] layoutEntries =
        [
            BindGroupLayoutEntry.SampledTexture(0, ShaderStage.Fragment,
                TextureViewDimension.Texture3D),
            BindGroupLayoutEntry.SampledTexture(1, ShaderStage.Fragment,
                TextureViewDimension.Texture1D),
            BindGroupLayoutEntry.Sampler(0, ShaderStage.Fragment),
        ];

        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc { Entries = layoutEntries };
        if (!Device!.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle layout))
        {
            return ErrorCode.Unknown;
        }

        m_bindGroupLayout = layout;

        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(m_volumeView),
            BindGroupEntry.TextureEntry(m_lutView),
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
        };

        if (!Device!.CreatePipelineLayout(pipelineLayoutDesc)
            .TryGetValue(out PipelineLayoutHandle pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        m_pipelineLayout = pipelineLayout;

        ColorTargetState colorTarget = new ColorTargetState { Format = SwapChain!.Format };
        ColorTargetState[] targets = [colorTarget];

        RenderPipelineDesc desc = new RenderPipelineDesc();
        desc.Layout = m_pipelineLayout;
        desc.Vertex.Shader = new ProgrammableStage(m_vertexShader, "VSMain", ShaderStage.Vertex);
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
        using Texture3DSample app = new Texture3DSample();
        return app.Run(args);
    }
}
