using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample005_BindGroups;

/// A grid of lit cubes drawn from two bind groups: one shared, one per object.
///
/// The per object set uses a DYNAMIC OFFSET, so sixteen draws share one buffer and one bind group
/// and only the offset changes between them. That is the pattern a real renderer uses for per draw
/// data.
internal sealed unsafe class BindGroupSample : SampleApp
{
    private const int Grid = 4;
    private const int ObjectCount = Grid * Grid;

    /// DX12's constant buffer view alignment, which is the larger of the two backends'
    /// requirements and so the one that works on both.
    private const uint ObjectStride = 256;

    /// Twenty four vertices rather than eight: each face needs its own normal, so corners cannot
    /// be shared.
    private static readonly float[] CubeVertices =
    [
        -0.5f, -0.5f, -0.5f, 0, 0, -1, 0.5f, -0.5f, -0.5f, 0, 0, -1,
        0.5f, 0.5f, -0.5f, 0, 0, -1, -0.5f, 0.5f, -0.5f, 0, 0, -1,
        0.5f, -0.5f, 0.5f, 0, 0, 1, -0.5f, -0.5f, 0.5f, 0, 0, 1,
        -0.5f, 0.5f, 0.5f, 0, 0, 1, 0.5f, 0.5f, 0.5f, 0, 0, 1,
        -0.5f, -0.5f, 0.5f, -1, 0, 0, -0.5f, -0.5f, -0.5f, -1, 0, 0,
        -0.5f, 0.5f, -0.5f, -1, 0, 0, -0.5f, 0.5f, 0.5f, -1, 0, 0,
        0.5f, -0.5f, -0.5f, 1, 0, 0, 0.5f, -0.5f, 0.5f, 1, 0, 0,
        0.5f, 0.5f, 0.5f, 1, 0, 0, 0.5f, 0.5f, -0.5f, 1, 0, 0,
        -0.5f, 0.5f, -0.5f, 0, 1, 0, 0.5f, 0.5f, -0.5f, 0, 1, 0,
        0.5f, 0.5f, 0.5f, 0, 1, 0, -0.5f, 0.5f, 0.5f, 0, 1, 0,
        -0.5f, -0.5f, 0.5f, 0, -1, 0, 0.5f, -0.5f, 0.5f, 0, -1, 0,
        0.5f, -0.5f, -0.5f, 0, -1, 0, -0.5f, -0.5f, -0.5f, 0, -1, 0,
    ];

    private static readonly ushort[] CubeIndices =
    [
        0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7,
        8, 9, 10, 8, 10, 11, 12, 13, 14, 12, 14, 15,
        16, 17, 18, 16, 18, 19, 20, 21, 22, 20, 22, 23,
    ];

    private static readonly float[] Colors =
    [
        1, 0.3f, 0.3f, 1, 0.3f, 1, 0.3f, 1, 0.3f, 0.3f, 1, 1, 1, 1, 0.3f, 1,
        1, 0.3f, 1, 1, 0.3f, 1, 1, 1, 1, 0.6f, 0.2f, 1, 0.6f, 0.2f, 1, 1,
        0.2f, 0.8f, 0.6f, 1, 0.8f, 0.8f, 0.8f, 1, 0.5f, 0.3f, 0.1f, 1, 0.9f, 0.5f, 0.7f, 1,
        0.4f, 0.7f, 0.2f, 1, 0.2f, 0.4f, 0.8f, 1, 0.8f, 0.4f, 0.4f, 1, 0.6f, 0.6f, 0.3f, 1,
    ];

    private readonly DepthBuffer m_depthBuffer = new DepthBuffer();

    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private BufferHandle m_indexBuffer = BufferHandle.Invalid;
    private BufferHandle m_globalUniforms = BufferHandle.Invalid;
    private BufferHandle m_objectUniforms = BufferHandle.Invalid;
    private void* m_globalMapped;
    private void* m_objectMapped;
    private BindGroupLayoutHandle m_globalLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupLayoutHandle m_objectLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupHandle m_globalBindGroup = BindGroupHandle.Invalid;
    private BindGroupHandle m_objectBindGroup = BindGroupHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample005 - Multiple Bind Groups";

