using System;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample021_RayTracing;

/// A triangle traced with real rays rather than rasterised.
///
/// The whole ray tracing path in one place: a bottom level structure over the triangle, a top
/// level one over a single instance of it, a pipeline of three shader groups, a shader binding
/// table wiring the groups to the trace, and a storage image the rays write into which is then
/// copied to the screen.
internal sealed unsafe class RayTracingSample : SampleApp
{
    /// Raygen, hit group, miss.
    private const uint ShaderGroupCount = 3;

    /// A VkAccelerationStructureInstanceKHR.
    private const ulong InstanceSize = 64;

    /// Positions only: an acceleration structure needs geometry, not shading data.
    private static readonly float[] TriangleVertices =
    [
        0.0f, 0.5f, 0.0f,
        -0.5f, -0.5f, 0.0f,
        0.5f, -0.5f, 0.0f,
    ];

    private ShaderModuleHandle m_shaderLibrary = ShaderModuleHandle.Invalid;
    private RayTracingPipelineHandle m_pipeline = RayTracingPipelineHandle.Invalid;
    private AccelStructHandle m_bottomLevel = AccelStructHandle.Invalid;
    private AccelStructHandle m_topLevel = AccelStructHandle.Invalid;
    private BufferHandle m_scratchBuffer = BufferHandle.Invalid;
    private BufferHandle m_vertexBuffer = BufferHandle.Invalid;
    private BufferHandle m_instanceBuffer = BufferHandle.Invalid;
    private BufferHandle m_shaderBindingTable = BufferHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private BindGroupLayoutHandle m_bindGroupLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupHandle m_bindGroup = BindGroupHandle.Invalid;
    private TextureHandle m_outputTexture = TextureHandle.Invalid;
    private TextureViewHandle m_outputTextureView = TextureViewHandle.Invalid;

    /// Tracked across frames, because the first frame's old state is Undefined and every later
    /// frame's is the copy source it was left in.
    private ResourceState m_outputTextureState = ResourceState.Undefined;
    private uint m_shaderBindingTableStride;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample021 - Ray Tracing (TraceRays)";

    protected override DeviceFeatures RequiredFeatures
    {
        get
        {
            DeviceFeatures features = new DeviceFeatures
            {
                RayTracing = true,
            };
            return features;
        }
    }

    protected override Result OnInit()
    {
        if (!Device!.Features.RayTracing)
        {
            Console.Error.WriteLine("Sample021: this device does not support ray tracing");
            return ErrorCode.NotSupported;
        }

        Console.WriteLine("Ray tracing extension available:");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  shaderGroupHandleSize:      {Device.ShaderGroupHandleSize}"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  shaderGroupHandleAlignment: {Device.ShaderGroupHandleAlignment}"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  shaderGroupBaseAlignment:   {Device.ShaderGroupBaseAlignment}"));

        // ONE library, compiled once. Every ray tracing entry point lives in it and the pipeline
        // picks them out by name, which is why the profile is lib rather than a per stage one. An
        // EMPTY entry point and shader model 6.3: a library has no single entry, and the ray
        // tracing stages do not exist below 6.3.
        if (!LoadShader("Sample021_RayTracing/RtShader.hlsl", Shaders.ShaderStage.RayGen, "",
            "RTShaderLib", "6_3").TryGetValue(out ShaderModuleHandle library))
        {
            Console.Error.WriteLine("Sample021: the ray tracing library did not compile");
            return ErrorCode.Unknown;
        }

        m_shaderLibrary = library;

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

        if (!CreateOutputTexture(Width, Height).IsOk || !CreateGeometry().IsOk
            || !BuildAccelerationStructures().IsOk || !CreateBindings().IsOk
            || !CreatePipeline().IsOk || !BuildShaderBindingTable().IsOk)
        {
            return ErrorCode.Unknown;
        }

        Console.WriteLine("RT sample ready, TraceRays rendering active.");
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

        encoder!.TransitionTexture(m_outputTexture, m_outputTextureState,
            ResourceState.ShaderWrite);

        if (encoder is IRayTracingEncoderExt rayTracing)
        {
            rayTracing.SetRayTracingPipeline(m_pipeline);
            rayTracing.SetBindGroup(0, m_bindGroup, default);

            // The table's three slots in the order they were written: raygen, hit, miss.
            ulong stride = m_shaderBindingTableStride;
            rayTracing.TraceRays(
                m_shaderBindingTable, 0, stride,
                m_shaderBindingTable, stride * 2, stride,
                m_shaderBindingTable, stride * 1, stride,
                Width, Height, 1);
        }

        // Both sides of the copy in ONE barrier, since they are independent and issuing two
        // would only add a second pipeline stall.
        TextureBarrier[] barriers = [new TextureBarrier(), new TextureBarrier()];
        barriers[0].Texture = m_outputTexture;
        barriers[0].OldState = ResourceState.ShaderWrite;
        barriers[0].NewState = ResourceState.CopySrc;
        barriers[1].Texture = SwapChain.CurrentTexture;
        barriers[1].OldState = ResourceState.Present;
        barriers[1].NewState = ResourceState.CopyDst;

        BarrierGroup group = new BarrierGroup
        {
            TextureBarriers = barriers,
        };

        encoder.Barrier(group);
        m_outputTextureState = ResourceState.CopySrc;

        TextureCopyRegion region = new TextureCopyRegion
        {
            Extent = new Extent3D(Width, Height, 1),
        };

        encoder.CopyTextureToTexture(m_outputTexture, SwapChain.CurrentTexture, region);

        encoder.TransitionTexture(SwapChain.CurrentTexture, ResourceState.CopyDst,
            ResourceState.Present);

        ICommandBuffer commandBuffer = encoder.Finish()!;
        m_fenceValue++;
        ICommandBuffer[] buffers = [commandBuffer];
        GraphicsQueue!.SubmitFrame(buffers, SwapChain, m_fence!, m_fenceValue);
        _ = SwapChain.Present(GraphicsQueue);
        m_pool.DestroyEncoder(ref encoder);
    }

