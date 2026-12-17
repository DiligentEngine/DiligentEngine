using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.Profiling;
using Diligent.RHI;
using Diligent.Shaders;
using ShaderStage = Diligent.RHI.ShaderStage;

namespace Diligent.Render;

/// The renderer for the mesh categories.
///
/// It owns the forward shader's permutations, the GPU rings and the mesh cache, and records
/// draws for the mesh items it is handed.
///
/// EVERY MESH DRAWS INSTANCED. A run of consecutive draws sharing one mesh and material is issued
/// as one instanced draw, and a lone draw as an instanced draw of one. Each reads the view from a
/// shared per view block and its instances from the instance table (every mesh's record, kept
/// across frames) indexed by the draw's offsets, a storage buffer bound at the draw's own run and
/// read at SV_InstanceID: every instanced draw starts at instance nought, where that index counts
/// from nought on every backend. A transparent draw is never batched with another, because its
/// back to front order has to dominate.
///
/// ONE CLASS IN NINE FILES, as the Beef's one file of four thousand lines: the frame contract and
/// the rings here, then the instance table, the retained mesh scenes, the skinning pool, the
/// instanced sets, the resolve, the pipelines, the material instances and the bind groups each in
/// a partial of their own. DISPOSABLE where the Beef had a destructor: it owns device resources.
public sealed partial class MeshRenderer : Renderer, IDisposable
{
    /// A set not extracted for this many upload frames releases its buffers and bind groups
    /// (the device keeps them for frames in flight), and leaves the pool: per chunk vegetation
    /// sets come and go with the camera, and a set seen once must not pin its buffer for the
    /// rest of the run.
    public const uint MultiMeshEvictFrames = 120;

    /// The dynamic offset alignment, which is what a shadow view slot costs.
    private const ulong ViewSlot = 256;

    /// The view block is larger than one alignment unit, the cascades seeing to that.
    private const ulong ViewDataSlot = 1024;

    /// The view ring's start; it grows to the frame's views.
    private const uint MinViewSlots = 8;

    /// The per view light budget, the clustering doing the narrowing.
    private const uint MaxLights = RenderLimits.MaxLightsPerView;

    /// One per shadow pass and category run, sized with headroom since a slot is tiny.
    private const uint MaxShadowPasses = 256;

    private const uint MaxLocalShadows = RenderLimits.MaxLocalShadowEntries;

    /// The skinning pool: the staging ring and its device mirror START here and GROW, by
    /// powers of two up to the cap, the first frame that needs more.
    ///
    /// Reserving the cap up front cost 128 MB of staging plus 128 MB of VRAM unconditionally,
    /// in a pool that is EMPTY in any scene without skinning. Growth happens in UploadSkinning
    /// before anything has referenced this frame's ring or mirror, so the frame that grows
    /// still skins everything. Each caster's bones are re-emitted per pass, so the usage is the
    /// caster count times its bones times the passes, and the cap is what a stress test needs
    /// at once.
    private const uint InitialBoneMatrices = 1 << 12;

    private const uint MaxBoneMatrices = 1 << 20;

    private const ulong ShBytes = sizeof(float) * 4 * 9;

    private const ulong ProbeBufferBytes = 64 * RenderLimits.MaxReflectionProbes;

    private const int MaxFramesInFlight = 8;

    /// A material instance whose material has not been drawn for this many frames is dropped,
    /// so a stale group stops holding destroyed texture views alive.
    private const uint InstanceEvictFrames = 240;

    /// Above this many items whose records the table already held, they refresh across the job
    /// system.
    private const int ParallelRefreshItems = 4096;

    /// GroupMeshScene's levels of detail, at most.
    private const uint MaxSceneLods = 8;

    /// Visible members below which a grouping sorts on one thread: a job costs more than it saves.
    private const uint ParallelGroupMembers = 4096;

    /// Members a grouping culls in one job: a large batch splits into chunks of this many.
    private const uint GroupChunkMembers = 4096;

    private const uint MaxRingWarnings = 8;

    private static readonly ushort[] Categories =
        [RenderCategories.Opaque, RenderCategories.Masked, RenderCategories.Transparent];

    /// How many dropped-batch warnings have been given; they stop at MaxRingWarnings.
    private static uint s_ringWarnings;

    /// Built on demand per material set layout, so each material's own layout drives its
    /// pipeline and a custom shader needs no change here at all.
    private readonly Dictionary<ulong, PipelineLayoutHandle> m_pipelineLayouts = [];

    private readonly Dictionary<ulong, PipelineLayoutHandle> m_shadowMaskedLayouts = [];

    /// Keyed by the material's IDENTITY, never its reference: a reloaded material can land at
    /// the freed address, and a reference keyed instance would serve the dead one's textures.
    private readonly Dictionary<ulong, InstanceEntry> m_instances = [];

    /// By (scene, entity, slot), mixed into one key; the entry's own fields tell a collision apart.
    private readonly Dictionary<ulong, OverrideInstance> m_overrideInstances = [];

    /// This frame's palettes, keyed by the palette itself.
    ///
    /// The Beef keyed them by the palette's ADDRESS. A C# palette is a ReadOnlyMemory, whose own
    /// equality is exactly that question (the same object, index and length), so it is the key.
    private readonly Dictionary<ReadOnlyMemory<Float4x4>, BoneSlot> m_boneStart = [];

    private readonly List<SkinnedRef> m_skinnedScratch = [];

    /// A depth like draw's ranges, reused.
    private readonly List<DepthLikeRange> m_depthRanges = [];

    /// A pass's runs, joined where they draw alike.
    private readonly InstancedDrawMerger m_drawMerger = new InstancedDrawMerger();

    /// This frame's items whose records the table already held, refreshed across the job system,
    /// and the slot each wrote (InstanceTable.NoSlot for none). Kept between frames for their
    /// capacity.
    private readonly List<MeshRenderData> m_refreshItems = [];

    private readonly List<uint> m_refreshed = [];

    /// The camera prepass fills each opaque run's draw offsets (its records' table slots, its
    /// bone bases) once and records the range here; the forward looks it up and REUSES it rather
    /// than filling it again. Keyed by the view and the run's first item: runs of one mesh and
    /// material split by their slot materials, skinning or fade are apart, and each finds its own.
    /// Cleared each frame.
    private readonly Dictionary<(object View, object RunHead), InstShare> m_instShareCache = [];

