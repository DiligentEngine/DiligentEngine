using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample011_MRT;

/// Multiple render targets: one pass writes colour and luminance at once, a second reads both back
/// and shows them side by side.
///
/// Two outputs from ONE fragment shader, which is what a deferred renderer's geometry pass does.
/// The composite pass is what proves both targets really were written.
internal sealed class MRTSample : SampleApp
{
    /// Two triangles, position then RGBA, one vertex per row. The second is translucent in its own
    /// right so the luminance target has something varied to show.
    private static readonly float[] Vertices =
    [
        -0.5f, -0.5f, 0.0f, 1.0f, 0.2f, 0.2f, 1.0f,
        0.5f, -0.5f, 0.0f, 1.0f, 0.2f, 0.2f, 1.0f,
        0.0f, 0.6f, 0.0f, 1.0f, 0.8f, 0.2f, 1.0f,
        -0.3f, -0.3f, 0.0f, 0.2f, 0.3f, 1.0f, 1.0f,
        0.7f, -0.1f, 0.0f, 0.2f, 0.3f, 1.0f, 1.0f,
        0.2f, 0.5f, 0.0f, 0.2f, 0.8f, 1.0f, 1.0f,
    ];

    private static readonly ushort[] Indices = [0, 1, 2, 3, 4, 5];

    private ShaderModuleHandle m_gbufferVertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_gbufferPixelShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_compositeVertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_compositePixelShader = ShaderModuleHandle.Invalid;
    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private BufferHandle m_indexBuffer = BufferHandle.Invalid;
    private SamplerHandle m_sampler = SamplerHandle.Invalid;
    private PipelineLayoutHandle m_gbufferPipelineLayout = PipelineLayoutHandle.Invalid;
    private PipelineLayoutHandle m_compositePipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_gbufferPipeline = RenderPipelineHandle.Invalid;
    private RenderPipelineHandle m_compositePipeline = RenderPipelineHandle.Invalid;
    private BindGroupLayoutHandle m_compositeLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupHandle m_compositeBindGroup = BindGroupHandle.Invalid;
    private TextureHandle m_colorTarget = TextureHandle.Invalid;
    private TextureHandle m_brightnessTarget = TextureHandle.Invalid;
    private TextureViewHandle m_colorTargetView = TextureViewHandle.Invalid;
    private TextureViewHandle m_brightnessTargetView = TextureViewHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample011 - MRT";

    protected override void OnResize(uint width, uint height) => CreateRenderTargets();

    protected override Result OnInit()
    {
        if (!LoadShader("Sample011_MRT/GBufShader.hlsl", Shaders.ShaderStage.Vertex, "VSMain",
            "GBufVS").TryGetValue(out ShaderModuleHandle gbufferVertex))
        {
            return ErrorCode.Unknown;
        }

        m_gbufferVertexShader = gbufferVertex;

        if (!LoadShader("Sample011_MRT/GBufShader.hlsl", Shaders.ShaderStage.Fragment, "PSMain",
            "GBufPS").TryGetValue(out ShaderModuleHandle gbufferPixel))
        {
            return ErrorCode.Unknown;
        }

        m_gbufferPixelShader = gbufferPixel;

        if (!LoadShader("Sample011_MRT/CompShader.hlsl", Shaders.ShaderStage.Vertex, "VSMain",
            "CompVS").TryGetValue(out ShaderModuleHandle compositeVertex))
        {
            return ErrorCode.Unknown;
        }

        m_compositeVertexShader = compositeVertex;

        if (!LoadShader("Sample011_MRT/CompShader.hlsl", Shaders.ShaderStage.Fragment, "PSMain",
            "CompPS").TryGetValue(out ShaderModuleHandle compositePixel))
        {
            return ErrorCode.Unknown;
        }

        m_compositePixelShader = compositePixel;

        if (!CreateBuffers().IsOk || !CreateGBufferPipeline().IsOk
            || !CreateCompositePipeline().IsOk)
        {
            return ErrorCode.Unknown;
        }

        CreateRenderTargets();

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

        RecordGBufferPass(encoder!);
        RecordCompositePass(encoder);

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

        if (m_compositeBindGroup.IsValid)
        {
            Device!.DestroyBindGroup(ref m_compositeBindGroup);
        }

        if (m_colorTargetView.IsValid)
        {
            Device!.DestroyTextureView(ref m_colorTargetView);
        }

        if (m_colorTarget.IsValid)
        {
            Device!.DestroyTexture(ref m_colorTarget);
        }

        if (m_brightnessTargetView.IsValid)
        {
            Device!.DestroyTextureView(ref m_brightnessTargetView);
        }

        if (m_brightnessTarget.IsValid)
        {
            Device!.DestroyTexture(ref m_brightnessTarget);
        }

        if (m_compositePipeline.IsValid)
        {
            Device!.DestroyRenderPipeline(ref m_compositePipeline);
        }

        if (m_gbufferPipeline.IsValid)
        {
            Device!.DestroyRenderPipeline(ref m_gbufferPipeline);
        }

        if (m_compositeLayout.IsValid)
        {
            Device!.DestroyBindGroupLayout(ref m_compositeLayout);
        }

        if (m_compositePipelineLayout.IsValid)
        {
            Device!.DestroyPipelineLayout(ref m_compositePipelineLayout);
        }

        if (m_gbufferPipelineLayout.IsValid)
        {
            Device!.DestroyPipelineLayout(ref m_gbufferPipelineLayout);
        }

        if (m_sampler.IsValid)
        {
            Device!.DestroySampler(ref m_sampler);
        }

        if (m_indexBuffer.IsValid)
        {
            Device!.DestroyBuffer(ref m_indexBuffer);
        }

        if (m_vertexBuffer.IsValid)
        {
            Device!.DestroyBuffer(ref m_vertexBuffer);
        }

        if (m_compositePixelShader.IsValid)
        {
            Device!.DestroyShaderModule(ref m_compositePixelShader);
        }

        if (m_compositeVertexShader.IsValid)
        {
            Device!.DestroyShaderModule(ref m_compositeVertexShader);
        }

        if (m_gbufferPixelShader.IsValid)
        {
            Device!.DestroyShaderModule(ref m_gbufferPixelShader);
        }

        if (m_gbufferVertexShader.IsValid)
        {
            Device!.DestroyShaderModule(ref m_gbufferVertexShader);
        }
    }