    protected override void OnResize(uint width, uint height)
    {
        // The output texture is being destroyed, and the GPU may still be reading it.
        _ = m_fence?.Wait(m_fenceValue);

        if (m_bindGroup.IsValid)
        {
            Device!.DestroyBindGroup(ref m_bindGroup);
        }

        if (m_outputTextureView.IsValid)
        {
            Device!.DestroyTextureView(ref m_outputTextureView);
        }

        if (m_outputTexture.IsValid)
        {
            Device!.DestroyTexture(ref m_outputTexture);
        }

        if (!CreateOutputTexture(width, height).IsOk)
        {
            return;
        }

        // The bind group named the old view, so it is rebuilt over the new one.
        _ = CreateBindGroup();
    }

    protected override void OnShutdown()
    {
        if (m_shaderBindingTable.IsValid)
        {
            Device!.DestroyBuffer(ref m_shaderBindingTable);
        }

        if (m_pipeline.IsValid)
        {
            Device!.DestroyRayTracingPipeline(ref m_pipeline);
        }

        if (m_bindGroup.IsValid)
        {
            Device!.DestroyBindGroup(ref m_bindGroup);
        }

        if (m_bindGroupLayout.IsValid)
        {
            Device!.DestroyBindGroupLayout(ref m_bindGroupLayout);
        }

        if (m_pipelineLayout.IsValid)
        {
            Device!.DestroyPipelineLayout(ref m_pipelineLayout);
        }

        if (m_outputTextureView.IsValid)
        {
            Device!.DestroyTextureView(ref m_outputTextureView);
        }

        if (m_outputTexture.IsValid)
        {
            Device!.DestroyTexture(ref m_outputTexture);
        }

        if (m_topLevel.IsValid)
        {
            Device!.DestroyAccelStruct(ref m_topLevel);
        }

        if (m_bottomLevel.IsValid)
        {
            Device!.DestroyAccelStruct(ref m_bottomLevel);
        }

        if (m_instanceBuffer.IsValid)
        {
            Device!.DestroyBuffer(ref m_instanceBuffer);
        }

        if (m_scratchBuffer.IsValid)
        {
            Device!.DestroyBuffer(ref m_scratchBuffer);
        }

        if (m_vertexBuffer.IsValid)
        {
            Device!.DestroyBuffer(ref m_vertexBuffer);
        }

        if (m_shaderLibrary.IsValid)
        {
            Device!.DestroyShaderModule(ref m_shaderLibrary);
        }

        if (m_fence != null)
        {
            Device!.DestroyFence(ref m_fence);
        }

        if (m_pool != null)
        {
            Device!.DestroyCommandPool(ref m_pool);
        }
    }