    /// This frame's light uploads, one per scene's light list: every view and pass of a scene
    /// reads the same range, so the ring holds each scene's lights once. Cleared each frame.
    ///
    /// Keyed by the LIST itself, where the Beef keyed it by the list's address: a C#
    /// ReadOnlyMemory's own equality is that question (the same object, index and length).
    private readonly Dictionary<ReadOnlyMemory<GpuLight>, LightUpload> m_lightUploads = [];

    /// The last level selected per view and item, persisted ACROSS frames, which is the point
    /// of hysteresis. Bounded by a cap: on overflow it clears wholesale, which costs at worst
    /// one frame of unsmoothed selection.
    private readonly Dictionary<LodKey, uint> m_lodLast = [];

    /// One slot per view: views of different scenes bind different environments in one frame.
    private readonly List<ViewBindGroupSlot> m_viewBindGroups = [];

    /// Each retained mesh scene's records, by its scene (BORROWED keys).
    private readonly Dictionary<MeshScene, RetainedInstances> m_meshScenes = [];

    /// The mesh scenes this frame uploads (UploadMeshScenes), whose poses UploadSkinning slots.
    /// BORROWED, and cleared when the frame finishes: a scene forgotten between frames is never
    /// read again.
    private readonly List<MeshScene> m_frameMeshScenes = [];

    /// GroupMeshScene's scratch for a skinned batch's level: the members with bones, and those
    /// without.
    private readonly List<uint> m_sceneSkinnedSlots = [];

    private readonly List<uint> m_sceneSkinnedObjects = [];
    private readonly List<uint> m_sceneBindSlots = [];
    private readonly List<uint> m_sceneBindObjects = [];

    /// GroupMeshScene's scratch: a batch's visible members' slots and objects, by level of detail.
    private readonly List<List<uint>> m_sceneLodSlots = [];
    private readonly List<List<uint>> m_sceneLodObjects = [];

    /// Each mesh scene's batches this frame, by its scene (BORROWED keys); dropped with the
    /// scene's records (ForgetMeshScene).
    private readonly Dictionary<MeshScene, MeshSceneBatches> m_sceneBatches = [];

    /// The camera views' groupings, reused by their own view's other pass in a frame (and kept
    /// between frames for their capacity), and the one every other pass groups into.
    private readonly List<MeshSceneGrouping> m_viewGroupings = [];

    private readonly MeshSceneGrouping m_passGrouping = new MeshSceneGrouping();

    /// GroupMeshScene's stand in for a batch's level as it is drawn. (A member's level is picked
    /// with a stand in of each grouping job's own.)
    private readonly MeshRenderData m_sceneHead = new MeshRenderData();

    private readonly Dictionary<ulong, MultiMeshSet> m_multiMeshSets = [];

    /// Per (view, frame in flight), grown to the most views one frame draws.
    private readonly ViewSlots<ClusterSlot> m_clusterSlots = new ViewSlots<ClusterSlot>();

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;
    private readonly PipelineStateCache m_psoCache;
    private readonly MaterialSystem m_materials;
    private readonly GpuMeshCache m_meshes;
    private readonly uint m_framesInFlight;

    /// One slot per distinct view block a frame: a view's runs and passes share one.
    private readonly ViewUniformRing m_viewRing;

    private readonly DynamicUniformRing m_shadowViewRing;
    private readonly DynamicUniformRing m_offsetsRing;
    private readonly DynamicUniformRing m_lightRing;
    private readonly DynamicUniformRing m_localShadowRing;

    /// The skinning STAGING ring, written once a frame and copied to the device.
    private readonly DynamicUniformRing m_boneRing;

    /// Every plain mesh's record (world, last frame's world, tint), written once a frame before
    /// any pass and only when it changed; its CPU mirror is the motion history. Every mesh draw
    /// reads it by slot (MeshDrawOffsets.InstanceIndex).
    private readonly InstanceTable m_instanceTable;

    /// Every drawn material's constants, for the shaders that read them there.
    private readonly MaterialTable m_materialTable;

    /// Bound in the table's place while it has no buffer.
    private BufferHandle m_noMaterialsBuffer = BufferHandle.Invalid;

    /// Scratch: a material's constants, encoded; and the records of the run being resolved.
    private readonly List<byte> m_constants = [];
    private readonly List<MeshDrawOffsets> m_runRecords = [];

    /// SetViewCount, and the offsets ring's slots for this frame's draws (PrepareFrame).
    private uint m_viewCount = 1;
    private uint m_drawSlots;

    private uint m_frameIndex;

    /// A monotonically rising count of frames prepared, which the instance eviction clocks on.
    private uint m_frameClock;

    private BindGroupLayoutHandle m_viewLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupLayoutHandle m_instanceLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupLayoutHandle m_clusterLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupLayoutHandle m_shadowViewLayout = BindGroupLayoutHandle.Invalid;

    private PipelineLayoutHandle m_shadowPipelineLayoutInstanced = PipelineLayoutHandle.Invalid;

    /// A standard material, used by any draw that carries none. It flows through the same
    /// data driven path as any other, so there is nothing special about the case.
    private Material? m_defaultMaterial;

    /// The per frame slots the pool is currently sized for.
    private uint m_boneSlotsWanted = InitialBoneMatrices;

    /// A device local mirror of the staging ring. Skinning is read across many passes, the
    /// forward and every cascade, so a host visible buffer would stream the same matrices over
    /// the bus once per read; one copy a frame makes the rest land at device bandwidth.
    private BufferHandle m_boneDevice = BufferHandle.Invalid;

    private ulong m_boneDeviceBytes;

    /// Bumped on recreation, which invalidates the groups that bind it.
    private uint m_boneDeviceGeneration;

    /// A run whose item has no slot (resolved outside a frame's upload) cannot draw; said once.
    private bool m_noSlotLogged;

    /// SetSceneLights: what the light ring is sized for.
    private uint m_sceneLights;

    /// The first overflow is said once.
    private bool m_lightOverflowLogged;

