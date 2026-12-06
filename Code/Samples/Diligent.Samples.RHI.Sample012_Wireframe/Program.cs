using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample012_Wireframe;

/// An icosahedron drawn as wireframe.
///
/// Wireframe is a FILL MODE on the pipeline rather than different geometry, and it is an optional
/// device feature: a backend without it silently draws solid, which is why the shape is one with
/// obvious internal edges.
internal sealed unsafe class WireframeSample : SampleApp
{
    /// Twelve triangles' worth of shared corners.
    private const uint IndexCount = 60;

    private readonly DepthBuffer m_depthBuffer = new DepthBuffer();

    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private BufferHandle m_indexBuffer = BufferHandle.Invalid;
    private BufferHandle m_uniformBuffer = BufferHandle.Invalid;
    private void* m_uniformMapped;
    private BindGroupLayoutHandle m_bindGroupLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupHandle m_bindGroup = BindGroupHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample012 - Wireframe";

    /// Wireframe is not universal, so the device is asked for it explicitly. A device without it
    /// refuses here rather than quietly drawing solid.
    protected override DeviceFeatures RequiredFeatures
    {
        get
        {
            DeviceFeatures features = new DeviceFeatures
            {
                FillModeWireframe = true,
            };
            return features;
        }
    }

    protected override void OnResize(uint width, uint height) =>
        _ = m_depthBuffer.Recreate(Device!, width, height);

    protected override Result OnInit()
    {
        // Checked as well as requested, the way Sample013 checks border sampling: a backend that
        // ignored the request would otherwise fail later at pipeline creation with nothing
        // explaining why. WebGPU is that backend: core WebGPU has no polygon mode at all, so a
        // wireframe fill is refused rather than quietly filled.
        if (!Device!.Features.FillModeWireframe)
        {
            Console.Error.WriteLine("Sample012: this device does not support wireframe fill");
            return ErrorCode.NotSupported;
        }

        if (!LoadShader("Sample012_Wireframe/Shader.hlsl", Shaders.ShaderStage.Vertex, "VSMain",
            "VS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample012_Wireframe/Shader.hlsl", Shaders.ShaderStage.Fragment,
            "PSMain", "PS").TryGetValue(out ShaderModuleHandle pixelShader))
        {
            return ErrorCode.Unknown;
        }

        m_pixelShader = pixelShader;

        if (!CreateGeometry().IsOk || !CreateBindings().IsOk)
        {
            return ErrorCode.Unknown;
        }

        _ = m_depthBuffer.Recreate(Device, Width, Height);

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

        UpdateUniforms();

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
            ClearValue = new ClearColor(0.05f, 0.05f, 0.08f, 1.0f),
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
        pass.SetBindGroup(0, m_bindGroup);
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);
        pass.SetVertexBuffer(0, m_vertexBuffer, 0);
        pass.SetIndexBuffer(m_indexBuffer, IndexFormat.UInt16, 0);
        pass.DrawIndexed(IndexCount);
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

        if (m_bindGroup.IsValid)
        {
            Device!.DestroyBindGroup(ref m_bindGroup);
        }

