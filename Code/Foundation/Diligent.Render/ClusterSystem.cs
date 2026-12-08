using System;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.Shaders;

using static Diligent.Core.Math;

namespace Diligent.Render;

/// Clustered light assignment: the screen is divided into tiles and the depth range into
/// slices, and a compute pass works out which lights touch each cluster.
///
/// Without it the forward shading loops over every light in the scene for every pixel. With
/// it each pixel reads only the handful its own cluster holds.
///
/// DISPOSABLE where the Beef had a destructor: it owns device resources.
public sealed class ClusterSystem : IDisposable
{
    private const uint TileSizeConst = 16;
    private const uint SliceCountConst = 24;

    /// The per cluster cap, which matches the kernel's own.
    private const uint MaxPerCluster = 64;

    /// The shared index list holds this many lights a cluster on average, plus the view's
    /// directional lights (each reaches every cluster). A view of no more lights than that
    /// sizes it by its light count, which no cluster can pass; past it, a cluster's average is
    /// far below its cap (64), which each cluster had in full: 50 MB a view at 1080p.
    private const uint AveragePerCluster = 16;

    /// The kernel's group: one region of the list each.
    private const uint GroupClusters = 64;

    /// The per view light budget, which matches the forward pass's.
    private const uint MaxLightsConst = RenderLimits.MaxLightsPerView;

    /// The dynamic offset alignment, which is at least the size of the parameters.
    private const ulong ParamsSlot = 256;

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;
    private readonly uint m_framesInFlight = 2;

    private readonly DynamicUniformRing m_paramsRing;

    /// The system's OWN copy of the lights: the build runs before the forward pass uploads
    /// its own, and the indices it stores have to be valid for both, which they are because
    /// the order is the same.
    private readonly DynamicUniformRing m_lightRing;

    /// Per (view, frame in flight), grown to the most views one frame draws.
    private readonly ViewSlots<Slot> m_slots = new ViewSlots<Slot>();

    private BindGroupLayoutHandle m_layout = BindGroupLayoutHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private ComputePipelineHandle m_pipeline = ComputePipelineHandle.Invalid;

    /// What the shader's version was when the pipeline was built, so a hot reload rebuilds it.
    private ulong m_pipelineShaderVersion;

    private bool m_ready;

    public unsafe ClusterSystem(IDevice device, ShaderSystem shaders, uint framesInFlight)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_shaders = shaders;
        m_framesInFlight = System.Math.Max(framesInFlight, 1u);
        m_slots.SetFramesInFlight(m_framesInFlight);