    /// The CURRENT view's, borrowed from its slot.
    private BindGroupHandle m_viewBindGroup = BindGroupHandle.Invalid;

    /// The frame's writes for the GPU as profiler counters, registered on first use.
    private bool m_frameBytesCounters;
    private uint m_offsetsBytesCounter;
    private uint m_instanceBytesCounter;
    private uint m_viewBytesCounter;
    private uint m_lightBytesCounter;
    private uint m_boneBytesCounter;
    private uint m_sceneBytesCounter;
    private uint m_sceneDrawsCounter;

    /// The frame's mesh scene uploads.
    private ulong m_sceneBytes;

    /// The frame's draws from mesh scenes' batches, every pass.
    private uint m_sceneDraws;

    private BindGroupHandle m_shadowViewBindGroup = BindGroupHandle.Invalid;
    private uint m_shadowViewBindGroupGeneration;
    private uint m_shadowViewBindGroupBoneGeneration;
    private BindGroupHandle m_instanceBindGroup = BindGroupHandle.Invalid;

    /// The InstanceSet a per frame instanced batch binds: no fade, each instance its own id.
    private BufferHandle m_noFadeSetBuffer = BufferHandle.Invalid;

    private uint m_instanceBindGroupGeneration;

    /// The offsets ring's generation m_instanceBindGroup binds.
    private uint m_instanceBindGroupOffsetsGeneration;

    /// The material table it binds.
    private BufferHandle m_instanceBindGroupMaterials = BufferHandle.Invalid;

    /// The device's storage buffer offset alignment, in bytes: where each draw's offsets run
    /// starts, since a draw binds its run as a dynamic offset into the instance set.
    private uint m_offsetsAlign = 16;

    private SamplerHandle m_shadowSampler = SamplerHandle.Invalid;
    private TextureHandle m_dummyShadowTexture = TextureHandle.Invalid;
    private TextureViewHandle m_dummyShadowView = TextureViewHandle.Invalid;
    private TextureViewHandle m_activeShadowView = TextureViewHandle.Invalid;
    private ulong m_activeShadowGeneration;

    /// The dummy depth textures are bound, and statically sampled by the shader, on a frame
    /// with no real caster, but they live OUTSIDE the graph, so the barrier solver never moves
    /// them out of their undefined initial state. They are transitioned once, the first time
    /// the encoder is held, so the layout always matches what the descriptor expects.
    private bool m_dummyDepthInit;

    private TextureHandle m_dummyAtlasTexture = TextureHandle.Invalid;
    private TextureViewHandle m_dummyAtlasView = TextureViewHandle.Invalid;
    private TextureViewHandle m_activeAtlasView = TextureViewHandle.Invalid;
    private ulong m_activeAtlasGeneration;

    private uint m_localShadowBase;
    private uint m_localShadowPassCount;
    private uint m_captureFacePasses;

    /// The pick passes re-emitting the draws this frame.
    private uint m_pickPasses;

    /// The shadow passes' caster draws this frame, every view's together.
    private uint m_shadowCasterDraws;

    private SamplerHandle m_envSampler = SamplerHandle.Invalid;
    private BufferHandle m_dummyShBuffer = BufferHandle.Invalid;
    private TextureHandle m_dummyCube = TextureHandle.Invalid;
    private TextureViewHandle m_dummyCubeView = TextureViewHandle.Invalid;
    private TextureHandle m_dummyBrdf = TextureHandle.Invalid;
    private TextureViewHandle m_dummyBrdfView = TextureViewHandle.Invalid;

    private TextureHandle m_dummyProbeCube = TextureHandle.Invalid;
    private TextureViewHandle m_dummyProbeCubeView = TextureViewHandle.Invalid;
    private BufferHandle m_dummyProbeBuffer = BufferHandle.Invalid;
    private TextureViewHandle m_activeProbeCube = TextureViewHandle.Invalid;
    private BufferHandle m_activeProbeBuffer = BufferHandle.Invalid;
    private uint m_activeProbeCount;

    /// The shared offsets ramp, which serves EVERY set: the first component indexes that set's
    /// own buffer, so one static ramp does for all of them. Bound for the depth prepass, the
    /// forward and every shadow cascade. {i, nought, nought, nought} for m_rampCapacity instances,
    /// then the same in the pick pass's layout (its ids nought, so a set picks as its
    /// InstanceSet's entity), m_rampCapacity entries further on: a multiple of sixteen, so the
    /// pick part starts on the strictest storage offset alignment.
    private BufferHandle m_rampBuffer = BufferHandle.Invalid;

    private uint m_rampCapacity;
    private uint m_multiMeshFrame;

    private BufferHandle m_dummyClusterOffsets = BufferHandle.Invalid;
    private BufferHandle m_dummyClusterIndices = BufferHandle.Invalid;
    private BindGroupHandle m_dummyClusterBindGroup = BindGroupHandle.Invalid;

    private bool m_ready;

    public MeshRenderer(IDevice device, ShaderSystem shaderSystem, PipelineStateCache psoCache,
        MaterialSystem materialSystem, uint framesInFlight)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_shaders = shaderSystem;
        m_psoCache = psoCache;
        m_materials = materialSystem;
        m_framesInFlight = (framesInFlight < 1) ? 1 : framesInFlight;
        m_clusterSlots.SetFramesInFlight(m_framesInFlight);
        m_meshes = new GpuMeshCache(device, m_framesInFlight);

