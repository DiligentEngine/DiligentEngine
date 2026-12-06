using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample026_DynamicOffsets;

/// One object's slice of the shared uniform buffer.
///
/// Padded to 256 bytes because that is the alignment a dynamic offset must satisfy on DX12, which
/// is the stricter of the two backends. The padding is what makes the offsets legal, not the data.
[StructLayout(LayoutKind.Sequential)]
internal struct ObjectData
{
    /// Four floats, as an InlineArray: the Beef's `float[4]` is a VALUE array inside the struct,
    /// and a C# `float[]` would make this hold a reference and lose the 256 byte layout the
    /// dynamic offset alignment depends on.
    [InlineArray(4)]
    public struct Float4
    {
        private float _element0;
    }

    /// The 56 floats of padding, the same way.
    [InlineArray(56)]
    public struct Float56
    {
        private float _element0;
    }

    public Float4 TintColor;
    public Float4 OffsetScale;
    public Float56 Padding;
}

/// Four quads reading four slices of ONE uniform buffer, over a blend whose factor is a per frame
/// constant.
///
/// Two things at once: a dynamic offset moving the window into the buffer between draws, and a
/// blend constant that is pipeline state changed by a command rather than by rebuilding the
/// pipeline.
internal sealed unsafe class DynamicOffsetSample : SampleApp
{
    private const int ObjectCount = 4;
    private const uint ObjectStride = 256;

    /// A unit quad, positions only. Everything that differs between the four comes from the
    /// uniform buffer.
    private static readonly float[] Vertices =
    [
        -0.5f, -0.5f, 0.5f,
        0.5f, -0.5f, 0.5f,
        0.5f, 0.5f, 0.5f,
        -0.5f, 0.5f, 0.5f,
    ];

    private static readonly ushort[] Indices = [0, 1, 2, 0, 2, 3];

    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private BufferHandle m_indexBuffer = BufferHandle.Invalid;
    private BufferHandle m_uniformBuffer = BufferHandle.Invalid;
    private BindGroupLayoutHandle m_bindGroupLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupHandle m_bindGroup = BindGroupHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample026 - Dynamic Offsets & Blend Constants";

    protected override Result OnInit()
    {
        if (!LoadShader("Sample026_DynamicOffsets/Shader.hlsl", Shaders.ShaderStage.Vertex,
            "VSMain", "VS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample026_DynamicOffsets/Shader.hlsl", Shaders.ShaderStage.Fragment,
            "PSMain", "PS").TryGetValue(out ShaderModuleHandle pixelShader))
        {
            return ErrorCode.Unknown;
        }

        m_pixelShader = pixelShader;

        if (!CreateBuffers().IsOk || !CreateBindings().IsOk || !CreatePipeline().IsOk)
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

        UpdateUniforms();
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
            ClearValue = new ClearColor(0.08f, 0.08f, 0.12f, 1.0f),
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;
        pass.SetPipeline(m_pipeline);
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);
        pass.SetVertexBuffer(0, m_vertexBuffer, 0);
        pass.SetIndexBuffer(m_indexBuffer, IndexFormat.UInt16, 0);

        // A COMMAND, not pipeline state: the quads pulse without any pipeline being rebuilt,
        // which is the point of a blend constant.
        float pulse = 0.5f + (0.5f * float.Sin(TotalTime * 2.0f));
        pass.SetBlendConstant(pulse, pulse, pulse, 1.0f);

        for (uint i = 0; i < ObjectCount; i++)
        {
            uint dynamicOffset = i * ObjectStride;
            pass.SetBindGroup(0, m_bindGroup, new ReadOnlySpan<uint>(&dynamicOffset, 1));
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

        BufferDesc uniformDesc = new BufferDesc
        {
            Size = (ulong)ObjectCount * ObjectStride,
            Usage = BufferUsage.Uniform,
            Memory = MemoryLocation.CpuToGpu,
        };

        if (!Device.CreateBuffer(uniformDesc).TryGetValue(out BufferHandle uniformBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_uniformBuffer = uniformBuffer;
        return Result.Ok;
    }

    private Result CreateBindings()
    {
        BindGroupLayoutEntry entry =
            BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Vertex | ShaderStage.Fragment);
        entry.HasDynamicOffset = true;
        BindGroupLayoutEntry[] layoutEntries = [entry];
        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc { Entries = layoutEntries };
        if (!Device!.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle layout))
        {
            return ErrorCode.Unknown;
        }

        m_bindGroupLayout = layout;

        // Sized to ONE object, not the whole buffer: the offset is what selects which.
        BindGroupEntry[] entries =
            [BindGroupEntry.BufferEntry(m_uniformBuffer, 0, (ulong)sizeof(ObjectData))];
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
        ];

        VertexBufferLayout vertexLayout = new VertexBufferLayout
        {
            Stride = 12,
            Attributes = attributes,
        };

        ColorTargetState colorTarget = new ColorTargetState
        {
            Format = SwapChain!.Format,
            WriteMask = ColorWriteMask.All,

            // The blend factors name the CONSTANT rather than the source alpha, which is what
            // makes the per frame constant do anything.
            Blend = new BlendState
            {
                Color = new BlendComponent
                {
                    SrcFactor = BlendFactor.Constant,
                    DstFactor = BlendFactor.OneMinusConstant,
                    Operation = BlendOperation.Add,
                },
                Alpha = new BlendComponent
                {
                    SrcFactor = BlendFactor.One,
                    DstFactor = BlendFactor.Zero,
                    Operation = BlendOperation.Add,
                },
            },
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

    /// Writes the four slices ONCE: none of it changes per frame, only the blend constant does.
    private void UpdateUniforms()
    {
        void* mapped = Device!.Map(m_uniformBuffer);
        if (mapped == null)
        {
            return;
        }

        float[][] tints =
        [
            [1.0f, 0.2f, 0.2f, 1.0f],
            [0.2f, 1.0f, 0.2f, 1.0f],
            [0.2f, 0.3f, 1.0f, 1.0f],
            [1.0f, 1.0f, 0.2f, 1.0f],
        ];

        float[][] positions =
        [
            [-0.45f, 0.45f],
            [0.45f, 0.45f],
            [-0.45f, -0.45f],
            [0.45f, -0.45f],
        ];

        ObjectData[] objects = new ObjectData[ObjectCount];
        for (int i = 0; i < ObjectCount; i++)
        {
            objects[i] = default;
            for (int c = 0; c < 4; c++)
            {
                objects[i].TintColor[c] = tints[i][c];
            }

            objects[i].OffsetScale[0] = positions[i][0];
            objects[i].OffsetScale[1] = positions[i][1];
            objects[i].OffsetScale[2] = 0.4f;
            objects[i].OffsetScale[3] = 0.4f;
        }

        fixed (ObjectData* at = objects)
        {
            long bytes = (long)ObjectCount * sizeof(ObjectData);
            Buffer.MemoryCopy(at, mapped, bytes, bytes);
        }

        Device.Unmap(m_uniformBuffer);
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using DynamicOffsetSample app = new DynamicOffsetSample();
        return app.Run(args);
    }
}
