using System;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample019_BatchUpload;

/// One transfer batch carrying vertices, indices and a texture, submitted ASYNCHRONOUSLY.
///
/// SubmitAsync signals a fence rather than blocking, so the frame loop starts immediately and
/// polls the fence to find out when the data arrived. Nothing is drawn until it has, which is what
/// a real loading path does instead of stalling at startup.
internal sealed unsafe class BatchUploadSample : SampleApp
{
    private const uint TextureSize = 128;

    /// How deep the escape test goes, which is also what the colour ramp is scaled by.
    private const int MaxIterations = 64;

    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private BufferHandle m_indexBuffer = BufferHandle.Invalid;
    private TextureHandle m_texture = TextureHandle.Invalid;
    private TextureViewHandle m_textureView = TextureViewHandle.Invalid;
    private SamplerHandle m_sampler = SamplerHandle.Invalid;
    private BufferHandle m_transformBuffer = BufferHandle.Invalid;
    private void* m_transformMapped;
    private BindGroupLayoutHandle m_bindGroupLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupHandle m_bindGroup = BindGroupHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_frameFence;
    private ulong m_frameFenceValue;

    private IFence? m_uploadFence;
    private ulong m_uploadFenceValue;
    private bool m_uploadComplete;

    protected override string Title => "Sample019 - Batch Upload (Async Transfer)";

    protected override Result OnInit()
    {
        if (!LoadShader("Sample019_BatchUpload/Shader.hlsl", Shaders.ShaderStage.Vertex,
            "VSMain", "VS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample019_BatchUpload/Shader.hlsl", Shaders.ShaderStage.Fragment,
            "PSMain", "PS").TryGetValue(out ShaderModuleHandle pixelShader))
        {
            return ErrorCode.Unknown;
        }

        m_pixelShader = pixelShader;

        if (!CreateResources().IsOk || !CreateBindings().IsOk || !CreatePipeline().IsOk)
        {
            return ErrorCode.Unknown;
        }

        if (!Device!.CreateCommandPool(QueueType.Graphics).TryGetValue(out ICommandPool? pool))
        {
            return ErrorCode.Unknown;
        }

        m_pool = pool;

        if (!Device.CreateFence(0).TryGetValue(out IFence? frameFence))
        {
            return ErrorCode.Unknown;
        }

        m_frameFence = frameFence;

        if (!Device.CreateFence(0).TryGetValue(out IFence? uploadFence))
        {
            return ErrorCode.Unknown;
        }

        m_uploadFence = uploadFence;

        return DoBatchUpload();
    }