        if (m_bindGroupLayout.IsValid)
        {
            Device!.DestroyBindGroupLayout(ref m_bindGroupLayout);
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

    private Result CreateGeometry()
    {
        // The twelve corners sit on three orthogonal golden rectangles, which is what makes every
        // edge the same length.
        float t = (1.0f + float.Sqrt(5.0f)) / 2.0f;
        float s = 1.0f / float.Sqrt(1.0f + (t * t));
        float a = s;
        float b = t * s;

        float[] vertices =
        [
            -a, b, 0.0f, 1.0f, 0.3f, 0.3f, 1.0f,
            a, b, 0.0f, 0.3f, 1.0f, 0.3f, 1.0f,
            -a, -b, 0.0f, 0.3f, 0.3f, 1.0f, 1.0f,
            a, -b, 0.0f, 1.0f, 1.0f, 0.3f, 1.0f,
            0.0f, -a, b, 1.0f, 0.3f, 1.0f, 1.0f,
            0.0f, a, b, 0.3f, 1.0f, 1.0f, 1.0f,
            0.0f, -a, -b, 1.0f, 0.6f, 0.3f, 1.0f,
            0.0f, a, -b, 0.6f, 0.3f, 1.0f, 1.0f,
            b, 0.0f, -a, 0.3f, 1.0f, 0.6f, 1.0f,
            b, 0.0f, a, 1.0f, 0.6f, 0.6f, 1.0f,
            -b, 0.0f, -a, 0.6f, 1.0f, 0.3f, 1.0f,
            -b, 0.0f, a, 0.6f, 0.3f, 0.6f, 1.0f,
        ];

        ushort[] indices =
        [
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
            1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
            4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        ];

        BufferDesc vertexDesc = new BufferDesc
        {
            Size = (ulong)(sizeof(float) * vertices.Length),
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
            Size = (ulong)(sizeof(ushort) * indices.Length),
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

        batch!.WriteBuffer(m_vertexBuffer, 0, MemoryMarshal.AsBytes<float>(vertices));
        batch.WriteBuffer(m_indexBuffer, 0, MemoryMarshal.AsBytes<ushort>(indices));

        // BLOCKING, which mattered in the Beef: the arrays were on the stack and went out of
        // scope the moment this returned. Here they are managed arrays, so the GC would keep them
        // alive, but the blocking submit is kept because the upload has to be done before the
        // first frame draws from the buffers either way.
        _ = batch.Submit();
        GraphicsQueue.DestroyTransferBatch(ref batch);
        return Result.Ok;
    }

    private Result CreateBindings()
    {
        BufferDesc uniformDesc = new BufferDesc
        {
            Size = 256,
            Usage = BufferUsage.Uniform,
            Memory = MemoryLocation.CpuToGpu,
        };

        if (!Device!.CreateBuffer(uniformDesc).TryGetValue(out BufferHandle uniformBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_uniformBuffer = uniformBuffer;
        m_uniformMapped = Device.Map(m_uniformBuffer);

        BindGroupLayoutEntry[] layoutEntries =
            [BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Vertex)];
        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc { Entries = layoutEntries };
        if (!Device.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle layout))
        {
            return ErrorCode.Unknown;
        }

        m_bindGroupLayout = layout;

        BindGroupEntry[] entries = [BindGroupEntry.BufferEntry(m_uniformBuffer, 0, 64)];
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
                Format = VertexFormat.Float32x4, Offset = 12, ShaderLocation = 1,
            },
        ];

        VertexBufferLayout vertexLayout = new VertexBufferLayout
        {
            Stride = 28,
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

        // Wireframe, and NO culling: the far side's edges are half the point of a wireframe, so
        // culling them would hide it.
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.FrontFace = FrontFace.CCW;
        desc.Primitive.CullMode = CullMode.None;
        desc.Primitive.FillMode = FillMode.Wireframe;

        // Depth is TESTED but not written: with no culling the edges overlap constantly, and
        // writing depth would let a near edge erase a far one that shares a pixel.
        desc.DepthStencil = new DepthStencilState
        {
            Format = TextureFormat.Depth24PlusStencil8,
            DepthCompare = Depth.NearerOrEqual,
            DepthWriteEnabled = false,
        };

        if (!Device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return ErrorCode.Unknown;
        }

        m_pipeline = pipeline;
        return Result.Ok;
    }

    private void UpdateUniforms()
    {
        float aspect = (float)Width / Height;
        Float4x4 model = Float4x4.RotationY(TotalTime * 0.8f);

        // The view is written out rather than built from LookAt, to show what it is: the INVERSE
        // of the camera's transform, so a camera three units along +Z becomes a translation of -3.
        // A right handed projection needs geometry at negative view z.
        Float4x4 view = Float4x4.Identity();
        view.M[3][2] = -3.0f;

        Float4x4 projection = Float4x4.PerspectiveFovRH(Core.Math.DegreesToRadians(45.0f),
            aspect, 0.1f, 100.0f);
        Float4x4 mvp = model * view * projection;
        Buffer.MemoryCopy(&mvp, m_uniformMapped, 64, 64);
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using WireframeSample app = new WireframeSample();
        return app.Run(args);
    }
}