    /// Storage, because rays WRITE into it, and a copy source because it is then copied to the
    /// screen. It is never a render target: nothing rasterises here.
    private Result CreateOutputTexture(uint width, uint height)
    {
        TextureDesc textureDesc = new TextureDesc
        {
            Dimension = TextureDimension.Texture2D,
            Format = TextureFormat.RGBA8Unorm,
            Width = width,
            Height = height,
            ArrayLayerCount = 1,
            MipLevelCount = 1,
            SampleCount = 1,
            Usage = TextureUsage.Storage | TextureUsage.CopySrc,
            Label = "RTOutputTex",
        };

        if (!Device!.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
        {
            return ErrorCode.Unknown;
        }

        m_outputTexture = texture;
        m_outputTextureState = ResourceState.Undefined;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Label = "RTOutputView",
        };

        if (!Device.CreateTextureView(m_outputTexture, viewDesc)
            .TryGetValue(out TextureViewHandle view))
        {
            return ErrorCode.Unknown;
        }

        m_outputTextureView = view;
        return Result.Ok;
    }

    private Result CreateGeometry()
    {
        BufferDesc vertexDesc = new BufferDesc
        {
            Size = 36,

            // AccelStructInput, so the buffer can be reached by device address during a build.
            Usage = BufferUsage.AccelStructInput | BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuOnly,
            Label = "BLAS_VB",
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

        batch!.WriteBuffer(m_vertexBuffer, 0, MemoryMarshal.AsBytes<float>(TriangleVertices));
        _ = batch.Submit();
        GraphicsQueue.DestroyTransferBatch(ref batch);

        BufferDesc scratchDesc = new BufferDesc
        {
            Size = 256 * 1024,
            Usage = BufferUsage.AccelStructScratch,
            Memory = MemoryLocation.GpuOnly,
            Label = "ScratchBuffer",
        };

        if (!Device.CreateBuffer(scratchDesc).TryGetValue(out BufferHandle scratchBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_scratchBuffer = scratchBuffer;

        BufferDesc instanceDesc = new BufferDesc
        {
            Size = InstanceSize,
            Usage = BufferUsage.AccelStructInput,
            Memory = MemoryLocation.CpuToGpu,
            Label = "InstanceBuffer",
        };

        if (!Device.CreateBuffer(instanceDesc).TryGetValue(out BufferHandle instanceBuffer))
        {
            return ErrorCode.Unknown;
        }

        m_instanceBuffer = instanceBuffer;
        return Result.Ok;
    }

    private Result BuildAccelerationStructures()
    {
        AccelStructDesc bottomDesc = new AccelStructDesc
        {
            Type = AccelStructType.BottomLevel,
            Label = "BLAS",
        };

        if (!Device!.CreateAccelStruct(bottomDesc)
            .TryGetValue(out AccelStructHandle bottomLevel))
        {
            return ErrorCode.Unknown;
        }

        m_bottomLevel = bottomLevel;

        AccelStructDesc topDesc = new AccelStructDesc
        {
            Type = AccelStructType.TopLevel,
            Label = "TLAS",
        };

        if (!Device.CreateAccelStruct(topDesc).TryGetValue(out AccelStructHandle topLevel))
        {
            return ErrorCode.Unknown;
        }

        m_topLevel = topLevel;

        WriteInstanceRecord();

        if (!m_pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
        {
            return ErrorCode.Unknown;
        }

        if (encoder is not IRayTracingEncoderExt rayTracing)
        {
            Console.Error.WriteLine("Sample021: the encoder does not support ray tracing");
            m_pool.DestroyEncoder(ref encoder);
            return ErrorCode.NotSupported;
        }

        AccelStructGeometryTriangles triangles = new AccelStructGeometryTriangles
        {
            VertexBuffer = m_vertexBuffer,
            VertexOffset = 0,
            VertexCount = 3,
            VertexStride = 12,
            VertexFormat = VertexFormat.Float32x3,
            Flags = GeometryFlags.Opaque,
        };

        AccelStructGeometryTriangles[] geometry = [triangles];
        rayTracing.BuildBottomLevelAccelStruct(m_bottomLevel, m_scratchBuffer, 0, geometry,
            default);

        // The top level build READS what the bottom level build wrote, and both use the same
        // scratch buffer, so they cannot overlap.
        MemoryBarrier memoryBarrier = new MemoryBarrier
        {
            OldState = ResourceState.AccelStructWrite,
            NewState = ResourceState.AccelStructRead,
        };

        MemoryBarrier[] memoryBarriers = [memoryBarrier];
        BarrierGroup group = new BarrierGroup
        {
            MemoryBarriers = memoryBarriers,
        };

        encoder!.Barrier(group);

        rayTracing.BuildTopLevelAccelStruct(m_topLevel, m_scratchBuffer, 0, m_instanceBuffer, 0,
            1);

        ICommandBuffer commandBuffer = encoder.Finish()!;
        m_fenceValue++;
        ICommandBuffer[] buffers = [commandBuffer];
        GraphicsQueue!.Submit(buffers, m_fence!, m_fenceValue);

        // BLOCKING: nothing else can proceed until the structures exist.
        _ = m_fence!.Wait(m_fenceValue);
        m_pool.Reset();
        m_pool.DestroyEncoder(ref encoder);

        Console.WriteLine("BLAS and TLAS built successfully.");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  BLAS DeviceAddress: 0x{Device.DeviceAddress(m_bottomLevel):X}"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  TLAS DeviceAddress: 0x{Device.DeviceAddress(m_topLevel):X}"));
        return Result.Ok;
    }

    /// Fills the one instance record by hand.
    ///
    /// The layout is a Vulkan and DXR ABI rather than an RHI type, so it is written as raw bytes:
    /// a 3x4 row major transform, then packed index and mask, then packed offset and flags, then
    /// the bottom level structure's device address.
    private void WriteInstanceRecord()
    {
        byte* bytes = (byte*)Device!.Map(m_instanceBuffer);
        if (bytes == null)
        {
            return;
        }

        new Span<byte>(bytes, (int)InstanceSize).Clear();

        float* transform = (float*)bytes;
        transform[0] = 1.0f;
        transform[5] = 1.0f;
        transform[10] = 1.0f;

        // A mask of zero would make the instance invisible to every ray.
        bytes[51] = 0xFF;

        // VK_GEOMETRY_INSTANCE_FORCE_OPAQUE_BIT_KHR, matching the ray flags in the shader.
        bytes[55] = 0x04;
        *(ulong*)(bytes + 56) = Device.DeviceAddress(m_bottomLevel);

        Device.Unmap(m_instanceBuffer);
    }

    private Result CreateBindings()
    {
        // Both at register zero but in different HLSL classes, u0 and t0, which the backend's
        // binding shifts push onto different Vulkan bindings.
        //
        // Each element is a CONSTRUCTOR CALL, not default: a struct's field initialisers only run
        // for new, and BindGroupLayoutEntry's Count defaults to 1. The Beef's own comment made
        // the same point about its zero-filling array literal.
        BindGroupLayoutEntry[] layoutEntries =
            [new BindGroupLayoutEntry(), new BindGroupLayoutEntry()];
        layoutEntries[0].Binding = 0;
        layoutEntries[0].Visibility = ShaderStage.RayGen;
        layoutEntries[0].Type = BindingType.StorageTextureReadWrite;
        layoutEntries[0].StorageTextureFormat = TextureFormat.RGBA8Unorm;
        layoutEntries[0].Count = 1;
        layoutEntries[1].Binding = 0;
        layoutEntries[1].Visibility = ShaderStage.RayGen;
        layoutEntries[1].Type = BindingType.AccelerationStructure;
        layoutEntries[1].Count = 1;

        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc
        {
            Entries = layoutEntries,
            Label = "RTBindGroupLayout",
        };

        if (!Device!.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle layout))
        {
            return ErrorCode.Unknown;
        }

        m_bindGroupLayout = layout;

        return CreateBindGroup();
    }

    /// Rebuilt on resize as well as at startup, because it names the output view.
    private Result CreateBindGroup()
    {
        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(m_outputTextureView),
            BindGroupEntry.AccelStructEntry(m_topLevel),
        ];

        BindGroupDesc groupDesc = new BindGroupDesc
        {
            Layout = m_bindGroupLayout,
            Entries = entries,
            Label = "RTBindGroup",
        };

        if (!Device!.CreateBindGroup(groupDesc).TryGetValue(out BindGroupHandle bindGroup))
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
            Label = "RTPipelineLayout",
        };