    protected override void OnRender()
    {
        if (m_frameFenceValue > 0)
        {
            _ = m_frameFence!.Wait(m_frameFenceValue);
        }

        // POLLED, not waited on: the frame loop keeps running while the upload is still in
        // flight, which is the whole point of submitting it asynchronously.
        if (!m_uploadComplete && (m_uploadFence!.CompletedValue() >= m_uploadFenceValue))
        {
            m_uploadComplete = true;
            Console.WriteLine("Batch upload completed, so rendering is enabled");
        }

        if (!SwapChain!.AcquireNextImage().IsOk)
        {
            return;
        }

        float[] transform = [TotalTime, 0, 0, 0];
        fixed (float* at = transform)
        {
            Buffer.MemoryCopy(at, m_transformMapped, 16, 16);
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
            ClearValue = new ClearColor(0.05f, 0.05f, 0.08f, 1.0f),
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;

        // The pass runs either way, so the window is cleared and responsive while the upload is
        // still in flight. Only the DRAW waits for the data.
        if (m_uploadComplete)
        {
            pass.SetPipeline(m_pipeline);
            pass.SetBindGroup(0, m_bindGroup);
            pass.SetViewport(0, 0, Width, Height, 0, 1);
            pass.SetScissor(0, 0, Width, Height);
            pass.SetVertexBuffer(0, m_vertexBuffer, 0);
            pass.SetIndexBuffer(m_indexBuffer, IndexFormat.UInt16, 0);
            pass.DrawIndexed(6);
        }

        pass.End();

        encoder.TransitionTexture(SwapChain.CurrentTexture, ResourceState.RenderTarget,
            ResourceState.Present);

        ICommandBuffer commandBuffer = encoder.Finish()!;
        m_frameFenceValue++;
        ICommandBuffer[] buffers = [commandBuffer];
        GraphicsQueue!.SubmitFrame(buffers, SwapChain, m_frameFence!, m_frameFenceValue);
        _ = SwapChain.Present(GraphicsQueue);
        m_pool.DestroyEncoder(ref encoder);
    }

    protected override void OnShutdown()
    {
        if (m_uploadFence != null)
        {
            Device!.DestroyFence(ref m_uploadFence);
        }

        if (m_frameFence != null)
        {
            Device!.DestroyFence(ref m_frameFence);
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

        if (m_transformBuffer.IsValid)
        {
            Device!.DestroyBuffer(ref m_transformBuffer);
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

    /// Something expensive enough to be worth uploading rather than computing per frame.
    private static void GenerateFractal(Span<byte> pixels)
    {
        for (uint y = 0; y < TextureSize; y++)
        {
            for (uint x = 0; x < TextureSize; x++)
            {
                float cr = ((float)x / TextureSize * 3.0f) - 2.0f;
                float ci = ((float)y / TextureSize * 2.4f) - 1.2f;
                float zr = 0.0f;
                float zi = 0.0f;
                int iteration;
                for (iteration = 0; iteration < MaxIterations; iteration++)
                {
                    float nextR = (zr * zr) - (zi * zi) + cr;
                    float nextI = (2.0f * zr * zi) + ci;
                    zr = nextR;
                    zi = nextI;
                    if ((zr * zr) + (zi * zi) > 4.0f)
                    {
                        break;
                    }
                }

                uint at = ((y * TextureSize) + x) * 4;
                if (iteration == MaxIterations)
                {
                    // Inside the set: near black, so the boundary stands out.
                    pixels[(int)at + 0] = 10;
                    pixels[(int)at + 1] = 10;
                    pixels[(int)at + 2] = 30;
                    pixels[(int)at + 3] = 255;
                    continue;
                }

                float t = (float)iteration / MaxIterations;
                pixels[(int)at + 0] = (byte)((t * 200) + 55);
                pixels[(int)at + 1] = (byte)(t * t * 255);
                pixels[(int)at + 2] = (byte)(float.Sqrt(t) * 255);
                pixels[(int)at + 3] = 255;
            }
        }
    }

    private Result CreateResources()
    {
        BufferDesc vertexDesc = new BufferDesc
        {
            Size = 80,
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
            Size = 12,
            Usage = BufferUsage.Index | BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuOnly,
        };

        if (!Device.CreateBuffer(indexDesc).TryGetValue(out BufferHandle indexBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_indexBuffer = indexBuffer;

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = TextureSize,
            Height = TextureSize,
            MipLevelCount = 1,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
        };

        if (!Device.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
        {
            return ErrorCode.Unknown;
        }

        m_texture = texture;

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
            MinFilter = FilterMode.Linear,
            MagFilter = FilterMode.Linear,
        };

        if (!Device.CreateSampler(samplerDesc).TryGetValue(out SamplerHandle sampler))
        {
            return ErrorCode.Unknown;
        }

        m_sampler = sampler;

        BufferDesc transformDesc = new BufferDesc
        {
            Size = 256,
            Usage = BufferUsage.Uniform,
            Memory = MemoryLocation.CpuToGpu,
        };

        if (!Device.CreateBuffer(transformDesc).TryGetValue(out BufferHandle transformBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_transformBuffer = transformBuffer;
        m_transformMapped = Device.Map(m_transformBuffer);
        return Result.Ok;
    }

    private Result CreateBindings()
    {
        BindGroupLayoutEntry[] layoutEntries =
        [
            BindGroupLayoutEntry.SampledTexture(0, ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, ShaderStage.Fragment),
            BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Vertex),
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
            BindGroupEntry.TextureEntry(m_textureView),
            BindGroupEntry.SamplerEntry(m_sampler),
            BindGroupEntry.BufferEntry(m_transformBuffer, 0, 16),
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

        if (!Device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return ErrorCode.Unknown;
        }

        m_pipeline = pipeline;
        return Result.Ok;
    }

    /// Stages everything into one batch and submits it WITHOUT waiting.
    private Result DoBatchUpload()
    {
        if (!GraphicsQueue!.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return ErrorCode.Unknown;
        }

        try
        {
            float[] vertices =
            [
                -0.6f, 0.6f, 0.0f, 0.0f, 0.0f,
                0.6f, 0.6f, 0.0f, 1.0f, 0.0f,
                0.6f, -0.6f, 0.0f, 1.0f, 1.0f,
                -0.6f, -0.6f, 0.0f, 0.0f, 1.0f,
            ];

            batch!.WriteBuffer(m_vertexBuffer, 0, MemoryMarshal.AsBytes<float>(vertices));

            ushort[] indices = [0, 1, 2, 0, 2, 3];
            batch.WriteBuffer(m_indexBuffer, 0, MemoryMarshal.AsBytes<ushort>(indices));

            uint textureBytes = TextureSize * TextureSize * 4;
            byte[] pixels = new byte[textureBytes];
            GenerateFractal(pixels);

            TextureDataLayout layout = new TextureDataLayout
            {
                BytesPerRow = TextureSize * 4,
                RowsPerImage = TextureSize,
            };

            batch.WriteTexture(m_texture, pixels, layout,
                new Extent3D(TextureSize, TextureSize, 1));

            // ASYNCHRONOUS: this returns before the GPU has copied anything, and the fence is
            // what says when it has. The staging buffer stays alive because the batch owns it and
            // waits on the fence before freeing it.
            m_uploadFenceValue = 1;
            if (!batch.SubmitAsync(m_uploadFence!, m_uploadFenceValue).IsOk)
            {
                return ErrorCode.Unknown;
            }

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Batch upload submitted asynchronously (VB: 80B, IB: 12B, Tex: {textureBytes}B)"));
            return Result.Ok;
        }
        finally
        {
            GraphicsQueue.DestroyTransferBatch(ref batch);
        }
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using BatchUploadSample app = new BatchUploadSample();
        return app.Run(args);
    }
}