    /// The two offscreen targets and the bind group over them.
    ///
    /// The BIND GROUP is rebuilt alongside them: it names the views, so a resize that replaced the
    /// textures without it would leave it pointing at freed ones.
    private void CreateRenderTargets()
    {
        if (m_compositeBindGroup.IsValid)
        {
            Device!.DestroyBindGroup(ref m_compositeBindGroup);
        }

        if (m_colorTargetView.IsValid)
        {
            Device!.DestroyTextureView(ref m_colorTargetView);
        }

        if (m_colorTarget.IsValid)
        {
            Device!.DestroyTexture(ref m_colorTarget);
        }

        if (m_brightnessTargetView.IsValid)
        {
            Device!.DestroyTextureView(ref m_brightnessTargetView);
        }

        if (m_brightnessTarget.IsValid)
        {
            Device!.DestroyTexture(ref m_brightnessTarget);
        }

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Width,
            Height = Height,

            // Written as a target in the first pass and read as a texture in the second.
            Usage = TextureUsage.RenderTarget | TextureUsage.Sampled,
        };

        if (!Device!.CreateTexture(textureDesc).TryGetValue(out TextureHandle colorTarget))
        {
            return;
        }

        m_colorTarget = colorTarget;

        if (!Device.CreateTexture(textureDesc).TryGetValue(out TextureHandle brightnessTarget))
        {
            return;
        }