        if (!Device!.CreatePipelineLayout(pipelineLayoutDesc)
            .TryGetValue(out PipelineLayoutHandle pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        m_pipelineLayout = pipelineLayout;

        // Three stages, ALL from the one library, told apart by entry point name.
        ProgrammableStage[] stages =
        [
            new ProgrammableStage(m_shaderLibrary, "RayGen", ShaderStage.RayGen),
            new ProgrammableStage(m_shaderLibrary, "ClosestHit", ShaderStage.ClosestHit),
            new ProgrammableStage(m_shaderLibrary, "Miss", ShaderStage.Miss),
        ];

        // Groups are what the binding table indexes, and they are not the same as stages: a hit
        // group can gather several stages under one entry.
        //
        // A constructor call per element, so UnusedShader actually lands in the slots a group
        // does not use. A zero-filled array would name shader zero in every slot instead, which
        // is the point the Beef's comment made too.
        RayTracingShaderGroup[] groups =
        [
            new RayTracingShaderGroup(), new RayTracingShaderGroup(),
            new RayTracingShaderGroup(),
        ];

        groups[0].Type = RayTracingShaderGroupType.General;
        groups[0].GeneralShaderIndex = 0;
        groups[1].Type = RayTracingShaderGroupType.TrianglesHitGroup;
        groups[1].ClosestHitShaderIndex = 1;
        groups[2].Type = RayTracingShaderGroupType.General;
        groups[2].GeneralShaderIndex = 2;

        RayTracingPipelineDesc desc = new RayTracingPipelineDesc
        {
            Layout = m_pipelineLayout,
            Stages = stages,
            Groups = groups,

            // One: the shader traces a ray and never traces another from a hit.
            MaxRecursionDepth = 1,
            Label = "RTPipeline",
        };

        if (!Device.CreateRayTracingPipeline(desc)
            .TryGetValue(out RayTracingPipelineHandle pipeline))
        {
            return ErrorCode.Unknown;
        }

        m_pipeline = pipeline;

        Console.WriteLine("Ray tracing pipeline created successfully.");
        return Result.Ok;
    }

    /// Builds the table that maps a trace's group indices to actual shaders.
    ///
    /// The handles come from the driver and must sit at the ALIGNMENT it asks for, which is
    /// usually larger than a handle, so the table is strided rather than packed.
    private Result BuildShaderBindingTable()
    {
        uint handleSize = Device!.ShaderGroupHandleSize;
        uint baseAlignment = Device.ShaderGroupBaseAlignment;
        m_shaderBindingTableStride = (handleSize + baseAlignment - 1) & ~(baseAlignment - 1);

        byte[] handles = new byte[handleSize * ShaderGroupCount];
        if (!Device.GetShaderGroupHandles(m_pipeline, 0, ShaderGroupCount, handles).IsOk)
        {
            Console.Error.WriteLine("Sample021: GetShaderGroupHandles failed");
            return ErrorCode.Unknown;
        }

        ulong tableSize = (ulong)m_shaderBindingTableStride * ShaderGroupCount;
        BufferDesc tableDesc = new BufferDesc
        {
            Size = tableSize,
            Usage = BufferUsage.ShaderBindingTable,
            Memory = MemoryLocation.CpuToGpu,
            Label = "SBTBuffer",
        };

        if (!Device.CreateBuffer(tableDesc).TryGetValue(out BufferHandle table))
        {
            return ErrorCode.Unknown;
        }

        m_shaderBindingTable = table;

        byte* mapped = (byte*)Device.Map(m_shaderBindingTable);
        if (mapped == null)
        {
            Console.Error.WriteLine(
                "Sample021: the shader binding table could not be mapped");
            return ErrorCode.Unknown;
        }

        new Span<byte>(mapped, (int)tableSize).Clear();
        fixed (byte* source = handles)
        {
            for (uint i = 0; i < ShaderGroupCount; i++)
            {
                // Handles are read packed and written STRIDED: the gap between them is what the
                // alignment requires.
                Buffer.MemoryCopy(source + (i * handleSize),
                    mapped + (i * m_shaderBindingTableStride), handleSize, handleSize);
            }
        }

        Device.Unmap(m_shaderBindingTable);

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"SBT built: handleSize={handleSize}, baseAlignment={baseAlignment}, alignedStride={m_shaderBindingTableStride}, totalSize={tableSize}"));
        return Result.Ok;
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using RayTracingSample app = new RayTracingSample();
        return app.Run(args);
    }
}
