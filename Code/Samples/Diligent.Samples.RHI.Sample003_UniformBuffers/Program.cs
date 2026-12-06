using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample003_UniformBuffers;

/// A rotating cube: a uniform buffer for the matrix, push constants for a tint, and a depth buffer
/// so the far faces do not draw over the near ones.
internal sealed unsafe class UniformBufferSample : SampleApp
{
    /// One 4x4 of floats.
    private const ulong UniformSize = 64;

    /// Eight corners, each with its own colour so the faces are distinguishable.
    private static readonly float[] CubeVertices =
    [
        -0.5f, -0.5f, -0.5f, 1, 0, 0,
        0.5f, -0.5f, -0.5f, 0, 1, 0,
        0.5f, 0.5f, -0.5f, 0, 0, 1,
        -0.5f, 0.5f, -0.5f, 1, 1, 0,
        -0.5f, -0.5f, 0.5f, 1, 0, 1,
        0.5f, -0.5f, 0.5f, 0, 1, 1,
        0.5f, 0.5f, 0.5f, 1, 1, 1,
        -0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f,
    ];

    private static readonly ushort[] CubeIndices =
    [
        0, 2, 1, 0, 3, 2,
        4, 5, 6, 4, 6, 7,
        4, 7, 3, 4, 3, 0,
        1, 2, 6, 1, 6, 5,
        3, 7, 6, 3, 6, 2,
        4, 0, 1, 4, 1, 5,
    ];

    private readonly DepthBuffer m_depthBuffer = new DepthBuffer();

    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private BufferHandle m_indexBuffer = BufferHandle.Invalid;
    private BufferHandle m_uniformBuffer = BufferHandle.Invalid;
    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private BindGroupLayoutHandle m_bindGroupLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupHandle m_bindGroup = BindGroupHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;
    private void* m_uniformMapped;

    protected override string Title => "Sample003 - Rotating Cube (Uniform Buffers)";

    protected override void OnResize(uint width, uint height) =>
        _ = m_depthBuffer.Recreate(Device!, width, height);

    protected override Result OnInit()
    {
        if (!LoadShader("Sample003_UniformBuffers/Shader.hlsl", Shaders.ShaderStage.Vertex,
            "VSMain", "CubeVS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample003_UniformBuffers/Shader.hlsl", Shaders.ShaderStage.Fragment,
            "PSMain", "CubePS").TryGetValue(out ShaderModuleHandle pixelShader))
        {
            return ErrorCode.Unknown;
        }

        m_pixelShader = pixelShader;

        if (!CreateBuffers().IsOk || !CreateBindings().IsOk)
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
        pass.SetBindGroup(0, m_bindGroup);

        float pulse = (float.Sin(TotalTime * 2.0f) * 0.3f) + 0.7f;
        float[] tint = [pulse, pulse, pulse, 1.0f];
        fixed (float* at = tint)
        {
            pass.SetPushConstants(ShaderStage.Vertex | ShaderStage.Fragment, 0, 16, at);
        }

        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);
        pass.SetVertexBuffer(0, m_vertexBuffer, 0);
        pass.SetIndexBuffer(m_indexBuffer, IndexFormat.UInt16, 0);
        pass.DrawIndexed(36);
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

    private Result CreateBuffers()
    {
        BufferDesc vertexDesc = new BufferDesc
        {
            Size = (ulong)(sizeof(float) * CubeVertices.Length),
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
            Size = (ulong)(sizeof(ushort) * CubeIndices.Length),
            Usage = BufferUsage.Index | BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuOnly,
        };

        if (!Device.CreateBuffer(indexDesc).TryGetValue(out BufferHandle indexBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_indexBuffer = indexBuffer;

        // CpuToGpu and PERSISTENTLY mapped: the matrix changes every frame, so a staging copy per
        // frame would cost more than the slower memory does.
        BufferDesc uniformDesc = new BufferDesc
        {
            Size = UniformSize,
            Usage = BufferUsage.Uniform,
            Memory = MemoryLocation.CpuToGpu,
        };

        if (!Device.CreateBuffer(uniformDesc).TryGetValue(out BufferHandle uniformBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_uniformBuffer = uniformBuffer;
        m_uniformMapped = Device.Map(m_uniformBuffer);

        if (!GraphicsQueue!.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return ErrorCode.Unknown;
        }

        batch!.WriteBuffer(m_vertexBuffer, 0, MemoryMarshal.AsBytes<float>(CubeVertices));
        batch.WriteBuffer(m_indexBuffer, 0, MemoryMarshal.AsBytes<ushort>(CubeIndices));
        _ = batch.Submit();
        GraphicsQueue.DestroyTransferBatch(ref batch);
        return Result.Ok;
    }

    private Result CreateBindings()
    {
        BindGroupLayoutEntry[] layoutEntries =
        [
            BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Vertex | ShaderStage.Fragment),
        ];

        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc { Entries = layoutEntries };
        if (!Device!.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle bindGroupLayout))
        {
            return ErrorCode.Unknown;
        }

        m_bindGroupLayout = bindGroupLayout;

        BindGroupEntry[] entries =
            [BindGroupEntry.BufferEntry(m_uniformBuffer, 0, UniformSize)];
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

        // Sixteen bytes for the tint, which is small enough to travel with the command rather
        // than through a buffer.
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
                Format = VertexFormat.Float32x3, Offset = 12, ShaderLocation = 1,
            },
        ];

        VertexBufferLayout vertexLayout = new VertexBufferLayout
        {
            Stride = 24,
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

        // Clockwise front faces with back face culling, which is what the index winding above
        // describes.
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.FrontFace = FrontFace.CW;
        desc.Primitive.CullMode = CullMode.Back;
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

    /// Writes this frame's matrix straight into the mapped buffer.
    ///
    /// Row vector convention throughout, so the model, view and projection multiply in that order
    /// and the shader declares the matrix row_major.
    private void UpdateUniforms()
    {
        float aspect = (float)Width / Height;
        float angle = TotalTime * 1.2f;

        Float4x4 model = Float4x4.RotationY(angle) * Float4x4.RotationX(angle * 0.7f);
        Float4x4 view = Float4x4.LookAtRH(new Float3(0, 1.5f, -3), new Float3(0, 0, 0),
            new Float3(0, 1, 0));
        Float4x4 projection = Float4x4.PerspectiveFovRH(Core.Math.DegreesToRadians(45.0f), aspect,
            0.1f, 100.0f);
        Float4x4 mvp = model * view * projection;

        Buffer.MemoryCopy(&mvp, m_uniformMapped, (long)UniformSize, (long)UniformSize);
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using UniformBufferSample app = new UniformBufferSample();
        return app.Run(args);
    }
}
