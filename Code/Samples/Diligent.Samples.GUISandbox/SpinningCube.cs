using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;
using Diligent.Shaders;

namespace Diligent.Samples.GUISandbox;

/// A cube drawn through RAW RHI into a viewport's offscreen targets (the Viewport page's).
///
/// It is here to exercise one contract and nothing else: a UI panel hands out a colour and a depth
/// target and an encoder, and something outside the UI draws into them. A real renderer would slot
/// in exactly where this does.
public sealed class SpinningCube
{
    private const string ShaderSource = """
        #pragma pack_matrix(row_major)
        cbuffer Uniforms : register(b0) { float4x4 MVP; };
        struct VSIn { float3 Position : TEXCOORD0; float3 Color : TEXCOORD1; };
        struct PSIn { float4 Position : SV_POSITION; float3 Color : COLOR0; };
        PSIn VSMain(VSIn i) { PSIn o; o.Position = mul(float4(i.Position, 1.0), MVP); o.Color = i.Color; return o; }
        float4 PSMain(PSIn i) : SV_TARGET { return float4(i.Color, 1.0); }
        """;

    /// Eight corners, each its own colour, so every face reads differently as it turns. Position
    /// then colour, six floats a row.
    private static readonly float[] Vertices =
    [
        -1, -1, -1, 0, 0, 0,
        1, -1, -1, 1, 0, 0,
        1, 1, -1, 1, 1, 0,
        -1, 1, -1, 0, 1, 0,
        -1, -1, 1, 0, 0, 1,
        1, -1, 1, 1, 0, 1,
        1, 1, 1, 1, 1, 1,
        -1, 1, 1, 0, 1, 1,
    ];

    private static readonly ushort[] Indices =
    [
        0, 1, 2, 0, 2, 3,
        4, 6, 5, 4, 7, 6,
        0, 4, 5, 0, 5, 1,
        3, 2, 6, 3, 6, 7,
        0, 3, 7, 0, 7, 4,
        1, 5, 6, 1, 6, 2,
    ];

    /// ONE PER FRAME IN FLIGHT. Frame N plus one's write would otherwise clobber what frame N is
    /// still reading on the GPU.
    private readonly List<BufferHandle> m_uniforms = [];
    private readonly List<BindGroupHandle> m_bindGroups = [];

    /// BORROWED: the graphics device outlives this.
    private IDevice? m_device;

    private ShaderModuleHandle m_vertexShader = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_pixelShader = ShaderModuleHandle.Invalid;
    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private BufferHandle m_indexBuffer = BufferHandle.Invalid;
    private BindGroupLayoutHandle m_bindGroupLayout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private RenderPipelineHandle m_pipeline = RenderPipelineHandle.Invalid;

    private static int UniformSize => Marshal.SizeOf<Float4x4>();

    public bool IsReady => m_pipeline.IsValid;

    /// The formats come from the VIEWPORT, which owns the targets, so the pipeline and the
    /// attachments cannot disagree.
    public Result Init(IDevice device, ShaderCompiler compiler, int frameCount,
        TextureFormat colorFormat, TextureFormat depthFormat)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(compiler);

