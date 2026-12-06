using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample030_RenderBundles;

/// A triangle recorded into a RENDER BUNDLE and executed from a pass.
///
/// A bundle is a reusable piece of a pass: the draws are recorded once and then replayed without
/// re-issuing each command. A pass that executes bundles declares that its body comes from them,
/// which is what lets a backend implement them as secondary command buffers.
internal sealed class RenderBundlesSample : SampleApp
{
    private static readonly float[] VertexData =
    [
        0.0f, 0.5f, 0.0f, 1.0f, 0.0f, 0.0f,
        0.5f, -0.5f, 0.0f, 0.0f, 1.0f, 0.0f,
        -0.5f, -0.5f, 0.0f, 0.0f, 0.0f, 1.0f,
    ];

    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private BindGroupLayoutHandle m_bindGroupLayout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample030 - Render Bundles";

    protected override Result OnInit()
    {
        if (!LoadShader("Sample030_RenderBundles/Shader.hlsl", Shaders.ShaderStage.Vertex,
            "VSMain", "BundleVS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample030_RenderBundles/Shader.hlsl", Shaders.ShaderStage.Fragment,
            "PSMain", "BundlePS").TryGetValue(out ShaderModuleHandle pixelShader))
        {
            return ErrorCode.Unknown;
        }

        m_pixelShader = pixelShader;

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

        if (!GraphicsQueue!.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return ErrorCode.Unknown;
        }

        batch!.WriteBuffer(m_vertexBuffer, 0, MemoryMarshal.AsBytes<float>(VertexData));
        _ = batch.Submit();
        GraphicsQueue.DestroyTransferBatch(ref batch);

        if (!CreatePipeline().IsOk)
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

        // The bundle declares the formats and size it will be replayed against, because a backend
        // recording it as a secondary buffer has to know them BEFORE the pass it will run inside
        // has begun.
        RenderBundleDesc bundleDesc = new RenderBundleDesc
        {
            ColorFormatCount = 1,
            Width = Width,
            Height = Height,
            Label = "TriangleBundle",
        };

        bundleDesc.ColorFormats[0] = SwapChain.Format;

        IRenderBundle? bundle = null;
        IRenderBundleEncoder? bundleEncoder = encoder.CreateRenderBundleEncoder(bundleDesc);
        if (bundleEncoder != null)
        {
            bundleEncoder.SetPipeline(m_pipeline);
            bundleEncoder.SetVertexBuffer(0, m_vertexBuffer, 0);
            bundleEncoder.Draw(3);
            bundle = bundleEncoder.Finish();
        }

        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = SwapChain.CurrentTextureView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = new ClearColor(0.1f, 0.1f, 0.15f, 1.0f),
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);

        // The pass body comes from BUNDLES rather than from inline commands, which the pass has to
        // declare up front.
        passDesc.Contents = RenderPassContents.SecondaryCommandBuffers;

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;

        // Viewport and scissor still come from the PASS: a bundle inherits no dynamic state, so
        // setting them inside it would not carry.
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);
        if (bundle != null)
        {
            IRenderBundle[] bundles = [bundle];
            pass.ExecuteBundles(bundles);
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

        if (m_bindGroupLayout.IsValid)
        {
            Device!.DestroyBindGroupLayout(ref m_bindGroupLayout);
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

    private Result CreatePipeline()
    {
        BindGroupLayoutDesc bindGroupLayoutDesc = new BindGroupLayoutDesc();
        if (!Device!.CreateBindGroupLayout(bindGroupLayoutDesc)
            .TryGetValue(out BindGroupLayoutHandle bindGroupLayout))
        {
            return ErrorCode.Unknown;
        }

        m_bindGroupLayout = bindGroupLayout;

        BindGroupLayoutHandle[] layouts = [m_bindGroupLayout];
        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
        };

        if (!Device.CreatePipelineLayout(pipelineLayoutDesc)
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
                Format = VertexFormat.Float32x3, Offset = 12, ShaderLocation = 1,
            },
        ];

        VertexBufferLayout vertexLayout = new VertexBufferLayout
        {
            Stride = 24,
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
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;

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
        using RenderBundlesSample app = new RenderBundlesSample();
        return app.Run(args);
    }
}