        m_viewRing = new ViewUniformRing(device, framesInFlight, ViewDataSlot, MinViewSlots,
            "mesh.view");
        m_shadowViewRing = new DynamicUniformRing(device, framesInFlight, ViewSlot,
            BufferUsage.Uniform | BufferUsage.CopyDst, "mesh.shadowView");
        m_instanceTable = new InstanceTable(device, framesInFlight);
        m_materialTable = new MaterialTable(device, framesInFlight);
        m_offsetsRing = new DynamicUniformRing(device, framesInFlight,
            (ulong)Unsafe.SizeOf<MeshDrawOffsets>(),
            BufferUsage.StorageRead | BufferUsage.CopyDst, "mesh.offsets");
        m_lightRing = new DynamicUniformRing(device, framesInFlight,
            (ulong)Unsafe.SizeOf<GpuLight>(), BufferUsage.StorageRead | BufferUsage.CopyDst,
            "mesh.lights");
        m_localShadowRing = new DynamicUniformRing(device, framesInFlight,
            (ulong)Unsafe.SizeOf<GpuLocalShadow>(),
            BufferUsage.StorageRead | BufferUsage.CopyDst, "mesh.localShadows");
        m_boneRing = new DynamicUniformRing(device, framesInFlight,
            (ulong)Unsafe.SizeOf<Float4x4>(), BufferUsage.CopySrc, "mesh.bones.staging");
    }

    // ==================== The frame contract ====================

    public override ReadOnlySpan<ushort> SupportedCategories => Categories;

    /// The view slots this frame has used (distinct view blocks).
    public uint ViewSlotsUsed => m_viewRing.FrameSlots;

    /// The per frame slots the pool holds. It grows on demand, and the tests pin that.
    public uint BonePoolSlotsPerFrame => m_boneRing.SlotsPerFrame;

    public static uint InitialBonePoolSlots => InitialBoneMatrices;

    /// Light slots the ring holds per frame, and those this frame's uploads took.
    public uint LightSlotsPerFrame => m_lightRing.SlotsPerFrame;

    public uint LightSlotsUsed => m_lightRing.FrameAllocatedSlots;

    /// The instance table, the frame's per object records (the instances at set one).
    public InstanceTable InstanceRecords => m_instanceTable;

    /// The instances a set's per region slice holds for `count` live ones: rounded up to a
    /// multiple of 16, so every region's byte offset, capacity times the instance stride, is a
    /// multiple of 16 strides, which covers the strictest storage buffer offset alignment any
    /// backend asks for. An odd count bound region one unaligned and WebGPU refused the bind
    /// group where Vulkan had accepted it.
    public static uint MultiMeshRegionCapacity(uint count) => (count + 15) & ~15u;

    /// The variant flags a material's active effects turn on: an effect group is active while its
    /// gate is above nought in the material's values, and an active effect adds its flag (WIND
    /// for the Wind group). The renderer knows that rule, not what any effect does. A material
    /// with no active effect keeps the variants it had, so a scene without one renders exactly as
    /// it did before effects existed. Read from the shared material: a per entity override of a
    /// gate does not switch the variant (the pipeline is chosen per material), it only changes the
    /// values an already active effect draws with.
    public static ShaderFlags MaterialEffectFlags(Material? material)
    {
        ShaderFlags flags = ShaderFlags.None;
        if (material == null)
        {
            return flags;
        }

        foreach (MaterialEffectGroup group in material.EffectGroups)
        {
            if (group.IsActiveByDefault)
            {
                flags |= group.Flag;
            }
        }

        return flags;
    }

    /// The per frame slots the draw offsets ring needs. Each camera pass (the
    /// depth prepass, the forward, a probe face, a pick) re-emits at most the views' draws;
    /// each shadow pass (a cascade, a local tile) at most its scene's casters, which the camera
    /// does not cull. Sized for the larger of the two in every pass, so neither can starve the
    /// other.
    public static uint InstanceSlotsPerFrame(uint maxDraws, uint casterDraws, uint shadowPasses,
        uint extraCameraPasses)
    {
        uint largest = System.Math.Max(casterDraws, maxDraws);
        return largest * (2 + shadowPasses + extraCameraPasses);
    }

    public Result Initialize()
    {
        // Set nought is the frame contract every material plugs into: the view block at a
        // dynamic offset, the light list, the shadow maps and their comparison sampler, the
        // skinning pool, the environment products and the probes. Shadows fold in here rather
        // than taking a set of their own, the budget being four SETS and not four bindings.
        BindGroupLayoutEntry viewEntry = BindGroupLayoutEntry.UniformBuffer(0,
            ShaderStage.Vertex | ShaderStage.Fragment);
        viewEntry.HasDynamicOffset = true;

        BindGroupLayoutEntry lightEntry = BindGroupLayoutEntry.StorageBuffer(0,
            ShaderStage.Fragment, true, (uint)Unsafe.SizeOf<GpuLight>());

        BindGroupLayoutEntry shadowTexEntry = BindGroupLayoutEntry.SampledTexture(1,
            ShaderStage.Fragment, TextureViewDimension.Texture2DArray);
        shadowTexEntry.TextureSampleType = TextureSampleType.Depth;

        BindGroupLayoutEntry atlasTexEntry = BindGroupLayoutEntry.SampledTexture(2,
            ShaderStage.Fragment, TextureViewDimension.Texture2DArray);
        atlasTexEntry.TextureSampleType = TextureSampleType.Depth;

        BindGroupLayoutEntry localShadowEntry = BindGroupLayoutEntry.StorageBuffer(3,
            ShaderStage.Fragment, true, (uint)Unsafe.SizeOf<GpuLocalShadow>());

        BindGroupLayoutEntry shadowSamplerEntry = new BindGroupLayoutEntry
        {
            Binding = 0,
            Visibility = ShaderStage.Fragment,
            Type = BindingType.ComparisonSampler,
        };

        BindGroupLayoutEntry boneEntry = BindGroupLayoutEntry.StorageBuffer(4, ShaderStage.Vertex,
            true, (uint)Unsafe.SizeOf<Float4x4>());
        BindGroupLayoutEntry iblShEntry = BindGroupLayoutEntry.StorageBuffer(5,
            ShaderStage.Fragment, true, 16);
        BindGroupLayoutEntry prefilterEntry = BindGroupLayoutEntry.SampledTexture(6,
            ShaderStage.Fragment, TextureViewDimension.TextureCube);
        BindGroupLayoutEntry brdfEntry = BindGroupLayoutEntry.SampledTexture(7,
            ShaderStage.Fragment, TextureViewDimension.Texture2D);
        BindGroupLayoutEntry envSamplerEntry = BindGroupLayoutEntry.Sampler(1,
            ShaderStage.Fragment);
        BindGroupLayoutEntry probeEntry = BindGroupLayoutEntry.SampledTexture(8,
            ShaderStage.Fragment, TextureViewDimension.TextureCubeArray);
        BindGroupLayoutEntry probeBufferEntry = BindGroupLayoutEntry.StorageBuffer(9,
            ShaderStage.Fragment, true, (uint)Unsafe.SizeOf<GpuProbe>());

        BindGroupLayoutEntry[] set0 =
        [
            viewEntry, lightEntry, shadowTexEntry, atlasTexEntry, localShadowEntry,
            shadowSamplerEntry, boneEntry, iblShEntry, prefilterEntry, brdfEntry,
            envSamplerEntry, probeEntry, probeBufferEntry,
        ];

        BindGroupLayoutDesc set0Desc = new BindGroupLayoutDesc
        {
            Entries = set0,
        };

        if (!m_device.CreateBindGroupLayout(set0Desc).TryGetValue(out m_viewLayout))
        {
            return ErrorCode.Unknown;
        }

        // Set one: the per instance structured buffer, the draw's InstanceSet block (its fade
        // window, instance count and set pick id), and the draw's per instance offsets, bound at
        // the draw's own run by a dynamic offset (DrawOffsets, read at SV_InstanceID: every
        // instanced draw starts at instance nought, where SV_InstanceID counts from nought on
        // every backend).
        m_offsetsAlign = System.Math.Max(16u, m_device.Features.MinStorageBufferOffsetAlignment);
        m_offsetsRing.SetDynamicWindow(true);
        {
            BindGroupLayoutEntry offsetsEntry = BindGroupLayoutEntry.StorageBuffer(2,
                ShaderStage.Vertex, true, (uint)Unsafe.SizeOf<MeshDrawOffsets>());
            offsetsEntry.HasDynamicOffset = true;
            BindGroupLayoutEntry[] instanceEntries =
            [
                BindGroupLayoutEntry.StorageBuffer(0, ShaderStage.Vertex, true,
                    (uint)Unsafe.SizeOf<MeshInstanceData>()),
                BindGroupLayoutEntry.UniformBuffer(1, ShaderStage.Vertex),
                offsetsEntry,
                BindGroupLayoutEntry.StorageBuffer(3, ShaderStage.Vertex | ShaderStage.Fragment, true,
                    MaterialTable.RowBytes),
            ];

            BindGroupLayoutDesc desc = new BindGroupLayoutDesc
            {
                Entries = instanceEntries,
            };

            if (!m_device.CreateBindGroupLayout(desc).TryGetValue(out m_instanceLayout))
            {
                return ErrorCode.Unknown;
            }
        }

        // The InstanceSet every per frame instanced batch binds: no fade, each instance its own id.
        if (!CreateNoFadeSet() || !CreateNoMaterialsBuffer())
        {
            return ErrorCode.Unknown;
        }

        // Set two, the material, is NOT a fixed layout here: it is derived per material from
        // that material's own property list, and the pipeline layout assembled around it. That
        // is what makes the renderer material driven, a custom shader with a different
        // property set getting its own layout and pipeline with no change to this file.

        // Set three, the clustered light lists.
        BindGroupLayoutEntry[] set3 =
        [
            BindGroupLayoutEntry.StorageBuffer(0, ShaderStage.Fragment, true, 8),
            BindGroupLayoutEntry.StorageBuffer(1, ShaderStage.Fragment, true, 4),
        ];

        BindGroupLayoutDesc set3Desc = new BindGroupLayoutDesc
        {
            Entries = set3,
        };

        if (!m_device.CreateBindGroupLayout(set3Desc).TryGetValue(out m_clusterLayout))
        {
            return ErrorCode.Unknown;
        }

        // The depth only path: a vertex stage and a two set layout, the light's view and the
        // SAME object or instance layouts the forward uses, so those groups are reused. The view
        // is the pixel stage's too: a masked surface's depth and pick pixel stages run its
        // Surface() at the view's camera position and time (ShadowCamera and SceneTime,
        // PickCamera and SceneTime).
        BindGroupLayoutEntry shadowViewEntry = BindGroupLayoutEntry.UniformBuffer(0,
            ShaderStage.Vertex | ShaderStage.Fragment);
        shadowViewEntry.HasDynamicOffset = true;

        // Its set nought carries the skinning pool too, so a skinned caster deforms its shadow.
        BindGroupLayoutEntry[] shadowSet0 =
        [
            shadowViewEntry,
            BindGroupLayoutEntry.StorageBuffer(4, ShaderStage.Vertex, true,
                (uint)Unsafe.SizeOf<Float4x4>()),
        ];

        BindGroupLayoutDesc shadowSet0Desc = new BindGroupLayoutDesc
        {
            Entries = shadowSet0,
        };

        if (!m_device.CreateBindGroupLayout(shadowSet0Desc).TryGetValue(out m_shadowViewLayout))
        {
            return ErrorCode.Unknown;
        }

        m_shadowPipelineLayoutInstanced = MakePipelineLayout2(m_shadowViewLayout,
            m_instanceLayout);
        if (!m_shadowPipelineLayoutInstanced.IsValid)
        {
            return ErrorCode.Unknown;
        }

        m_defaultMaterial = MaterialPresets.CreatePbr("__default_pbr");
        if (m_defaultMaterial == null)
        {
            return ErrorCode.Unknown;
        }

        if (CreateShadowResources().IsError)
        {
            return ErrorCode.Unknown;
        }

        return CreateDummyClusters();
    }

    /// This frame's directional shadow map, or an invalid view for the single pixel stand in.
    public override void SetShadowMap(TextureViewHandle shadowMap, ulong generation)
    {
        m_activeShadowView = shadowMap.IsValid ? shadowMap : m_dummyShadowView;

        // The stand in never changes.
        m_activeShadowGeneration = shadowMap.IsValid ? generation : 0;
    }

    /// This frame's local light atlas, under the same contract. Each tile re-emits the casters,
    /// so the pass count feeds the ring sizing.
    public override void SetShadowAtlas(TextureViewHandle atlas, ulong generation, uint passCount)
    {
        m_activeAtlasView = atlas.IsValid ? atlas : m_dummyAtlasView;
        m_activeAtlasGeneration = atlas.IsValid ? generation : 0;
        m_localShadowPassCount = atlas.IsValid ? passCount : 0;
    }

    public override void SetPickPasses(uint passes) => m_pickPasses = passes;

    /// Each probe capture face is a forward pass of its own, so they count into the rings.
    public override void SetCaptureFacePasses(uint passes) => m_captureFacePasses = passes;

    public override void SetShadowCasterDraws(uint draws) => m_shadowCasterDraws = draws;

    public override void SetSceneLights(uint lights) => m_sceneLights = lights;

    public override void SetViewCount(uint views) => m_viewCount = System.Math.Max(views, 1);

    /// This frame's probes. An invalid view falls back to the stand ins and a count of nought,
    /// which keeps the shading on the global environment's reflection.
    public override void SetProbes(TextureViewHandle cubeArray, BufferHandle probeBuffer,
        uint count)
    {
        bool has = cubeArray.IsValid && probeBuffer.IsValid && (count > 0);
        m_activeProbeCube = has ? cubeArray : m_dummyProbeCubeView;
        m_activeProbeBuffer = has ? probeBuffer : m_dummyProbeBuffer;
        m_activeProbeCount = has ? count : 0;
    }

    /// Uploads this frame's local shadow entries, bound whole: the shader reads them at the
    /// base stamped into each view's block.
    public override unsafe void UploadLocalShadows(ReadOnlySpan<GpuLocalShadow> entries,
        uint frameIndex)
    {
        m_localShadowBase = 0;
        if (entries.IsEmpty || !m_ready)
        {
            return;
        }

        uint count = (uint)entries.Length;
        if (count > MaxLocalShadows)
        {
            count = MaxLocalShadows;
        }

        DynamicUniformRange range = m_localShadowRing.AllocateRange(count);
        if (range.Ok)
        {
            entries[..(int)count].CopyTo(new Span<GpuLocalShadow>(range.Ptr, (int)count));
            m_localShadowBase = range.SlotIndex;
        }
    }

    /// Sizes every ring for the WHOLE frame's draws once, and opens this frame's region.
    public override void PrepareFrame(uint maxDraws, uint frameIndex)
    {
        m_ready = false;
        m_frameClock++;
        ForgetLastFramesGroupings();
        PruneStaleMaterialInstances();
        PruneOverrideInstances();

        // And the streams of meshes gone or rebuilt in place.
        m_meshes.Tick();

        if (maxDraws == 0)
        {
            return;
        }

        // The capacity covers every pass that RE-EMITS draws: the depth prepass and the forward,
        // one per cascade, one per local shadow tile, one per probe capture face and pick. Under
        // counting overflows the rings, and an allocation that fails is a draw that disappears:
        // sizing the shadow passes by the VIEW'S draws let a scene's off camera casters starve the
        // camera's own, so meshes vanished with their shadows still drawn. Each run starts on the
        // storage offset alignment, so a run may skip up to that many slots less one: room for
        // every run to skip them (each run at least one slot).
        m_drawSlots = InstanceSlotsPerFrame(maxDraws, m_shadowCasterDraws,
            (uint)ShadowCascades.Count + m_localShadowPassCount,
            m_captureFacePasses + m_pickPasses);
        uint drawCap = m_drawSlots * OffsetsAlignSlots;

        // A pick pass takes a shadow view slot each, as a shadow pass does.
        uint shadowViewCap = MaxShadowPasses + m_pickPasses;

        if (!m_shadowViewRing.Reserve(shadowViewCap) || !m_offsetsRing.Reserve(drawCap)
            || !m_lightRing.Reserve(System.Math.Max(MaxLights, m_sceneLights))
            || !m_localShadowRing.Reserve(MaxLocalShadows)
            || !m_boneRing.Reserve(m_boneSlotsWanted))
        {
            return;
        }

        if (!EnsureBoneDevice())
        {
            return;
        }

        if (!EnsureShadowViewBindGroup())
        {
            return;
        }

        // The view ring holds the views the last frame drew, and a probe's faces when one captures
        // this frame: a face missing its slot would bake an empty probe.
        if (!m_viewRing.BeginFrame(frameIndex, m_captureFacePasses))
        {
            return;
        }

        m_frameIndex = frameIndex;
        m_shadowViewRing.BeginFrame(frameIndex);
        m_offsetsRing.BeginFrame(frameIndex);
        m_lightRing.BeginFrame(frameIndex);
        m_lightUploads.Clear();
        m_localShadowRing.BeginFrame(frameIndex);
        m_boneRing.BeginFrame(frameIndex);

        // Per frame: the prepass fills it and the forward reuses it, the offsets being scoped
        // to this frame's region of the ring.
        m_instShareCache.Clear();
        m_ready = true;
    }

    public override void FinishFrame()
    {
        PublishFrameBytes();

        // A scene forgotten between frames is never read again.
        m_frameMeshScenes.Clear();
        m_sceneBytes = 0;
        m_sceneDraws = 0;

        // Scoped per ring: unmapping is where the backend flushes its shadow, and on a
        // backend that emulates mapping that is the most expensive thing in the frame.
        // Split so the report names WHICH ring rather than just the total.
        using (GlobalProfiler.ProfileScope("Finish.ViewRing"))
        {
            m_viewRing.EndFrame();
        }

        using (GlobalProfiler.ProfileScope("Finish.ShadowViewRing"))
        {
            m_shadowViewRing.EndFrame();
        }

        using (GlobalProfiler.ProfileScope("Finish.BoneRing"))
        {
            m_boneRing.EndFrame();
        }

        using (GlobalProfiler.ProfileScope("Finish.OffsetsRing"))
        {
            m_offsetsRing.EndFrame();
        }

        m_ready = false;
    }

    public void Dispose()
    {
        Shutdown();

        // The rings own device buffers of their own.
        m_viewRing.Dispose();
        m_shadowViewRing.Dispose();
        m_offsetsRing.Dispose();
        m_lightRing.Dispose();
        m_localShadowRing.Dispose();
        m_boneRing.Dispose();
        m_instanceTable.Dispose();
        m_materialTable.Dispose();
        m_meshes.Dispose();
        m_defaultMaterial = null;
    }

    /// The draw offsets slots one storage offset alignment spans: a run may skip up to this many
    /// less one to start on it.
    private uint OffsetsAlignSlots
    {
        get
        {
            uint entry = (uint)Unsafe.SizeOf<MeshDrawOffsets>();
            return System.Math.Max(1u, (m_offsetsAlign + entry - 1) / entry);
        }
    }

    private static double RingBytes(DynamicUniformRing ring) =>
        (double)ring.FrameAllocatedSlots * (double)ring.SlotSize;

    /// A batch the draw offsets ring could not take is dropped; say so, a few times, rather than
    /// leave a mesh silently missing from a pass.
    private void WarnInstanceRingFull(string pass, uint wanted)
    {
        if (s_ringWarnings >= MaxRingWarnings)
        {
            return;
        }

        s_ringWarnings++;
        string suppressed = (s_ringWarnings == MaxRingWarnings)
            ? " Further such warnings suppressed." : string.Empty;
        GlobalLogger.Log(LogLevel.Warning,
            $"MeshRenderer: the draw offsets ring is full: a {pass} batch of {wanted} instances was dropped ({m_offsetsRing.FrameAllocatedSlots} slots already used this frame).{suppressed}");
    }

    private unsafe bool CreateNoFadeSet()
    {
        BufferDesc desc = new BufferDesc
        {
            Size = (ulong)Unsafe.SizeOf<MeshInstanceSetData>(),
            Usage = BufferUsage.Uniform | BufferUsage.CopyDst,
            Memory = MemoryLocation.CpuToGpu,
            Label = "mesh.instance-set.unfaded",
        };

        if (!m_device.CreateBuffer(desc).TryGetValue(out m_noFadeSetBuffer))
        {
            return false;
        }

        MeshInstanceSetData* mapped = (MeshInstanceSetData*)m_device.Map(m_noFadeSetBuffer);
        if (mapped != null)
        {
            *mapped = new MeshInstanceSetData();
            m_device.Unmap(m_noFadeSetBuffer);
        }

        return true;
    }

    /// What this frame wrote for the GPU, per kind, as profiler counters (a measurement reads
    /// them): the rings are mapped memory the device's own counters never see.
    private void PublishFrameBytes()
    {
        Profiler? profiler = GlobalProfiler.Current;
        if ((profiler == null) || !profiler.Armed)
        {
            return;
        }

        if (!m_frameBytesCounters)
        {
            m_offsetsBytesCounter = profiler.RegisterCounter("mesh.offsets bytes",
                CounterUnit.Bytes);
            m_instanceBytesCounter = profiler.RegisterCounter("mesh.instances bytes",
                CounterUnit.Bytes);
            m_viewBytesCounter = profiler.RegisterCounter("mesh.views bytes", CounterUnit.Bytes);
            m_lightBytesCounter = profiler.RegisterCounter("mesh.lights bytes", CounterUnit.Bytes);
            m_boneBytesCounter = profiler.RegisterCounter("mesh.bones bytes", CounterUnit.Bytes);
            m_sceneBytesCounter = profiler.RegisterCounter("mesh.scene bytes", CounterUnit.Bytes);
            m_sceneDrawsCounter = profiler.RegisterCounter("mesh.scene draws", CounterUnit.Count);
            m_frameBytesCounters = true;
        }

        profiler.SetCounter(m_offsetsBytesCounter, RingBytes(m_offsetsRing));
        profiler.SetCounter(m_instanceBytesCounter, m_instanceTable.FrameStats.Bytes);
        profiler.SetCounter(m_viewBytesCounter,
            ((double)m_viewRing.FrameSlots * ViewDataSlot) + RingBytes(m_shadowViewRing));
        profiler.SetCounter(m_lightBytesCounter,
            RingBytes(m_lightRing) + RingBytes(m_localShadowRing));
        profiler.SetCounter(m_boneBytesCounter, RingBytes(m_boneRing));
        profiler.SetCounter(m_sceneBytesCounter, m_sceneBytes);
        profiler.SetCounter(m_sceneDrawsCounter, m_sceneDraws);
    }

    private void Shutdown()
    {
        // The instances first: disposing them tells the still live material system, which owns
        // and destroys their data driven groups.
        foreach (KeyValuePair<ulong, InstanceEntry> pair in m_instances)
        {
            pair.Value.Instance.Dispose();
        }

        m_instances.Clear();
        foreach (KeyValuePair<ulong, OverrideInstance> pair in m_overrideInstances)
        {
            pair.Value.Instance?.Dispose();
        }

        m_overrideInstances.Clear();
        m_meshes.Clear();

        Span<ViewBindGroupSlot> viewSlots = CollectionsMarshal.AsSpan(m_viewBindGroups);
        for (int i = 0; i < viewSlots.Length; i++)
        {
            if (viewSlots[i].Group.IsValid)
            {
                m_device.DestroyBindGroup(ref viewSlots[i].Group);
            }
        }

        m_viewBindGroups.Clear();

        // Borrowed from a slot, and already destroyed above.
        m_viewBindGroup = BindGroupHandle.Invalid;

        if (m_shadowViewBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_shadowViewBindGroup);
        }

        if (m_instanceBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_instanceBindGroup);
        }

        foreach (KeyValuePair<MeshScene, RetainedInstances> pair in m_meshScenes)
        {
            ReleaseBindGroup(pair.Value.Group);

            // Its buffer goes with it.
            pair.Value.Gpu.Dispose();
        }

        m_meshScenes.Clear();
        m_sceneBatches.Clear();
        if (m_noFadeSetBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref m_noFadeSetBuffer);
        }

        if (m_noMaterialsBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref m_noMaterialsBuffer);
        }

        if (m_boneDevice.IsValid)
        {
            m_device.DestroyBuffer(ref m_boneDevice);
            m_boneDeviceBytes = 0;
        }

        if (m_dummyShadowView.IsValid)
        {
            m_device.DestroyTextureView(ref m_dummyShadowView);
        }

        if (m_dummyShadowTexture.IsValid)
        {
            m_device.DestroyTexture(ref m_dummyShadowTexture);
        }

        if (m_dummyAtlasView.IsValid)
        {
            m_device.DestroyTextureView(ref m_dummyAtlasView);
        }

        if (m_dummyAtlasTexture.IsValid)
        {
            m_device.DestroyTexture(ref m_dummyAtlasTexture);
        }

        if (m_shadowSampler.IsValid)
        {
            m_device.DestroySampler(ref m_shadowSampler);
        }

        if (m_dummyCubeView.IsValid)
        {
            m_device.DestroyTextureView(ref m_dummyCubeView);
        }

        if (m_dummyCube.IsValid)
        {
            m_device.DestroyTexture(ref m_dummyCube);
        }

        if (m_dummyBrdfView.IsValid)
        {
            m_device.DestroyTextureView(ref m_dummyBrdfView);
        }

        if (m_dummyBrdf.IsValid)
        {
            m_device.DestroyTexture(ref m_dummyBrdf);
        }

        if (m_dummyProbeCubeView.IsValid)
        {
            m_device.DestroyTextureView(ref m_dummyProbeCubeView);
        }

        if (m_dummyProbeCube.IsValid)
        {
            m_device.DestroyTexture(ref m_dummyProbeCube);
        }

        if (m_dummyProbeBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref m_dummyProbeBuffer);
        }

        if (m_dummyShBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref m_dummyShBuffer);
        }

        if (m_envSampler.IsValid)
        {
            m_device.DestroySampler(ref m_envSampler);
        }

        foreach (KeyValuePair<ulong, MultiMeshSet> pair in m_multiMeshSets)
        {
            MultiMeshSet set = pair.Value;
            for (int r = 0; r < MultiMeshSet.MaxFramesInFlight; r++)
            {
                if (set.InstanceBindGroups[r].IsValid)
                {
                    m_device.DestroyBindGroup(ref set.InstanceBindGroups[r]);
                }
            }

            if (set.InstanceBuffer.IsValid)
            {
                m_device.DestroyBuffer(ref set.InstanceBuffer);
            }

            if (set.OffsetsBuffer.IsValid)
            {
                m_device.DestroyBuffer(ref set.OffsetsBuffer);
            }

            if (set.SetBuffer.IsValid)
            {
                m_device.DestroyBuffer(ref set.SetBuffer);
            }
        }

        m_multiMeshSets.Clear();

        if (m_rampBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref m_rampBuffer);
            m_rampCapacity = 0;
        }

        Span<ClusterSlot> clusterSlots = m_clusterSlots.All;
        for (int i = 0; i < clusterSlots.Length; i++)
        {
            if (clusterSlots[i].Group.IsValid)
            {
                m_device.DestroyBindGroup(ref clusterSlots[i].Group);
            }
        }

        if (m_dummyClusterBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_dummyClusterBindGroup);
        }

        if (m_dummyClusterOffsets.IsValid)
        {
            m_device.DestroyBuffer(ref m_dummyClusterOffsets);
        }

        if (m_dummyClusterIndices.IsValid)
        {
            m_device.DestroyBuffer(ref m_dummyClusterIndices);
        }

        foreach (KeyValuePair<ulong, PipelineLayoutHandle> pair in m_pipelineLayouts)
        {
            PipelineLayoutHandle layout = pair.Value;
            if (layout.IsValid)
            {
                m_device.DestroyPipelineLayout(ref layout);
            }
        }

        m_pipelineLayouts.Clear();

        foreach (KeyValuePair<ulong, PipelineLayoutHandle> pair in m_shadowMaskedLayouts)
        {
            PipelineLayoutHandle layout = pair.Value;
            if (layout.IsValid)
            {
                m_device.DestroyPipelineLayout(ref layout);
            }
        }

        m_shadowMaskedLayouts.Clear();

        if (m_shadowPipelineLayoutInstanced.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_shadowPipelineLayoutInstanced);
        }

        if (m_viewLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_viewLayout);
        }

        if (m_instanceLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_instanceLayout);
        }

        if (m_clusterLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_clusterLayout);
        }

        if (m_shadowViewLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_shadowViewLayout);
        }

        // The rings free their own buffers, the device still being valid past this point.
    }

    /// Where one skinning palette landed in the shared pool, in MATRIX units.
    private struct BoneSlot
    {
        public uint Base;
        public uint PrevBase;
    }

    /// A palette to upload. The current and previous palettes, and how many matrices the
    /// current holds. A per entity caster writes a current and a previous slab, for the
    /// motion vectors; a crowd's POSE POOL writes only its palettes.
    private struct SkinnedRef
    {
        public ReadOnlyMemory<Float4x4> Current;
        public ReadOnlyMemory<Float4x4> Previous;
        public uint Count;
        public bool HasPrevious;
    }

    /// The depth prepass's filled instance range, for the forward to reuse.
    private struct InstShare
    {
        public ulong OffsetsByteOffset;
        public uint Count;
    }

    /// One view's set nought group and everything it was built against.
    private struct ViewBindGroupSlot
    {
        public BindGroupHandle Group;
        public uint ViewGeneration;
        public uint LightGeneration;
        public uint LocalGeneration;
        public uint BoneGeneration;
        public TextureViewHandle Shadow;
        public ulong ShadowGeneration;
        public TextureViewHandle Atlas;
        public ulong AtlasGeneration;
        public ulong IblGeneration;
        public TextureViewHandle Prefilter;
        public TextureViewHandle ProbeCube;
        public BufferHandle ProbeBuffer;
    }

    /// A material instance and when it was last drawn.
    private struct InstanceEntry
    {
        public MaterialInstance Instance;
        public uint LastFrame;
    }

    /// A mesh's own instance of the material in one of its slots, for the properties it sets
    /// for itself alone (MeshRenderData.Overrides).
    private struct OverrideInstance
    {
        public ulong Scene;
        public ulong EntityId;
        public uint Slot;
        public ulong MaterialUid;

        /// The overrides' version last applied; meaningless until Applied.
        public uint Version;

        public bool Applied;

        /// m_frameClock when a draw last used it.
        public uint LastFrame;

        public MaterialInstance? Instance;
    }

    /// One scene's light upload this frame.
    private struct LightUpload
    {
        public uint Offset;
        public uint Count;
    }

    /// A view's set three group for one frame in flight, and what it was built over.
    private struct ClusterSlot
    {
        public BindGroupHandle Group;
        public BufferHandle Offsets;
        public uint Version;
    }
}