        m_device = device;
        if (CompileShaders(compiler).IsError)
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        if (CreateBuffers().IsError)
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        if (CreateBindings(frameCount).IsError)
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        return CreatePipeline(colorFormat, depthFormat);
    }

    /// Records the cube into the targets the viewport already transitioned for us.
    public void Render(ICommandEncoder encoder, TextureViewHandle colorView,
        TextureViewHandle depthView, uint width, uint height, ClearColor clear, Float4x4 mvp,
        int frameIndex)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        if (!m_pipeline.IsValid || (frameIndex < 0) || (frameIndex >= m_uniforms.Count))
        {
            return;
        }

        WriteUniform(frameIndex, mvp);

        RenderPassDesc passDesc = new RenderPassDesc
        {
            DepthStencilAttachment = new DepthStencilAttachment
            {
                View = depthView,
                DepthLoadOp = LoadOp.Clear,
                DepthStoreOp = StoreOp.Store,
                DepthClearValue = Depth.ClearValue,
            },
        };

        passDesc.ColorAttachments.Add(new ColorAttachment
        {
            View = colorView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = clear,
        });

        IRenderPassEncoder? pass = encoder.BeginRenderPass(passDesc);
        if (pass == null)
        {
            return;
        }

        pass.SetViewport(0, 0, width, height, 0, 1);
        pass.SetScissor(0, 0, width, height);
        pass.SetPipeline(m_pipeline);
        pass.SetBindGroup(0, m_bindGroups[frameIndex]);
        pass.SetVertexBuffer(0, m_vertexBuffer, 0);
        pass.SetIndexBuffer(m_indexBuffer, IndexFormat.UInt16, 0);
        pass.DrawIndexed((uint)Indices.Length);
        pass.End();
    }

    /// Released while the device is still alive, which is why this is not a destructor and not a
    /// Dispose either: the sandbox calls it before the device goes.
    public void Shutdown()
    {
        if (m_device == null)
        {
            return;
        }

        IDevice device = m_device;
        if (m_pipeline.IsValid)
        {
            RenderPipelineHandle pipeline = m_pipeline;
            device.DestroyRenderPipeline(ref pipeline);
            m_pipeline = pipeline;
        }

        for (int i = 0; i < m_bindGroups.Count; i++)
        {
            BindGroupHandle group = m_bindGroups[i];
            device.DestroyBindGroup(ref group);
        }

        m_bindGroups.Clear();
        for (int i = 0; i < m_uniforms.Count; i++)
        {
            BufferHandle uniform = m_uniforms[i];
            device.DestroyBuffer(ref uniform);
        }

        m_uniforms.Clear();
        if (m_pipelineLayout.IsValid)
        {
            PipelineLayoutHandle layout = m_pipelineLayout;
            device.DestroyPipelineLayout(ref layout);
            m_pipelineLayout = layout;
        }

        if (m_bindGroupLayout.IsValid)
        {
            BindGroupLayoutHandle layout = m_bindGroupLayout;
            device.DestroyBindGroupLayout(ref layout);
            m_bindGroupLayout = layout;
        }

        if (m_indexBuffer.IsValid)
        {
            BufferHandle buffer = m_indexBuffer;
            device.DestroyBuffer(ref buffer);
            m_indexBuffer = buffer;
        }

        if (m_vertexBuffer.IsValid)
        {
            BufferHandle buffer = m_vertexBuffer;
            device.DestroyBuffer(ref buffer);
            m_vertexBuffer = buffer;
        }

        if (m_pixelShader.IsValid)
        {
            ShaderModuleHandle module = m_pixelShader;
            device.DestroyShaderModule(ref module);
            m_pixelShader = module;
        }

        if (m_vertexShader.IsValid)
        {
            ShaderModuleHandle module = m_vertexShader;
            device.DestroyShaderModule(ref module);
            m_vertexShader = module;
        }

        m_device = null;
    }

    private Result CompileShaders(ShaderCompiler compiler)
    {
        byte[] source = Encoding.UTF8.GetBytes(ShaderSource);
        Result<ShaderModuleHandle> vertexShader = ShaderHelpers.CompileToModule(
            compiler, m_device!, source, Diligent.Shaders.ShaderStage.Vertex, "VSMain", "CubeVS");
        if (vertexShader.IsError)
        {
            return Result.Fail(vertexShader.Error);
        }

        m_vertexShader = vertexShader.Value;
        Result<ShaderModuleHandle> pixelShader = ShaderHelpers.CompileToModule(
            compiler,
            m_device!,
            source,
            Diligent.Shaders.ShaderStage.Fragment,
            "PSMain",
            "CubePS");
        if (pixelShader.IsError)
        {
            return Result.Fail(pixelShader.Error);
        }

        m_pixelShader = pixelShader.Value;
        return Result.Ok;
    }

    private Result CreateBuffers()
    {
        IDevice device = m_device!;
        BufferDesc vertexDesc = new BufferDesc
        {
            Size = (ulong)(sizeof(float) * Vertices.Length),
            Usage = BufferUsage.Vertex | BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuOnly,
        };

        Result<BufferHandle> vertexBuffer = device.CreateBuffer(vertexDesc);
        if (vertexBuffer.IsError)
        {
            return Result.Fail(vertexBuffer.Error);
        }

        m_vertexBuffer = vertexBuffer.Value;

        BufferDesc indexDesc = new BufferDesc
        {
            Size = (ulong)(sizeof(ushort) * Indices.Length),
            Usage = BufferUsage.Index | BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuOnly,
        };

        Result<BufferHandle> indexBuffer = device.CreateBuffer(indexDesc);
        if (indexBuffer.IsError)
        {
            return Result.Fail(indexBuffer.Error);
        }

        m_indexBuffer = indexBuffer.Value;

        IQueue queue = device.GetQueue(QueueType.Graphics, 0);
        Result<ITransferBatch> made = queue.CreateTransferBatch();
        if (made.IsError)
        {
            return Result.Fail(made.Error);
        }

        ITransferBatch? batch = made.Value;
        batch.WriteBuffer(m_vertexBuffer, 0, MemoryMarshal.AsBytes<float>(Vertices));
        batch.WriteBuffer(m_indexBuffer, 0, MemoryMarshal.AsBytes<ushort>(Indices));
        _ = batch.Submit();
        queue.DestroyTransferBatch(ref batch);
        return Result.Ok;
    }

    private Result CreateBindings(int frameCount)
    {
        IDevice device = m_device!;
        BindGroupLayoutEntry[] layoutEntries =
        [
            BindGroupLayoutEntry.UniformBuffer(0, Diligent.RHI.ShaderStage.Vertex),
        ];

        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc
        {
            Entries = layoutEntries,
        };

        Result<BindGroupLayoutHandle> bindGroupLayout = device.CreateBindGroupLayout(layoutDesc);
        if (bindGroupLayout.IsError)
        {
            return Result.Fail(bindGroupLayout.Error);
        }

        m_bindGroupLayout = bindGroupLayout.Value;
        BindGroupLayoutHandle[] layouts = [m_bindGroupLayout];
        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
        };

        Result<PipelineLayoutHandle> pipelineLayout =
            device.CreatePipelineLayout(pipelineLayoutDesc);
        if (pipelineLayout.IsError)
        {
            return Result.Fail(pipelineLayout.Error);
        }

        m_pipelineLayout = pipelineLayout.Value;
        for (int i = 0; i < frameCount; i++)
        {
            BufferDesc uniformDesc = new BufferDesc
            {
                Size = (ulong)UniformSize,
                Usage = BufferUsage.Uniform,
                Memory = MemoryLocation.CpuToGpu,
            };

            Result<BufferHandle> uniform = device.CreateBuffer(uniformDesc);
            if (uniform.IsError)
            {
                return Result.Fail(uniform.Error);
            }

            m_uniforms.Add(uniform.Value);
            BindGroupEntry[] entries =
            [
                BindGroupEntry.BufferEntry(uniform.Value, 0, (ulong)UniformSize),
            ];

            BindGroupDesc groupDesc = new BindGroupDesc
            {
                Layout = m_bindGroupLayout,
                Entries = entries,
            };

            Result<BindGroupHandle> bindGroup = device.CreateBindGroup(groupDesc);
            if (bindGroup.IsError)
            {
                return Result.Fail(bindGroup.Error);
            }

            m_bindGroups.Add(bindGroup.Value);
        }

        return Result.Ok;
    }

    private Result CreatePipeline(TextureFormat colorFormat, TextureFormat depthFormat)
    {
        VertexAttribute[] attributes =
        [
            new VertexAttribute
            {
                Format = VertexFormat.Float32x3,
                Offset = 0,
                ShaderLocation = 0,
            },
            new VertexAttribute
            {
                Format = VertexFormat.Float32x3,
                Offset = 12,
                ShaderLocation = 1,
            },
        ];

        VertexBufferLayout[] buffers =
        [
            new VertexBufferLayout
            {
                Stride = 24,
                Attributes = attributes,
            },
        ];

        ColorTargetState[] targets =
        [
            new ColorTargetState
            {
                Format = colorFormat,
            },
        ];

        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = m_pipelineLayout,
            Fragment = new FragmentState
            {
                Shader = new ProgrammableStage(
                    m_pixelShader, "PSMain", Diligent.RHI.ShaderStage.Fragment),
                Targets = targets,
            },

            DepthStencil = new DepthStencilState
            {
                Format = depthFormat,
                DepthWriteEnabled = true,
                DepthCompare = Depth.Nearer,
            },
        };

        desc.Vertex.Shader =
            new ProgrammableStage(m_vertexShader, "VSMain", Diligent.RHI.ShaderStage.Vertex);
        desc.Vertex.Buffers = buffers;

        // No culling, because the winding is not worth getting right for a demo cube and a
        // wrong-facing triangle would simply vanish.
        desc.Primitive.CullMode = CullMode.None;

        Result<RenderPipelineHandle> pipeline = m_device!.CreateRenderPipeline(desc);
        if (pipeline.IsError)
        {
            return Result.Fail(pipeline.Error);
        }

        m_pipeline = pipeline.Value;
        return Result.Ok;
    }

    private unsafe void WriteUniform(int frameIndex, Float4x4 mvp)
    {
        void* mapped = m_device!.Map(m_uniforms[frameIndex]);
        if (mapped == null)
        {
            return;
        }

        new Span<Float4x4>(mapped, 1)[0] = mvp;
        m_device.Unmap(m_uniforms[frameIndex]);
    }
}