    protected override void OnResize(uint width, uint height) =>
        _ = m_depthBuffer.Recreate(Device!, width, height);

    protected override Result OnInit()
    {
        if (!LoadShader("Sample005_BindGroups/Shader.hlsl", Shaders.ShaderStage.Vertex, "VSMain",
            "VS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample005_BindGroups/Shader.hlsl", Shaders.ShaderStage.Fragment,
            "PSMain", "PS").TryGetValue(out ShaderModuleHandle pixelShader))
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
            ClearValue = new ClearColor(0.08f, 0.08f, 0.12f, 1.0f),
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
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);
        pass.SetVertexBuffer(0, m_vertexBuffer, 0);
        pass.SetIndexBuffer(m_indexBuffer, IndexFormat.UInt16, 0);

        // Bound ONCE: it does not change between objects, which is the whole reason the shared
        // data is its own set.
        pass.SetBindGroup(0, m_globalBindGroup);

        for (int i = 0; i < ObjectCount; i++)
        {
            uint dynamicOffset = (uint)i * ObjectStride;
            pass.SetBindGroup(1, m_objectBindGroup, new ReadOnlySpan<uint>(&dynamicOffset, 1));
            pass.DrawIndexed(36);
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

        if (m_objectBindGroup.IsValid)
        {
            Device!.DestroyBindGroup(ref m_objectBindGroup);
        }

        if (m_globalBindGroup.IsValid)
        {
            Device!.DestroyBindGroup(ref m_globalBindGroup);
        }

        if (m_objectLayout.IsValid)
        {
            Device!.DestroyBindGroupLayout(ref m_objectLayout);
        }

        if (m_globalLayout.IsValid)
        {
            Device!.DestroyBindGroupLayout(ref m_globalLayout);
        }

        if (m_objectUniforms.IsValid)
        {
            Device!.DestroyBuffer(ref m_objectUniforms);
        }

        if (m_globalUniforms.IsValid)
        {
            Device!.DestroyBuffer(ref m_globalUniforms);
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

        if (!GraphicsQueue!.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return ErrorCode.Unknown;
        }

        batch!.WriteBuffer(m_vertexBuffer, 0, MemoryMarshal.AsBytes<float>(CubeVertices));
        batch.WriteBuffer(m_indexBuffer, 0, MemoryMarshal.AsBytes<ushort>(CubeIndices));
        _ = batch.Submit();
        GraphicsQueue.DestroyTransferBatch(ref batch);

        BufferDesc globalDesc = new BufferDesc
        {
            Size = 256,
            Usage = BufferUsage.Uniform,
            Memory = MemoryLocation.CpuToGpu,
        };

        if (!Device.CreateBuffer(globalDesc).TryGetValue(out BufferHandle globalBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_globalUniforms = globalBuffer;
        m_globalMapped = Device.Map(m_globalUniforms);

        // One buffer for every object, sliced by the dynamic offset.
        BufferDesc objectDesc = new BufferDesc
        {
            Size = (ulong)ObjectCount * ObjectStride,
            Usage = BufferUsage.Uniform,
            Memory = MemoryLocation.CpuToGpu,
        };

        if (!Device.CreateBuffer(objectDesc).TryGetValue(out BufferHandle objectBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_objectUniforms = objectBuffer;
        m_objectMapped = Device.Map(m_objectUniforms);
        return Result.Ok;
    }

    private Result CreateBindings()
    {
        // Set 0: what every object shares.
        BindGroupLayoutEntry[] globalEntries =
            [BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Vertex)];
        BindGroupLayoutDesc globalLayoutDesc =
            new BindGroupLayoutDesc { Entries = globalEntries };
        if (!Device!.CreateBindGroupLayout(globalLayoutDesc)
            .TryGetValue(out BindGroupLayoutHandle globalLayout))
        {
            return ErrorCode.Unknown;
        }

        m_globalLayout = globalLayout;

        BindGroupEntry[] globalBindings = [BindGroupEntry.BufferEntry(m_globalUniforms, 0, 64)];
        BindGroupDesc globalGroupDesc = new BindGroupDesc
        {
            Layout = m_globalLayout,
            Entries = globalBindings,
        };

        if (!Device.CreateBindGroup(globalGroupDesc)
            .TryGetValue(out BindGroupHandle globalBindGroup))
        {
            return ErrorCode.Unknown;
        }

        m_globalBindGroup = globalBindGroup;

        // Set 1: per object, and DYNAMIC, which is what lets one bind group serve every draw with
        // only the offset changing.
        BindGroupLayoutEntry objectEntry =
            BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Vertex | ShaderStage.Fragment);
        objectEntry.HasDynamicOffset = true;
        BindGroupLayoutEntry[] objectEntries = [objectEntry];
        BindGroupLayoutDesc objectLayoutDesc =
            new BindGroupLayoutDesc { Entries = objectEntries };
        if (!Device.CreateBindGroupLayout(objectLayoutDesc)
            .TryGetValue(out BindGroupLayoutHandle objectLayout))
        {
            return ErrorCode.Unknown;
        }

        m_objectLayout = objectLayout;

        // The size is ONE slice, not the whole buffer: the offset picks which slice.
        BindGroupEntry[] objectBindings =
            [BindGroupEntry.BufferEntry(m_objectUniforms, 0, ObjectStride)];
        BindGroupDesc objectGroupDesc = new BindGroupDesc
        {
            Layout = m_objectLayout,
            Entries = objectBindings,
        };

        if (!Device.CreateBindGroup(objectGroupDesc)
            .TryGetValue(out BindGroupHandle objectBindGroup))
        {
            return ErrorCode.Unknown;
        }

        m_objectBindGroup = objectBindGroup;
        return Result.Ok;
    }

    private Result CreatePipeline()
    {
        BindGroupLayoutHandle[] layouts = [m_globalLayout, m_objectLayout];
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

    private void UpdateUniforms()
    {
        float aspect = (float)Width / Height;
        float cameraAngle = TotalTime * 0.3f;
        const float cameraDistance = 8.0f;
        Float4x4 view = Float4x4.LookAtRH(
            new Float3(float.Sin(cameraAngle) * cameraDistance, 5.0f,
                -float.Cos(cameraAngle) * cameraDistance),
            new Float3(0, 0, 0), new Float3(0, 1, 0));
        Float4x4 projection = Float4x4.PerspectiveFovRH(Core.Math.DegreesToRadians(45.0f),
            aspect, 0.1f, 100.0f);
        Float4x4 viewProjection = view * projection;
        Buffer.MemoryCopy(&viewProjection, m_globalMapped, 64, 64);

        const float spacing = 2.0f;
        const float half = (Grid - 1) * spacing * 0.5f;
        for (int row = 0; row < Grid; row++)
        {
            for (int column = 0; column < Grid; column++)
            {
                int index = (row * Grid) + column;

                // Each spins at its own rate, so a per object buffer that failed to advance would
                // show as a frozen cube rather than a frozen grid.
                Float4x4 model = Float4x4.RotationY(TotalTime * (0.5f + (index * 0.1f)));

                // Row vector convention puts the translation in the last ROW.
                model.M[3][0] = (column * spacing) - half;
                model.M[3][1] = 0;
                model.M[3][2] = (row * spacing) - half;

                byte* destination = (byte*)m_objectMapped + (index * ObjectStride);
                Buffer.MemoryCopy(&model, destination, 64, 64);
                fixed (float* colour = &Colors[index * 4])
                {
                    Buffer.MemoryCopy(colour, destination + 64, 16, 16);
                }
            }
        }
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using BindGroupSample app = new BindGroupSample();
        return app.Run(args);
    }
}