        m_brightnessTarget = brightnessTarget;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            MipLevelCount = 1,
            ArrayLayerCount = 1,
        };

        if (!Device.CreateTextureView(m_colorTarget, viewDesc)
            .TryGetValue(out TextureViewHandle colorView))
        {
            return;
        }

        m_colorTargetView = colorView;

        if (!Device.CreateTextureView(m_brightnessTarget, viewDesc)
            .TryGetValue(out TextureViewHandle brightView))
        {
            return;
        }

        m_brightnessTargetView = brightView;

        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(m_colorTargetView),
            BindGroupEntry.TextureEntry(m_brightnessTargetView),
            BindGroupEntry.SamplerEntry(m_sampler),
        ];

        BindGroupDesc groupDesc = new BindGroupDesc
        {
            Layout = m_compositeLayout,
            Entries = entries,
        };

        if (Device.CreateBindGroup(groupDesc).TryGetValue(out BindGroupHandle bindGroup))
        {
            m_compositeBindGroup = bindGroup;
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

        // Nearest and clamped: the composite samples the targets one to one, so filtering would
        // only blur what is meant to be an exact readback.
        SamplerDesc samplerDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Nearest,
            MagFilter = FilterMode.Nearest,
            AddressU = AddressMode.ClampToEdge,
            AddressV = AddressMode.ClampToEdge,
        };

        if (!Device.CreateSampler(samplerDesc).TryGetValue(out SamplerHandle sampler))
        {
            return ErrorCode.Unknown;
        }

        m_sampler = sampler;
        return Result.Ok;
    }

    private Result CreateGBufferPipeline()
    {
        if (!Device!.CreatePipelineLayout(new PipelineLayoutDesc())
            .TryGetValue(out PipelineLayoutHandle pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        m_gbufferPipelineLayout = pipelineLayout;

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

        // TWO targets, matching the fragment shader's two outputs. A pipeline declaring one would
        // not accept the shader.
        ColorTargetState[] targets =
        [
            new ColorTargetState
            {
                Format = TextureFormat.RGBA8Unorm, WriteMask = ColorWriteMask.All,
            },
            new ColorTargetState
            {
                Format = TextureFormat.RGBA8Unorm, WriteMask = ColorWriteMask.All,
            },
        ];

        RenderPipelineDesc desc = new RenderPipelineDesc();
        desc.Layout = m_gbufferPipelineLayout;
        desc.Vertex.Shader =
            new ProgrammableStage(m_gbufferVertexShader, "VSMain", ShaderStage.Vertex);
        desc.Vertex.Buffers = buffers;
        desc.Fragment = new FragmentState
        {
            Shader = new ProgrammableStage(m_gbufferPixelShader, "PSMain",
                ShaderStage.Fragment),
            Targets = targets,
        };

        if (!Device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return ErrorCode.Unknown;
        }

        m_gbufferPipeline = pipeline;
        return Result.Ok;
    }

    private Result CreateCompositePipeline()
    {
        BindGroupLayoutEntry[] layoutEntries =
        [
            BindGroupLayoutEntry.SampledTexture(0, ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(1, ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, ShaderStage.Fragment),
        ];

        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc { Entries = layoutEntries };
        if (!Device!.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle layout))
        {
            return ErrorCode.Unknown;
        }

        m_compositeLayout = layout;

        BindGroupLayoutHandle[] layouts = [m_compositeLayout];
        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
        };

        if (!Device.CreatePipelineLayout(pipelineLayoutDesc)
            .TryGetValue(out PipelineLayoutHandle pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        m_compositePipelineLayout = pipelineLayout;

        ColorTargetState colorTarget = new ColorTargetState { Format = SwapChain!.Format };
        ColorTargetState[] targets = [colorTarget];

        // NO vertex buffers: the fullscreen triangle is generated from the vertex index.
        RenderPipelineDesc desc = new RenderPipelineDesc();
        desc.Layout = m_compositePipelineLayout;
        desc.Vertex.Shader =
            new ProgrammableStage(m_compositeVertexShader, "VSMain", ShaderStage.Vertex);
        desc.Fragment = new FragmentState
        {
            Shader = new ProgrammableStage(m_compositePixelShader, "PSMain",
                ShaderStage.Fragment),
            Targets = targets,
        };

        if (!Device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return ErrorCode.Unknown;
        }

        m_compositePipeline = pipeline;
        return Result.Ok;
    }

    private void RecordGBufferPass(ICommandEncoder encoder)
    {
        encoder.TransitionTexture(m_colorTarget, ResourceState.Undefined,
            ResourceState.RenderTarget);
        encoder.TransitionTexture(m_brightnessTarget, ResourceState.Undefined,
            ResourceState.RenderTarget);

        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = m_colorTargetView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = new ClearColor(0.1f, 0.1f, 0.15f, 1.0f),
        };

        ColorAttachment brightnessAttachment = new ColorAttachment
        {
            View = m_brightnessTargetView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = ClearColor.Black,
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);
        passDesc.ColorAttachments.Add(brightnessAttachment);

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;
        pass.SetPipeline(m_gbufferPipeline);
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);
        pass.SetVertexBuffer(0, m_vertexBuffer, 0);
        pass.SetIndexBuffer(m_indexBuffer, IndexFormat.UInt16, 0);
        pass.DrawIndexed(6);
        pass.End();

        // From written to readable, which is what the second pass needs and what the first pass's
        // targets are not yet.
        encoder.TransitionTexture(m_colorTarget, ResourceState.RenderTarget,
            ResourceState.ShaderRead);
        encoder.TransitionTexture(m_brightnessTarget, ResourceState.RenderTarget,
            ResourceState.ShaderRead);
    }

    private void RecordCompositePass(ICommandEncoder encoder)
    {
        encoder.TransitionTexture(SwapChain!.CurrentTexture, ResourceState.Undefined,
            ResourceState.RenderTarget);

        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = SwapChain.CurrentTextureView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = ClearColor.Black,
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;
        pass.SetPipeline(m_compositePipeline);
        pass.SetBindGroup(0, m_compositeBindGroup);
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);

        // Three vertices and no buffer: the shader builds a triangle that covers the screen out of
        // the vertex index alone.
        pass.Draw(3);
        pass.End();
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using MRTSample app = new MRTSample();
        return app.Run(args);
    }
}