        m_paramsRing = new DynamicUniformRing(device, m_framesInFlight, ParamsSlot,
            BufferUsage.Uniform | BufferUsage.CopyDst, "cluster.params");
        m_lightRing = new DynamicUniformRing(device, m_framesInFlight,
            (ulong)sizeof(GpuLight), BufferUsage.StorageRead | BufferUsage.CopyDst,
            "cluster.lights");
    }

    public static uint TileSize => TileSizeConst;

    public static uint SliceCount => SliceCountConst;

    public static uint MaxLights => MaxLightsConst;

    /// Builds the compute pipeline and its layout.
    public unsafe Result Initialize()
    {
        ShaderModuleHandle compute = m_shaders.GetVariant("cluster_build",
            Shaders.ShaderStage.Compute, ShaderFlags.None);
        if (!compute.IsValid)
        {
            return ErrorCode.Unknown;
        }

        // The parameters, the lights to assign, and the two buffers the kernel fills: where
        // each cluster's list starts, and the flat list itself.
        BindGroupLayoutEntry paramsEntry = BindGroupLayoutEntry.UniformBuffer(0,
            RHI.ShaderStage.Compute);
        paramsEntry.HasDynamicOffset = true;
        BindGroupLayoutEntry lightsEntry = BindGroupLayoutEntry.StorageBuffer(0,
            RHI.ShaderStage.Compute, true, (uint)sizeof(GpuLight));
        BindGroupLayoutEntry offsetsEntry = BindGroupLayoutEntry.StorageBuffer(0,
            RHI.ShaderStage.Compute, false, 8);
        BindGroupLayoutEntry indicesEntry = BindGroupLayoutEntry.StorageBuffer(1,
            RHI.ShaderStage.Compute, false, 4);

        BindGroupLayoutEntry[] entries =
            [paramsEntry, lightsEntry, offsetsEntry, indicesEntry];
        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc
        {
            Entries = entries,
        };

        if (!m_device.CreateBindGroupLayout(layoutDesc).TryGetValue(out m_layout))
        {
            return ErrorCode.Unknown;
        }

        BindGroupLayoutHandle[] layouts = [m_layout];
        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = layouts,
        };

        if (!m_device.CreatePipelineLayout(pipelineLayoutDesc).TryGetValue(out m_pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        if (CreatePipeline(compute).IsError)
        {
            return ErrorCode.Unknown;
        }

        m_pipelineShaderVersion = m_shaders.Version("cluster_build");
        return Result.Ok;
    }

    /// Sizes the rings for `viewCount` views this frame and selects this frame's regions. Once
    /// per frame, before any view.
    public void PrepareFrame(uint frameIndex, uint viewCount)
    {
        // A hot reload rebuilds the pipeline. The device was idled by the reload itself.
        ulong shaderVersion = m_shaders.Version("cluster_build");
        if (shaderVersion != m_pipelineShaderVersion)
        {
            ShaderModuleHandle compute = m_shaders.GetVariant("cluster_build",
                Shaders.ShaderStage.Compute, ShaderFlags.None);
            if (compute.IsValid)
            {
                if (m_pipeline.IsValid)
                {
                    m_device.DestroyComputePipeline(ref m_pipeline);
                }

                _ = CreatePipeline(compute);
            }

            m_pipelineShaderVersion = shaderVersion;
        }

        uint views = System.Math.Max(viewCount, 1u);
        m_ready = m_paramsRing.Reserve(views) && m_lightRing.Reserve(MaxLightsConst * views);

        if (m_ready)
        {
            m_paramsRing.BeginFrame(frameIndex);
            m_lightRing.BeginFrame(frameIndex);
        }
    }

    /// Declares this view's build pass into the graph and answers what the forward pass binds.
    ///
    /// An empty binding means the shading falls back to walking every light, which is slower
    /// but correct: a build that could not be set up must not leave the lighting wrong.
    public unsafe ClusterBinding DeclareBuild(Diligent.RenderGraph.RenderGraph graph,
        RenderView view, uint frameIndex, uint viewIndex)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(view);

        ClusterBinding binding = new ClusterBinding();

        if (!m_ready || !m_pipeline.IsValid || (view.Width == 0) || (view.Height == 0))
        {
            return binding;
        }

        // The grid covers the VIEWPORT rather than the whole target, in viewport local
        // coordinates; the forward pass subtracts the offset before it tiles.
        uint gridX = (view.ViewportWidth + TileSizeConst - 1) / TileSizeConst;
        uint gridY = (view.ViewportHeight + TileSizeConst - 1) / TileSizeConst;
        uint totalClusters = gridX * gridY * SliceCountConst;
        if (totalClusters == 0)
        {
            return binding;
        }

        // The shared list: per cluster as many as the view's lights, to the average (plus the
        // directional lights, which reach every cluster) past that; a region of it per group.
        ReadOnlySpan<GpuLight> sceneLights = (view.Scene != null)
            ? view.Scene.Lights : default;
        uint viewLights = System.Math.Min((uint)sceneLights.Length, MaxLightsConst);
        uint directional = 0;
        for (int i = 0; i < (int)viewLights; i++)
        {
            directional += (sceneLights[i].Type < 0.5f) ? 1u : 0u;
        }

        uint perCluster = System.Math.Max(1u, System.Math.Min(
            System.Math.Min(viewLights, AveragePerCluster + directional), MaxPerCluster));
        uint groupCount = (totalClusters + GroupClusters - 1) / GroupClusters;
        uint indexCapacity = groupCount * GroupClusters * perCluster;

        ref Slot slot = ref m_slots.At(viewIndex, frameIndex);
        if (!EnsureBuffers(ref slot, totalClusters, indexCapacity))
        {
            return binding;
        }

        // The camera's own planes. The slices are logarithmic in view depth, so the near one
        // stays in front of the eye (an orthographic projection's near plane may sit at or
        // behind it).
        float nearZ = System.Math.Max(view.Camera.NearPlane, 0.01f);
        float farZ = System.Math.Max(view.Camera.FarPlane, nearZ + 1.0f);

        // The inverse of the kernel's slice function. The slice count factor is essential:
        // without it every depth collapses into the first slice.
        float logScale = SliceCountConst / Log(farZ / nearZ);
        float logBias = -Log(nearZ) * logScale;

        ReadOnlySpan<GpuLight> lights = (view.Scene != null) ? view.Scene.Lights : default;
        uint lightCount = System.Math.Min((uint)lights.Length, MaxLightsConst);

        uint lightOffset = 0;
        if (lightCount > 0)
        {
            DynamicUniformRange range = m_lightRing.AllocateRange(lightCount);
            if (!range.Ok)
            {
                return binding;
            }

            lights[..(int)lightCount].CopyTo(new Span<GpuLight>(range.Ptr, (int)lightCount));
            lightOffset = range.SlotIndex;
        }

        DynamicUniformRange paramsRange = m_paramsRing.Allocate();
        if (!paramsRange.Ok)
        {
            return binding;
        }

        ClusterBuildParams parameters = new ClusterBuildParams
        {
            GridX = gridX,
            GridY = gridY,
            SliceCount = SliceCountConst,
            TileSize = TileSizeConst,
            NearZ = nearZ,
            FarZ = farZ,
            LogScale = logScale,
            LogBias = logBias,
            LightCount = lightCount,
            LightOffset = lightOffset,
            Orthographic = view.Camera.Projection.IsOrthographic ? 1u : 0u,
            SlotsPerCluster = perCluster,
            ViewMatrix = view.Camera.View,
            InverseProjection = Inverse(view.Camera.Projection),
        };

        *(ClusterBuildParams*)paramsRange.Ptr = parameters;

        BufferHandle offsets = slot.Offsets;
        BufferHandle indices = slot.Indices;
        if (!EnsureBindGroup(ref slot, offsets, indices))
        {
            return binding;
        }

        uint paramsOffset = paramsRange.ByteOffset;
        uint groups = (totalClusters + 63) / 64;
        BindGroupHandle bindGroup = slot.BindGroup;
        ComputePipelineHandle pipeline = m_pipeline;

        RGHandle offsetsHandle = graph.ImportBuffer("cluster.offsets", offsets);
        RGHandle indicesHandle = graph.ImportBuffer("cluster.indices", indices);

        _ = graph.AddComputePass("cluster.build", builder =>
        {
            _ = builder.WriteStorage(offsetsHandle);
            _ = builder.WriteStorage(indicesHandle);

            // The forward pass declares the reads that would keep this alive, but it is
            // declared later, so the pass says so itself.
            _ = builder.HasSideEffects();

            _ = builder.SetComputeExecute(encoder =>
            {
                encoder.SetPipeline(pipeline);
                ReadOnlySpan<uint> dynamicOffsets = [paramsOffset];
                encoder.SetBindGroup(0, bindGroup, dynamicOffsets);
                encoder.Dispatch(groups, 1, 1);
            });
        });

        binding.Offsets = offsets;
        binding.LightIndices = indices;
        binding.Version = slot.BufferVersion;
        binding.OffsetsHandle = offsetsHandle;
        binding.IndicesHandle = indicesHandle;
        binding.GridX = gridX;
        binding.GridY = gridY;
        binding.SliceCount = SliceCountConst;
        binding.TileSize = TileSizeConst;
        binding.ViewportX = view.ViewportX;
        binding.ViewportY = view.ViewportY;
        binding.NearZ = nearZ;
        binding.FarZ = farZ;
        binding.LogScale = logScale;
        binding.LogBias = logBias;
        return binding;
    }

    public void Dispose()
    {
        Shutdown();
        m_paramsRing.Dispose();
        m_lightRing.Dispose();
    }

    private Result CreatePipeline(ShaderModuleHandle compute)
    {
        ComputePipelineDesc desc = new ComputePipelineDesc
        {
            Layout = m_pipelineLayout,
            Compute = new ProgrammableStage(compute, RHI.ShaderStage.Compute),
            Label = "cluster.build",
        };

        if (!m_device.CreateComputePipeline(desc).TryGetValue(out ComputePipelineHandle pipeline))
        {
            m_pipeline = ComputePipelineHandle.Invalid;
            return ErrorCode.Unknown;
        }

        m_pipeline = pipeline;
        return Result.Ok;
    }

    /// Grows a slot's buffers when its cluster count or its lights outgrow them.
    private bool EnsureBuffers(ref Slot slot, uint totalClusters, uint indexCapacity)
    {
        ulong offsetsBytes = (ulong)totalClusters * sizeof(uint) * 2;

        // The shared list.
        ulong indicesBytes = (ulong)indexCapacity * sizeof(uint);

        if (slot.Offsets.IsValid && (offsetsBytes <= slot.OffsetsBytes)
            && (indicesBytes <= slot.IndicesBytes))
        {
            return true;
        }

        // A frame in flight may still be reading the OLD buffers, and the group over them: the
        // device keeps them until it is done.
        ReleaseBuffer(ref slot.Offsets);
        ReleaseBuffer(ref slot.Indices);

        BufferDesc offsetsDesc = new BufferDesc
        {
            Size = offsetsBytes,
            Usage = BufferUsage.Storage,
            Memory = MemoryLocation.GpuOnly,
            Label = "cluster.offsets",
        };

        if (!m_device.CreateBuffer(offsetsDesc).TryGetValue(out slot.Offsets))
        {
            return false;
        }

        BufferDesc indicesDesc = new BufferDesc
        {
            Size = indicesBytes,
            Usage = BufferUsage.Storage,
            Memory = MemoryLocation.GpuOnly,
            Label = "cluster.indices",
        };

        if (!m_device.CreateBuffer(indicesDesc).TryGetValue(out slot.Indices))
        {
            return false;
        }

        slot.OffsetsBytes = offsetsBytes;
        slot.IndicesBytes = indicesBytes;
        slot.BufferVersion++;

        // The slot's group referred to the old buffers, so it goes with them.
        ReleaseBindGroup(ref slot);
        slot.BindGroupOffsets = BufferHandle.Invalid;
        slot.BindGroupIndices = BufferHandle.Invalid;
        return true;
    }

    /// Rebuilds a slot's group when anything it was built over has moved.
    private unsafe bool EnsureBindGroup(ref Slot slot, BufferHandle offsets,
        BufferHandle indices)
    {
        BufferHandle lights = m_lightRing.Buffer;
        bool stable = slot.BindGroup.IsValid
            && (slot.BindGroupParamsGen == m_paramsRing.Generation)
            && (slot.BindGroupLightGen == m_lightRing.Generation)
            && (slot.BindGroupOffsets == offsets) && (slot.BindGroupIndices == indices);
        if (stable)
        {
            return true;
        }

        if (slot.BindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref slot.BindGroup);
        }

        BufferHandle paramsBuffer = m_paramsRing.Buffer;
        if (!paramsBuffer.IsValid || !lights.IsValid || !offsets.IsValid || !indices.IsValid)
        {
            return false;
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.BufferEntry(paramsBuffer, 0, (ulong)sizeof(ClusterBuildParams)),
            BindGroupEntry.BufferEntry(lights, 0, m_lightRing.ByteCapacity),
            BindGroupEntry.BufferEntry(offsets, 0, slot.OffsetsBytes),
            BindGroupEntry.BufferEntry(indices, 0, slot.IndicesBytes),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_layout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle bindGroup))
        {
            return false;
        }

        slot.BindGroup = bindGroup;
        slot.BindGroupParamsGen = m_paramsRing.Generation;
        slot.BindGroupLightGen = m_lightRing.Generation;
        slot.BindGroupOffsets = offsets;
        slot.BindGroupIndices = indices;
        return true;
    }

    private void ReleaseBuffer(ref BufferHandle buffer)
    {
        if (!buffer.IsValid)
        {
            return;
        }

        m_device.DestroyBuffer(ref buffer);
    }

    private void ReleaseBindGroup(ref Slot slot)
    {
        if (!slot.BindGroup.IsValid)
        {
            return;
        }

        m_device.DestroyBindGroup(ref slot.BindGroup);
    }

    private void Shutdown()
    {
        Span<Slot> slots = m_slots.All;
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i].BindGroup.IsValid)
            {
                m_device.DestroyBindGroup(ref slots[i].BindGroup);
            }

            if (slots[i].Offsets.IsValid)
            {
                m_device.DestroyBuffer(ref slots[i].Offsets);
            }

            if (slots[i].Indices.IsValid)
            {
                m_device.DestroyBuffer(ref slots[i].Indices);
            }
        }

        if (m_pipeline.IsValid)
        {
            m_device.DestroyComputePipeline(ref m_pipeline);
        }

        if (m_pipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_pipelineLayout);
        }

        if (m_layout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_layout);
        }
    }

    /// One (view, frame in flight) slot's cluster buffers and the group over them: two views in
    /// one frame must not share buffers, or the second stomps what the first is still reading.
    private struct Slot
    {
        public BufferHandle Offsets;
        public BufferHandle Indices;

        /// The size of the slot's buffers (views can differ).
        public ulong OffsetsBytes;
        public ulong IndicesBytes;

        /// Bumped on reallocation, so a consumer rebuilds its cached group rather than holding
        /// one over an address that has come back around.
        public uint BufferVersion;

        /// The group over the slot's own buffers, so a group is never freed while a frame still
        /// in flight refers to it, and what it was built over.
        public BindGroupHandle BindGroup;
        public uint BindGroupParamsGen;
        public uint BindGroupLightGen;
        public BufferHandle BindGroupOffsets;
        public BufferHandle BindGroupIndices;
    }
}
