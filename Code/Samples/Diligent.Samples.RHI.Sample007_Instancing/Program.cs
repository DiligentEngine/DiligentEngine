using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample007_Instancing;

/// Per instance data, laid out to match the shader's second vertex buffer.
///
/// A struct rather than loose floats, because its size IS the instance stride the pipeline
/// declares, and keeping the two in one place is what stops them drifting apart.
[StructLayout(LayoutKind.Sequential)]
internal struct InstanceData
{
    /// Two floats. An InlineArray rather than the Beef's `float[2]`, which is a VALUE array
    /// there; a C# `float[]` would be a reference and make the struct a pointer to a heap array.
    [InlineArray(2)]
    public struct Offset2
    {
        private float _element0;
    }

    /// Four floats, the same way.
    [InlineArray(4)]
    public struct Color4
    {
        private float _element0;
    }

    public Offset2 Offset;
    public Color4 Color;
}

/// Sixty four wobbling quads from ONE draw call.
///
/// The geometry is uploaded once and never changes; only the instance buffer moves. The two are
/// separate vertex buffers with different step modes, which is what makes the difference between a
/// per vertex and a per instance attribute.
internal sealed unsafe class InstancingSample : SampleApp
{
    private const int InstanceCount = 64;

    /// A small unit quad, positions only. Everything that differs between instances lives in the
    /// instance buffer.
    private static readonly float[] QuadVertices =
    [
        -0.04f, -0.04f, 0.0f,
        0.04f, -0.04f, 0.0f,
        0.04f, 0.04f, 0.0f,
        -0.04f, 0.04f, 0.0f,
    ];

    private static readonly ushort[] QuadIndices = [0, 1, 2, 0, 2, 3];

    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private BufferHandle m_indexBuffer = BufferHandle.Invalid;
    private BufferHandle m_instanceBuffer = BufferHandle.Invalid;
    private void* m_instanceMapped;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample007 - Instanced Rendering";

    protected override Result OnInit()
    {
        if (!LoadShader("Sample007_Instancing/Shader.hlsl", Shaders.ShaderStage.Vertex, "VSMain",
            "VS").TryGetValue(out ShaderModuleHandle vertexShader))
        {
            return ErrorCode.Unknown;
        }

        m_vertexShader = vertexShader;

        if (!LoadShader("Sample007_Instancing/Shader.hlsl", Shaders.ShaderStage.Fragment,
            "PSMain", "PS").TryGetValue(out ShaderModuleHandle pixelShader))
        {
            return ErrorCode.Unknown;
        }

        m_pixelShader = pixelShader;

        if (!CreateBuffers().IsOk || !CreatePipeline().IsOk)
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

        UpdateInstances();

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
        pass.SetPipeline(m_pipeline);
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);
        pass.SetVertexBuffer(0, m_vertexBuffer, 0);
        pass.SetVertexBuffer(1, m_instanceBuffer, 0);
        pass.SetIndexBuffer(m_indexBuffer, IndexFormat.UInt16, 0);

        // SIX indices, sixty four instances: one call for the whole grid.
        pass.DrawIndexed(6, InstanceCount);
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

        if (m_instanceBuffer.IsValid)
        {
            Device!.DestroyBuffer(ref m_instanceBuffer);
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
            Size = (ulong)(sizeof(float) * QuadVertices.Length),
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
            Size = (ulong)(sizeof(ushort) * QuadIndices.Length),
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

        batch!.WriteBuffer(m_vertexBuffer, 0, MemoryMarshal.AsBytes<float>(QuadVertices));
        batch.WriteBuffer(m_indexBuffer, 0, MemoryMarshal.AsBytes<ushort>(QuadIndices));
        _ = batch.Submit();
        GraphicsQueue.DestroyTransferBatch(ref batch);

        // CpuToGpu and mapped, because every instance moves every frame.
        BufferDesc instanceDesc = new BufferDesc
        {
            Size = (ulong)InstanceCount * (ulong)sizeof(InstanceData),
            Usage = BufferUsage.Vertex,
            Memory = MemoryLocation.CpuToGpu,
        };

        if (!Device.CreateBuffer(instanceDesc).TryGetValue(out BufferHandle instanceBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_instanceBuffer = instanceBuffer;
        m_instanceMapped = Device.Map(m_instanceBuffer);
        if (m_instanceMapped == null)
        {
            return ErrorCode.Unknown;
        }

        return Result.Ok;
    }

    private Result CreatePipeline()
    {
        if (!Device!.CreatePipelineLayout(new PipelineLayoutDesc())
            .TryGetValue(out PipelineLayoutHandle pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        m_pipelineLayout = pipelineLayout;

        // Slot 0 steps PER VERTEX: the same four corners for every instance.
        VertexAttribute[] vertexAttributes =
        [
            new VertexAttribute
            {
                Format = VertexFormat.Float32x3, Offset = 0, ShaderLocation = 0,
            },
        ];

        VertexBufferLayout vertexLayout = new VertexBufferLayout
        {
            Stride = 12,
            StepMode = VertexStepMode.Vertex,
            Attributes = vertexAttributes,
        };

        // Slot 1 steps PER INSTANCE: advanced once per quad rather than once per corner, which is
        // the whole mechanism.
        VertexAttribute[] instanceAttributes =
        [
            new VertexAttribute
            {
                Format = VertexFormat.Float32x2, Offset = 0, ShaderLocation = 1,
            },
            new VertexAttribute
            {
                Format = VertexFormat.Float32x4, Offset = 8, ShaderLocation = 2,
            },
        ];

        VertexBufferLayout instanceLayout = new VertexBufferLayout
        {
            Stride = (uint)sizeof(InstanceData),
            StepMode = VertexStepMode.Instance,
            Attributes = instanceAttributes,
        };

        VertexBufferLayout[] buffers = [vertexLayout, instanceLayout];

        ColorTargetState colorTarget = new ColorTargetState { Format = SwapChain!.Format };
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

    /// Rewrites every instance for this frame straight into the mapped buffer.
    private void UpdateInstances()
    {
        InstanceData* data = (InstanceData*)m_instanceMapped;
        int gridSize = (int)float.Sqrt(InstanceCount);

        for (int i = 0; i < InstanceCount; i++)
        {
            int row = i / gridSize;
            int column = i % gridSize;

            float spacing = 2.0f / gridSize;
            float baseX = -1.0f + (spacing * 0.5f) + (column * spacing);
            float baseY = -1.0f + (spacing * 0.5f) + (row * spacing);

            // Each wobbles on its own phase, so a buffer that stopped updating shows as a frozen
            // grid rather than a still image.
            float phase = (TotalTime * 2.0f) + (i * 0.3f);
            data[i].Offset[0] = baseX + (float.Sin(phase) * 0.02f);
            data[i].Offset[1] = baseY + (float.Cos(phase * 1.3f) * 0.02f);

            // A hue sweep across the grid: three sines a third of a turn apart.
            float t = (float)i / InstanceCount;
            const float twoPi = 3.14159265f * 2.0f;
            data[i].Color[0] = float.Abs(float.Sin(t * twoPi));
            data[i].Color[1] = float.Abs(float.Sin((t * twoPi) + 2.094f));
            data[i].Color[2] = float.Abs(float.Sin((t * twoPi) + 4.189f));
            data[i].Color[3] = 1.0f;
        }
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using InstancingSample app = new InstancingSample();
        return app.Run(args);
    }
}
