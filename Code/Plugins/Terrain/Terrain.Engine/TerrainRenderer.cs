using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Render;
using Diligent.RHI;
using Diligent.Shaders;
using static Diligent.Core.Math;

namespace Terrain;

/// The chunked geo mipmap terrain drawer.
///
/// ONE 65 by 65 grid vertex buffer and one index buffer PER LEVEL are uploaded once; every
/// chunk draws that shared grid, placed and height displaced in the vertex shader from a per
/// chunk uniform and the height texture. Resolving is where the per view work lives, since
/// resolving alone holds the camera: it replays the foundation's chunk extract, which is the
/// same tested quadtree cull and coverage level selection the CPU path uses, and emits one
/// indexed draw per visible chunk at its level.
///
/// The bind sets are the view, the chunk, the height texture, and the splat material.
public sealed unsafe class TerrainRenderer : Renderer, IDisposable
{
    /// A terrain allocates a view slot per PASS, so this bounds how many terrains a scene
    /// draws before the ring runs dry.
    /// The view ring's start: terrains a frame draws before it grows.
    private const uint MaxTerrains = 8;

    /// Matches ShadowCascades.Count.
    private const uint CascadeCount = 4;

    /// GpuTerrainView (672 bytes; the pick pass's GpuTerrainPickView, 144, shares the slot),
    /// padded up to the dynamic uniform alignment.
    private const ulong ViewSlotSize = 768;

    /// GpuTerrainChunk, six pairs and two scalars (56 bytes), padded the same way.
    private const ulong ChunkSlotSize = 256;

    /// How many texture views the material set carries, which is what its cache compares.
    private const int MaterialViewCount = 11;

    private static readonly ushort[] Categories = [RenderCategories.Opaque];

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;

    private readonly DynamicUniformRing m_viewRing;
    private readonly DynamicUniformRing m_chunkRing;

    private readonly Dictionary<TextureViewHandle, HeightBindGroup> m_heightBindGroups = [];
    private readonly Dictionary<TextureViewHandle, HeightHoleBindGroup> m_heightHoleBindGroups = [];
    private readonly Dictionary<TextureViewHandle, MaterialBindGroup> m_materialBindGroups = [];

    /// Scratch, reused per terrain: resolving is single threaded.
    private readonly List<ChunkDraw> m_draws = [];

    private BindGroupLayoutHandle m_viewLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupLayoutHandle m_chunkLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupLayoutHandle m_heightLayout = BindGroupLayoutHandle.Invalid;

    /// Set two for a holed chunk: the height texture plus the mask and its sampler.
    private BindGroupLayoutHandle m_heightHoleLayout = BindGroupLayoutHandle.Invalid;
    private BindGroupLayoutHandle m_materialLayout = BindGroupLayoutHandle.Invalid;

    /// The colour pass binds all four sets.
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;

    /// The depth pass leaves the material out, so the backend's rule that every declared set
    /// is bound holds without a spurious bind.
    private PipelineLayoutHandle m_depthPipelineLayout = PipelineLayoutHandle.Invalid;

    /// The HOLES twins of both, set two carrying the mask.
    private PipelineLayoutHandle m_holePipelineLayout = PipelineLayoutHandle.Invalid;
    private PipelineLayoutHandle m_holeDepthPipelineLayout = PipelineLayoutHandle.Invalid;

    private BufferHandle m_gridVertexBuffer = BufferHandle.Invalid;
    private uint m_gridVertexCount;
    private readonly LodMesh[] m_lodMeshes = new LodMesh[TerrainMesh.MaxChunkLod + 1];

    private BindGroupHandle m_viewBindGroup = BindGroupHandle.Invalid;
    private uint m_viewBindGroupGeneration;
    private TextureViewHandle m_viewBindGroupShadow = TextureViewHandle.Invalid;
    private ulong m_viewBindGroupShadowGeneration;

    /// The depth and shadow cast pass keeps its OWN view group, bound to the stand in shadow
    /// map rather than the live cascade being written: a cascade cast would otherwise sample
    /// its own render attachment.
    private BindGroupHandle m_depthViewBindGroup = BindGroupHandle.Invalid;
    private uint m_depthViewBindGroupGeneration;
    private TextureViewHandle m_depthViewBindGroupShadow = TextureViewHandle.Invalid;
    private ulong m_depthViewBindGroupShadowGeneration;

    private BindGroupHandle m_chunkBindGroup = BindGroupHandle.Invalid;
    private uint m_chunkBindGroupGeneration;

    /// Repeat and trilinear, for the base and the palette slices. The splat rasters are read
    /// exactly, so they have no sampler at all.
    private SamplerHandle m_albedoSampler = SamplerHandle.Invalid;

    /// The hole mask's bilinear clamp sampler: the rim is that mask's half iso line.
    private SamplerHandle m_holeSampler = SamplerHandle.Invalid;

    /// The stand ins an absent slot binds: zero weights read as pure base, and a white base
    /// leaves the albedo untinted.
    private TextureHandle m_whiteTexture = TextureHandle.Invalid;
    private TextureViewHandle m_whiteView = TextureViewHandle.Invalid;
    private TextureHandle m_zeroWeightTexture = TextureHandle.Invalid;
    private TextureViewHandle m_zeroWeightView = TextureViewHandle.Invalid;
    private TextureHandle m_zeroIndexTexture = TextureHandle.Invalid;
    private TextureViewHandle m_zeroIndexView = TextureViewHandle.Invalid;
    private TextureHandle m_whiteArrayTexture = TextureHandle.Invalid;
    private TextureViewHandle m_whiteArrayView = TextureViewHandle.Invalid;
    private TextureHandle m_flatNormalTexture = TextureHandle.Invalid;
    private TextureViewHandle m_flatNormalView = TextureViewHandle.Invalid;
    private TextureHandle m_flatNormalArrayTexture = TextureHandle.Invalid;
    private TextureViewHandle m_flatNormalArrayView = TextureViewHandle.Invalid;
    private TextureHandle m_defaultOrmTexture = TextureHandle.Invalid;
    private TextureViewHandle m_defaultOrmView = TextureViewHandle.Invalid;
    private TextureHandle m_defaultOrmArrayTexture = TextureHandle.Invalid;
    private TextureViewHandle m_defaultOrmArrayView = TextureViewHandle.Invalid;
    private TextureHandle m_midHeightTexture = TextureHandle.Invalid;
    private TextureViewHandle m_midHeightView = TextureViewHandle.Invalid;
    private TextureHandle m_midHeightArrayTexture = TextureHandle.Invalid;
    private TextureViewHandle m_midHeightArrayView = TextureViewHandle.Invalid;
    private TextureHandle m_opaqueMaskArrayTexture = TextureHandle.Invalid;
    private TextureViewHandle m_opaqueMaskArrayView = TextureViewHandle.Invalid;

    /// One float, holding a tile scale of one.
    private BufferHandle m_dummyTileBuffer = BufferHandle.Invalid;

    /// The shadow receive pair: the comparison sampler, and a one by one array depth map bound
    /// when no caster exists this frame, so the set stays complete.
    private SamplerHandle m_shadowSampler = SamplerHandle.Invalid;
    private TextureHandle m_dummyShadowTexture = TextureHandle.Invalid;
    private TextureViewHandle m_dummyShadowView = TextureViewHandle.Invalid;

    /// BORROWED: the cascade array, or the stand in.
    private TextureViewHandle m_activeShadowView = TextureViewHandle.Invalid;
    private ulong m_activeShadowGeneration;

    /// The stand in depth left its undefined layout once, so a caster less frame never samples
    /// an image that was never written.
    private bool m_dummyDepthInitialized;

    /// The colour pass, and its HOLES twin for a holed chunk.
    private ColorPso m_colorPso = new ColorPso();
    private ColorPso m_holeColorPso = new ColorPso();

    /// Nought is the camera prepass, which takes no bias; one is the shadow cascade, biased and
    /// clamped; two is a local light's shadow, biased and not clamped.
    private readonly DepthPso[] m_depthPso = new DepthPso[3];
    private readonly DepthPso[] m_holeDepthPso = new DepthPso[3];
    private PickPso m_pickPso = new PickPso();
    private PickPso m_holePickPso = new PickPso();
    private TextureFormat m_depthFormat = TextureFormat.Undefined;

    private uint m_frameChunks;
    private uint m_maxChunksSeen;

    /// Chunk ring allocations ASKED FOR this frame across all passes, which sizes the ring.
    private uint m_frameChunkAllocations;
    private uint m_maxChunkAllocations;

    /// View ring allocations asked for this frame, which sizes the ring.
    private uint m_frameViewAllocations;
    private uint m_maxViewAllocations;
    private bool m_overflowLogged;
    private bool m_skirtsEnabled = true;

    public TerrainRenderer(IDevice device, ShaderSystem shaders, uint framesInFlight)
    {
        m_device = device;
        m_shaders = shaders;

        m_viewRing = new DynamicUniformRing(device, framesInFlight, ViewSlotSize,
            BufferUsage.Uniform | BufferUsage.CopyDst, "terrain.view");
        m_chunkRing = new DynamicUniformRing(device, framesInFlight, ChunkSlotSize,
            BufferUsage.Uniform | BufferUsage.CopyDst, "terrain.chunk");
    }

    public override ReadOnlySpan<ushort> SupportedCategories => Categories;

    /// The peak chunk draw count seen so far, which is above nought only once a frame actually
    /// emitted terrain draws, and so only once the pipeline, and with it the shaders, built.
    public uint MaxChunksDrawn => m_maxChunksSeen;

    /// Slots the view and chunk rings hold per frame.
    public uint ViewSlotsPerFrame => m_viewRing.SlotsPerFrame;

    public uint ChunkSlotsPerFrame => m_chunkRing.SlotsPerFrame;

    /// The colour pipeline and the camera prepass's, for the suite that checks a multisampled
    /// view's sample count reaches both. INTERNAL, where the Beef's case reached in with
    /// [Friend].
    internal RenderPipelineHandle ColorPipeline => m_colorPso.Pso;

    internal RenderPipelineHandle PrepassPipeline => m_depthPso[0].Pso;

    public Result Initialize()
    {
        if (CreateLayouts().IsError)
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        if (CreateGridBuffers().IsError)
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        if (CreateShadowResources().IsError)
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        if (CreateMaterialFallbacks().IsError)
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        UploadFallbackPixels();
        return Result.Ok;
    }

    public override void PrepareFrame(uint maxDraws, uint frameIndex)
    {
        const uint Chunk = 4096;

        // Each terrain takes a view slot PER PASS: the colour pass, the depth prepass, and one
        // per cascade. Both rings are sized from the most a frame ASKED for, failed
        // allocations included: counting only the ones that fit kept a full ring full, and the
        // terrains or chunks past it never drew.
        uint perTerrainViews = MaxTerrains * (2 + CascadeCount);
        uint wantViews = System.Math.Max(
            System.Math.Max(perTerrainViews, (maxDraws == 0) ? 1 : maxDraws),
            m_maxViewAllocations);
        _ = m_viewRing.Reserve(wantViews);

        uint wantChunks = ((m_maxChunkAllocations + Chunk - 1) / Chunk) * Chunk;
        _ = m_chunkRing.Reserve((wantChunks == 0) ? Chunk : wantChunks);

        m_viewRing.BeginFrame(frameIndex);
        m_chunkRing.BeginFrame(frameIndex);

        m_frameChunks = 0;
        m_frameChunkAllocations = 0;
        m_frameViewAllocations = 0;
    }

    public override unsafe void Resolve(RenderRecordContext context,
        ReadOnlySpan<DrawItem> items, List<ResolvedDraw> outDraws)
    {
        ArgumentNullException.ThrowIfNull(outDraws);

        if (items.IsEmpty)
        {
            return;
        }

        m_depthFormat = context.DepthFormat;

        RenderPipelineHandle pso = EnsurePipeline(context.ColorFormat, context.SampleCount);
        if (!pso.IsValid)
        {
            return;
        }

        BindGroupHandle viewBindGroup = EnsureViewBindGroup();
        BindGroupHandle chunkBindGroup = EnsureChunkBindGroup();
        if (!viewBindGroup.IsValid || !chunkBindGroup.IsValid)
        {
            return;
        }

        Float4x4 projection = (context.View != null)
            ? context.View.Camera.Projection
            : Float4x4.Identity();
        Float3 sun = FindSun(context);

        foreach (DrawItem item in items)
        {
            // OURS ONLY. Dispatchers group runs by renderer id, but a foreign item slipping
            // through and being cast here is silent corruption rather than a failed draw.
            if (item.Data?.RendererId != RendererId)
            {
                continue;
            }

            if ((item.Data is not TerrainRenderData data) || data.Chunks.IsEmpty
                || data.Nodes.IsEmpty || !data.HeightView.IsValid || (data.ChunkCount == 0))
            {
                continue;
            }

            m_frameViewAllocations++;
            DynamicUniformRange viewRange = m_viewRing.Allocate();
            if (!viewRange.Ok)
            {
                LogRingOverflow();
                continue;
            }

            // The vertex shader works in WORLD space, with the placement applied there rather
            // than folded into the view projection, so the pixel shader can shadow sample the
            // world position against the world space cascade matrices.
            GpuTerrainView uniforms = new GpuTerrainView
            {
                ChunkToWorld = data.ChunkToWorld,
                ViewProj = context.ViewProj,
                View = context.ViewMatrix,
                PrevViewProj = context.PrevViewProj,
                LightDir = new Float3(sun.X, sun.Y, sun.Z),
                CameraPos = context.CameraPos,
                Jitter = context.Jitter,
                PrevJitter = context.PrevJitter,
                ShadowUvYSign = m_device.NeedsClipSpaceYFlip ? 1.0f : -1.0f,
            };

            // A cascade count of nought leaves the shader fully lit, which is what a scene
            // with no directional caster wants.
            if (context.Cascades.Valid)
            {
                for (int c = 0; c < (int)CascadeCount; c++)
                {
                    uniforms.CascadeViewProj[c] = context.Cascades.ViewProjection[c];
                }

                uniforms.CascadeSplitFar = new Float4(context.Cascades.SplitFar[0],
                    context.Cascades.SplitFar[1], context.Cascades.SplitFar[2],
                    context.Cascades.SplitFar[3]);
                uniforms.CascadeTexelSize = new Float4(context.Cascades.TexelWorldSize[0],
                    context.Cascades.TexelWorldSize[1], context.Cascades.TexelWorldSize[2],
                    context.Cascades.TexelWorldSize[3]);

                // The caster light's own biases (in texels, which the shader scales by the
                // cascade's world texel size) and strength.
                uniforms.CascadeCount = CascadeCount;
                uniforms.CascadeLayerBase = context.CascadeLayerBase;
                uniforms.ShadowNormalBias = context.Cascades.NormalBias;
                uniforms.ShadowDepthBias = context.Cascades.DepthBias;
                uniforms.ShadowStrength = context.Cascades.Strength;
                uniforms.ShadowFarFade = context.Cascades.FarFade;
            }

            bool hasWeights = data.WeightView.IsValid && data.IndexView.IsValid
                && data.PaletteArrayView.IsValid && (data.PaletteCount > 0);
            uniforms.PaletteCount = data.PaletteCount;
            uniforms.WeightsBound = hasWeights ? 1u : 0u;
            uniforms.BaseTileScale = data.BaseTileScale;
            uniforms.BaseBound = data.BaseAlbedoView.IsValid ? 1u : 0u;

            // Height blending off leaves the linear weighting, byte for byte.
            bool heightBound = data.BaseHeightView.IsValid || data.HeightArrayView.IsValid;
            uniforms.HeightBlendContrast = data.HeightBlendContrast;
            uniforms.HeightMapsBound = heightBound ? 1u : 0u;

            // And the coverage multiply is skipped the same way.
            uniforms.MaskMapsBound = data.MaskArrayView.IsValid ? 1u : 0u;

            *(GpuTerrainView*)viewRange.Ptr = uniforms;

            BuildDraws(context, data, projection);
            if (m_draws.Count == 0)
            {
                continue;
            }

            BindGroupHandle heightBindGroup = EnsureHeightBindGroup(data.HeightView);
            BindGroupHandle materialBindGroup = EnsureMaterialBindGroup(data);
            if (!heightBindGroup.IsValid || !materialBindGroup.IsValid)
            {
                continue;
            }

            // A cut terrain also carries the HOLES twin and the mask set, for its holed chunks.
            RenderPipelineHandle holePso = data.HoleView.IsValid
                ? EnsurePipeline(context.ColorFormat, context.SampleCount, true)
                : RenderPipelineHandle.Invalid;
            BindGroupHandle holeBindGroup = data.HoleView.IsValid
                ? EnsureHeightHoleBindGroup(data.HeightView, data.HoleView)
                : BindGroupHandle.Invalid;

            ReadOnlySpan<TerrainChunk> chunks = data.Chunks.Span;
            foreach (ChunkDraw draw in m_draws)
            {
                uint lod = System.Math.Min(draw.Lod, TerrainMesh.MaxChunkLod);

                // The shared grid, or a holed chunk's own buffers.
                LodMesh mesh = m_lodMeshes[(int)lod];
                if (!SelectChunkMesh(data, (uint)draw.ChunkIndex, lod, ref mesh))
                {
                    continue;
                }

                if (!mesh.IndexBuffer.IsValid || (mesh.IndexCount == 0))
                {
                    continue;
                }

                m_frameChunkAllocations++;
                DynamicUniformRange chunkRange = m_chunkRing.Allocate();
                if (!chunkRange.Ok)
                {
                    LogRingOverflow();
                    continue;
                }

                m_frameChunks++;

                *(GpuTerrainChunk*)chunkRange.Ptr =
                    MakeChunkUniforms(data, chunks[draw.ChunkIndex]);

                bool holed = chunks[draw.ChunkIndex].HasHoles && holePso.IsValid
                    && holeBindGroup.IsValid;

                outDraws.Add(new ResolvedDraw
                {
                    Pso = holed ? holePso : pso,
                    ViewSet = viewBindGroup,
                    ViewDynamic = true,
                    ViewOffset = viewRange.ByteOffset,
                    DrawSet = chunkBindGroup,
                    DrawDynamic = true,
                    DrawOffset = chunkRange.ByteOffset,
                    MaterialSet = holed ? holeBindGroup : heightBindGroup,
                    ClusterSet = materialBindGroup,
                    VertexBuffer0 = m_gridVertexBuffer,
                    IndexBuffer = mesh.IndexBuffer,
                    IndexFormat = IndexFormat.UInt32,

                    // The skirtless pass draws the surface prefix alone, which is what proves
                    // the skirts are what plug the seams.
                    IndexCount = m_skirtsEnabled ? mesh.IndexCount : mesh.SurfaceIndexCount,
                    InstanceCount = 1,
                });
            }
        }
    }

    /// The depth only cast: the camera prepass, and each cascade. The same cull and level
    /// selection, but a vertex only pipeline and SURFACE indices alone, the skirts being a
    /// shading fix rather than geometry anything should cast from.
    public override void ResolveDepthOnly(RenderRecordContext context,
        ReadOnlySpan<DrawItem> items, List<ResolvedDraw> outDraws) =>
        ResolveDepthLike(context, items, outDraws, false);

    /// The terrain as a PICK ID writer: the depth cast with the pick fragment, every chunk
    /// carrying the terrain entity's id through the view slot.
    public override void ResolvePickIds(RenderRecordContext context,
        ReadOnlySpan<DrawItem> items, List<ResolvedDraw> outDraws) =>
        ResolveDepthLike(context, items, outDraws, true);

    public override void FinishFrame()
    {
        m_maxChunksSeen = System.Math.Max(m_maxChunksSeen, m_frameChunks);
        m_maxChunkAllocations = System.Math.Max(m_maxChunkAllocations, m_frameChunkAllocations);
        m_maxViewAllocations = System.Math.Max(m_maxViewAllocations, m_frameViewAllocations);

        m_viewRing.EndFrame();
        m_chunkRing.EndFrame();
    }

    /// This frame's cascade array; null means no caster, which binds the stand in and samples
    /// fully lit. Terrain takes only the directional cascades, so the local atlas hook stays
    /// as the base leaves it.
    public override void SetShadowMap(TextureViewHandle shadowMap, ulong generation)
    {
        m_activeShadowView = shadowMap.IsValid ? shadowMap : m_dummyShadowView;
        m_activeShadowGeneration = shadowMap.IsValid ? generation : 0;
    }

    /// Terrain has no skinning. It takes this hook, the only one holding the OUTER encoder
    /// before any pass opens, purely to move the stand in shadow depth out of its undefined
    /// layout ONCE: a caster less frame would otherwise sample an image that was never
    /// written, which the validation layers reject.
    public override void UploadSkinning(ReadOnlySpan<ExtractedScene> scenes,
        ICommandEncoder encoder)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        if (!m_dummyDepthInitialized && m_dummyShadowTexture.IsValid)
        {
            encoder.TransitionTexture(m_dummyShadowTexture, ResourceState.Undefined,
                ResourceState.DepthStencilRead);
            m_dummyDepthInitialized = true;
        }
    }

    /// Draws the level seam skirts, on by default. Off draws the surface alone, which is what
    /// proves the skirts plug the cracks: a skirtless mixed level frame leaks the background
    /// through its seams.
    public void SetSkirtsEnabled(bool enabled) => m_skirtsEnabled = enabled;

    public void Dispose()
    {
        Shutdown();
        m_viewRing.Dispose();
        m_chunkRing.Dispose();
    }

    /// A chunk with holes draws its OWN buffers, which the render data carries per chunk; a
    /// chunk cut everywhere draws nothing; every other chunk draws the shared grid the caller
    /// already put in `mesh`.
    ///
    /// False means there is nothing to draw for this chunk at this level.
    private static bool SelectChunkMesh(TerrainRenderData data, uint chunkIndex, uint lod,
        ref LodMesh mesh)
    {
        TerrainChunk chunk = data.Chunks.Span[(int)chunkIndex];
        if (chunk.AllCut)
        {
            return false;
        }

        if (!chunk.HasHoles)
        {
            return true;
        }

        ReadOnlySpan<HoledChunkMesh> holedMeshes = data.HoledMeshes.Span;
        for (uint i = 0; i < data.HoledMeshCount; i++)
        {
            HoledChunkMesh holed = holedMeshes[(int)i];
            if (holed.ChunkIndex != chunkIndex)
            {
                continue;
            }

            mesh.IndexBuffer = holed.IndexBuffers[(int)lod];
            mesh.IndexCount = holed.IndexCounts[(int)lod];
            mesh.SurfaceIndexCount = holed.SurfaceIndexCounts[(int)lod];
            return mesh.IndexBuffer.IsValid && (mesh.IndexCount != 0);
        }

        // A holed chunk without its buffers, which a failed upload leaves, draws nothing.
        return false;
    }

    /// The scene's sun, as a direction TO the light: the first directional light, falling back
    /// to a fixed key so terrain is never unlit. Point and spot lights are not read here.
    private static Float3 FindSun(RenderRecordContext context)
    {
        Float3 sun = Normalized(new Float3(0.35f, 0.82f, 0.45f));

        foreach (GpuLight light in context.Lights.Span)
        {
            if (light.Type >= 0.5f)
            {
                continue;
            }

            float length = Length(light.DirectionWS);
            if (length > 1.0e-4f)
            {
                sun = light.DirectionWS * (-1.0f / length);
            }

            break;
        }

        return sun;
    }

    private static GpuTerrainChunk MakeChunkUniforms(TerrainRenderData data, TerrainChunk chunk)
    {
        // How far the skirt ring drops below the surface to plug a seam, bounded by the
        // chunk's own relief, since a seam cannot mismatch by more than that, with a floor for
        // near flat ground. Only ever visible AT a crack, so being generous costs nothing.
        float skirtDepth = Max(1.0f, 0.5f * (chunk.Bounds.Max.Y - chunk.Bounds.Min.Y));

        return new GpuTerrainChunk
        {
            OriginXZ = new Float2(chunk.Bounds.Min.X, chunk.Bounds.Min.Z),
            SizeXZ = new Float2(chunk.Bounds.Max.X - chunk.Bounds.Min.X,
                chunk.Bounds.Max.Z - chunk.Bounds.Min.Z),
            TexelBase = new Float2(chunk.GridX0, chunk.GridZ0),
            TexelSpan = new Float2(TerrainMesh.ChunkQuads, TerrainMesh.ChunkQuads),
            HeightRange = new Float2(data.MinY, data.MaxY),
            GridSize = new Float2(data.GridSize, data.GridSize),
            SkirtDepth = skirtDepth,
        };
    }

    /// The depth pass's sample count: the camera prepass is multisampled with the scene pass
    /// (its depth is the forward's), shadow maps never are.
    private static uint DepthSamples(RenderRecordContext context) =>
        context.DepthPrepass ? System.Math.Max((uint)context.SampleCount, 1u) : 1u;

    private static bool SameViews(ReadOnlySpan<TextureViewHandle> a,
        ReadOnlySpan<TextureViewHandle> b)
    {
        for (int i = 0; i < MaterialViewCount; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }

        return true;
    }

    private static void Write(ITransferBatch batch, TextureHandle texture,
        ReadOnlySpan<byte> pixel, TextureDataLayout layout)
    {
        if (!texture.IsValid)
        {
            return;
        }

        batch.WriteTexture(texture, pixel, layout, new Extent3D(1, 1, 1));
    }

    private unsafe void ResolveDepthLike(RenderRecordContext context,
        ReadOnlySpan<DrawItem> items, List<ResolvedDraw> outDraws, bool pick)
    {
        ArgumentNullException.ThrowIfNull(outDraws);

        if (items.IsEmpty)
        {
            return;
        }

        if (!pick)
        {
            m_depthFormat = context.DepthFormat;
        }

        RenderPipelineHandle pso = pick
            ? EnsurePickPipeline(context.ColorFormat, context.DepthFormat)
            : EnsureDepthPipeline(context.DepthFormat, !context.DepthPrepass,
                context.ClampShadowCasters, DepthSamples(context));
        BindGroupHandle viewBindGroup = EnsureDepthViewBindGroup();
        BindGroupHandle chunkBindGroup = EnsureChunkBindGroup();
        if (!pso.IsValid || !viewBindGroup.IsValid || !chunkBindGroup.IsValid)
        {
            return;
        }

        Float4x4 projection = (context.View != null)
            ? context.View.Camera.Projection
            : Float4x4.Identity();

        foreach (DrawItem item in items)
        {
            if (item.Data?.RendererId != RendererId)
            {
                continue;
            }

            if ((item.Data is not TerrainRenderData data) || data.Chunks.IsEmpty
                || data.Nodes.IsEmpty || !data.HeightView.IsValid || (data.ChunkCount == 0))
            {
                continue;
            }

            m_frameViewAllocations++;
            DynamicUniformRange viewRange = m_viewRing.Allocate();
            if (!viewRange.Ok)
            {
                LogRingOverflow();
                continue;
            }

            if (pick)
            {
                // The pick vertex shader's own block (TerrainPickView): the placement, the
                // cropped projection and the id, in the slot the colour pass's view uses.
                *(GpuTerrainPickView*)viewRange.Ptr = new GpuTerrainPickView
                {
                    ChunkToWorld = data.ChunkToWorld,
                    ViewProj = context.ViewProj,
                    PickIndex = EntityTag.Index(data.EntityId) + 1,
                    PickGeneration = EntityTag.Generation(data.EntityId),
                };
            }
            else
            {
                // The depth vertex shader reads the placement and the view projection alone;
                // the rest of the slot goes unread.
                *(GpuTerrainView*)viewRange.Ptr = new GpuTerrainView
                {
                    ChunkToWorld = data.ChunkToWorld,
                    ViewProj = context.ViewProj,
                };
            }

            BuildDraws(context, data, projection);
            if (m_draws.Count == 0)
            {
                continue;
            }

            BindGroupHandle heightBindGroup = EnsureHeightBindGroup(data.HeightView);
            if (!heightBindGroup.IsValid)
            {
                continue;
            }

            RenderPipelineHandle holePso = RenderPipelineHandle.Invalid;
            BindGroupHandle holeBindGroup = BindGroupHandle.Invalid;
            if (data.HoleView.IsValid)
            {
                holePso = pick
                    ? EnsurePickPipeline(context.ColorFormat, context.DepthFormat, true)
                    : EnsureDepthPipeline(context.DepthFormat, !context.DepthPrepass,
                        context.ClampShadowCasters, DepthSamples(context), true);
                holeBindGroup = EnsureHeightHoleBindGroup(data.HeightView, data.HoleView);
            }

            ReadOnlySpan<TerrainChunk> chunks = data.Chunks.Span;
            foreach (ChunkDraw draw in m_draws)
            {
                uint lod = System.Math.Min(draw.Lod, TerrainMesh.MaxChunkLod);
                LodMesh mesh = m_lodMeshes[(int)lod];
                if (!SelectChunkMesh(data, (uint)draw.ChunkIndex, lod, ref mesh))
                {
                    continue;
                }

                if (!mesh.IndexBuffer.IsValid || (mesh.SurfaceIndexCount == 0))
                {
                    continue;
                }

                m_frameChunkAllocations++;
                DynamicUniformRange chunkRange = m_chunkRing.Allocate();
                if (!chunkRange.Ok)
                {
                    LogRingOverflow();
                    continue;
                }

                *(GpuTerrainChunk*)chunkRange.Ptr =
                    MakeChunkUniforms(data, chunks[draw.ChunkIndex]);

                bool holed = chunks[draw.ChunkIndex].HasHoles && holePso.IsValid
                    && holeBindGroup.IsValid;

                outDraws.Add(new ResolvedDraw
                {
                    Pso = holed ? holePso : pso,
                    ViewSet = viewBindGroup,
                    ViewDynamic = true,
                    ViewOffset = viewRange.ByteOffset,
                    DrawSet = chunkBindGroup,
                    DrawDynamic = true,
                    DrawOffset = chunkRange.ByteOffset,

                    // The vertex shader displaces from the height texture, so the depth pass
                    // needs it just as much as the colour one; a holed chunk's set carries the
                    // mask too.
                    MaterialSet = holed ? holeBindGroup : heightBindGroup,
                    VertexBuffer0 = m_gridVertexBuffer,
                    IndexBuffer = mesh.IndexBuffer,
                    IndexFormat = IndexFormat.UInt32,
                    IndexCount = mesh.SurfaceIndexCount,
                    InstanceCount = 1,
                });
            }
        }
    }

    /// A ring ran out this frame: the rest of it waits for the next frame, which holds what
    /// this one asked for. Said the first time.
    private void LogRingOverflow()
    {
        if (!m_overflowLogged)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"TerrainRenderer: the view or chunk ring is full; it grows next frame");
            m_overflowLogged = true;
        }
    }

    // ==================== Per terrain draw building ====================

    private void BuildDraws(RenderRecordContext context, TerrainRenderData data,
        in Float4x4 projection)
    {
        // A LOCAL space frustum, with the placement folded in, matches the chunks' own local
        // bounds.
        BoundingFrustum frustum = new BoundingFrustum(data.ChunkToWorld * context.ViewProj);

        TerrainChunks.ExtractVisibleChunkDraws(data.Nodes.Span[..(int)data.NodeCount],
            data.Chunks.Span[..(int)data.ChunkCount], data.ChunkToWorld, context.ViewMatrix,
            projection, frustum, data.Thresholds[..(int)data.ThresholdCount], data.LodBias,
            m_draws);

        // A camera independent pass, which a local shadow tile is, casts every visible chunk
        // at the COARSEST level: a shadow is never finer than any view shows. The cascades
        // carry the owning camera's view, so their levels already match the main view's.
        if (context.View == null)
        {
            for (int i = 0; i < m_draws.Count; i++)
            {
                ChunkDraw draw = m_draws[i];
                draw.Lod = TerrainMesh.MaxChunkLod;
                m_draws[i] = draw;
            }
        }
    }

    // ==================== Bind groups ====================

    /// The forward pass's view group, whose shadow slot is the LIVE cascade array, or the
    /// stand in when nothing cast this frame.
    private BindGroupHandle EnsureViewBindGroup() =>
        BuildViewBindGroup(m_activeShadowView, m_activeShadowGeneration, ref m_viewBindGroup,
            ref m_viewBindGroupGeneration, ref m_viewBindGroupShadow,
            ref m_viewBindGroupShadowGeneration);

    /// The depth pass's own, whose shadow slot is ALWAYS the stand in. The depth shaders never
    /// sample it, and during a cascade cast the live cascade IS the render attachment: binding
    /// it here too is a read and write of one image in a single scope, which the backends
    /// reject. The stand in is never an attachment, so it is always safe.
    private BindGroupHandle EnsureDepthViewBindGroup() =>
        BuildViewBindGroup(m_dummyShadowView, 0, ref m_depthViewBindGroup,
            ref m_depthViewBindGroupGeneration, ref m_depthViewBindGroupShadow,
            ref m_depthViewBindGroupShadowGeneration);

    private BindGroupHandle BuildViewBindGroup(TextureViewHandle shadowView,
        ulong shadowGeneration, ref BindGroupHandle bindGroup, ref uint bindGroupGeneration,
        ref TextureViewHandle cachedShadow, ref ulong cachedShadowGeneration)
    {
        uint generation = m_viewRing.Generation;

        // Rebuilt on a ring roll over, or on a change of the bound shadow map. The generation
        // is checked beside the handle because a freed view's handle comes back around.
        if (bindGroup.IsValid && (bindGroupGeneration == generation)
            && (cachedShadow == shadowView) && (cachedShadowGeneration == shadowGeneration))
        {
            return bindGroup;
        }

        // May sit in a submitted frame's descriptor set: the device keeps it until that has
        // run.
        if (bindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref bindGroup);
        }

        if (!m_viewRing.Buffer.IsValid || !shadowView.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.BufferEntry(m_viewRing.Buffer, 0, ViewSlotSize),
            BindGroupEntry.TextureEntry(shadowView),
            BindGroupEntry.SamplerEntry(m_shadowSampler),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_viewLayout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle created))
        {
            return BindGroupHandle.Invalid;
        }

        bindGroup = created;
        bindGroupGeneration = generation;
        cachedShadow = shadowView;
        cachedShadowGeneration = shadowGeneration;
        return bindGroup;
    }

    private BindGroupHandle EnsureChunkBindGroup()
    {
        uint generation = m_chunkRing.Generation;
        if (m_chunkBindGroup.IsValid && (m_chunkBindGroupGeneration == generation))
        {
            return m_chunkBindGroup;
        }

        // May sit in a submitted frame's descriptor set: the device keeps it while a frame in
        // flight uses it.
        if (m_chunkBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_chunkBindGroup);
        }

        if (!m_chunkRing.Buffer.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        BindGroupEntry[] entries =
            [BindGroupEntry.BufferEntry(m_chunkRing.Buffer, 0, ChunkSlotSize)];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_chunkLayout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle created))
        {
            return BindGroupHandle.Invalid;
        }

        m_chunkBindGroup = created;
        m_chunkBindGroupGeneration = generation;
        return m_chunkBindGroup;
    }

    private BindGroupHandle EnsureHeightBindGroup(TextureViewHandle view)
    {
        if (!view.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        if (m_heightBindGroups.TryGetValue(view, out HeightBindGroup found))
        {
            return found.BindGroup;
        }

        BindGroupEntry[] entries = [BindGroupEntry.TextureEntry(view)];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_heightLayout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle created))
        {
            return BindGroupHandle.Invalid;
        }

        m_heightBindGroups[view] = new HeightBindGroup { BindGroup = created };
        return created;
    }

    /// Set two for a HOLED chunk: the height texture, the mask and the bilinear sampler.
    ///
    /// Keyed by the MASK view's handle and validated against the height view's.
    private BindGroupHandle EnsureHeightHoleBindGroup(TextureViewHandle height,
        TextureViewHandle hole)
    {
        if (!height.IsValid || !hole.IsValid || !m_holeSampler.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        if (m_heightHoleBindGroups.TryGetValue(hole, out HeightHoleBindGroup found))
        {
            if (found.Height == height)
            {
                return found.BindGroup;
            }

            if (found.BindGroup.IsValid)
            {
                BindGroupHandle doomed = found.BindGroup;
                m_device.DestroyBindGroup(ref doomed);
            }

            _ = m_heightHoleBindGroups.Remove(hole);
        }

        // Positional, in the layout's entry order: height, mask, then the sampler.
        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(height),
            BindGroupEntry.TextureEntry(hole),
            BindGroupEntry.SamplerEntry(m_holeSampler),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_heightHoleLayout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle created))
        {
            return BindGroupHandle.Invalid;
        }

        m_heightHoleBindGroups[hole] = new HeightHoleBindGroup
        {
            BindGroup = created,
            Height = height,
        };

        return created;
    }

    /// The splat material set. Keyed by the WEIGHT view's handle, but validated against EVERY
    /// view plus the tile buffer's generation.
    private BindGroupHandle EnsureMaterialBindGroup(TerrainRenderData data)
    {
        // An absent slot binds a stand in, which is what keeps the shader free of a branch per
        // map: zero weights and indices read as pure base, a white base leaves it untinted.
        TextureViewHandle index = data.IndexView.IsValid ? data.IndexView : m_zeroIndexView;
        TextureViewHandle weight = data.WeightView.IsValid ? data.WeightView : m_zeroWeightView;
        TextureViewHandle baseAlbedo = data.BaseAlbedoView.IsValid
            ? data.BaseAlbedoView
            : m_whiteView;
        TextureViewHandle palette = data.PaletteArrayView.IsValid
            ? data.PaletteArrayView
            : m_whiteArrayView;
        BufferHandle tiles = data.TileScaleBuffer.IsValid
            ? data.TileScaleBuffer
            : m_dummyTileBuffer;
        ulong tileGeneration = data.TileScaleBuffer.IsValid ? data.TileScaleGeneration : 0;

        TextureViewHandle baseNormal = data.BaseNormalView.IsValid
            ? data.BaseNormalView
            : m_flatNormalView;
        TextureViewHandle normalArray = data.NormalArrayView.IsValid
            ? data.NormalArrayView
            : m_flatNormalArrayView;
        TextureViewHandle baseOrm = data.BaseOrmView.IsValid
            ? data.BaseOrmView
            : m_defaultOrmView;
        TextureViewHandle ormArray = data.OrmArrayView.IsValid
            ? data.OrmArrayView
            : m_defaultOrmArrayView;
        TextureViewHandle baseHeight = data.BaseHeightView.IsValid
            ? data.BaseHeightView
            : m_midHeightView;
        TextureViewHandle heightArray = data.HeightArrayView.IsValid
            ? data.HeightArrayView
            : m_midHeightArrayView;
        TextureViewHandle maskArray = data.MaskArrayView.IsValid
            ? data.MaskArrayView
            : m_opaqueMaskArrayView;

        TextureViewHandle[] views =
        [
            index, weight, baseAlbedo, palette, baseNormal, normalArray, baseOrm, ormArray,
            baseHeight, heightArray, maskArray,
        ];

        if (m_materialBindGroups.TryGetValue(weight, out MaterialBindGroup found))
        {
            if (SameViews(found.Views, views) && (found.TileGeneration == tileGeneration))
            {
                return found.BindGroup;
            }

            if (found.BindGroup.IsValid)
            {
                BindGroupHandle doomed = found.BindGroup;
                m_device.DestroyBindGroup(ref doomed);
            }

            _ = m_materialBindGroups.Remove(weight);
        }

        ulong tilesSize = data.TileScaleBuffer.IsValid
            ? (data.PaletteCount * sizeof(float))
            : sizeof(float);

        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(index),
            BindGroupEntry.TextureEntry(weight),
            BindGroupEntry.TextureEntry(baseAlbedo),
            BindGroupEntry.TextureEntry(palette),
            BindGroupEntry.BufferEntry(tiles, 0, tilesSize),
            BindGroupEntry.TextureEntry(baseNormal),
            BindGroupEntry.TextureEntry(normalArray),
            BindGroupEntry.TextureEntry(baseOrm),
            BindGroupEntry.TextureEntry(ormArray),
            BindGroupEntry.TextureEntry(baseHeight),
            BindGroupEntry.TextureEntry(heightArray),
            BindGroupEntry.TextureEntry(maskArray),
            BindGroupEntry.SamplerEntry(m_albedoSampler),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_materialLayout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle created))
        {
            return BindGroupHandle.Invalid;
        }

        m_materialBindGroups[weight] = new MaterialBindGroup
        {
            BindGroup = created,
            Views = views,
            TileGeneration = tileGeneration,
        };

        return created;
    }

    // ==================== Pipelines ====================

    /// `holes` selects the HOLES twin, which a holed chunk draws with: set two carries the
    /// mask and the pixel shader discards by it. `samples` is the scene pass's MSAA count: the
    /// pipeline's must equal its targets'.
    private RenderPipelineHandle EnsurePipeline(TextureFormat colorFormat, uint samples,
        bool holes = false)
    {
        ulong shaderVersion = m_shaders.Version("terrain");
        ref ColorPso entry = ref (holes ? ref m_holeColorPso : ref m_colorPso);
        if (entry.Pso.IsValid && (entry.Format == colorFormat) && (entry.Samples == samples)
            && (entry.ShaderVersion == shaderVersion))
        {
            return entry.Pso;
        }

        if (entry.Pso.IsValid)
        {
            m_device.DestroyRenderPipeline(ref entry.Pso);
        }

        ShaderFlags flags = holes ? ShaderFlags.Holes : ShaderFlags.None;
        ShaderModuleHandle vs = m_shaders.GetVariant("terrain", Diligent.Shaders.ShaderStage.Vertex,
            flags);
        ShaderModuleHandle ps = m_shaders.GetVariant("terrain", Diligent.Shaders.ShaderStage.Fragment,
            flags);
        if (!vs.IsValid || !ps.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        VertexAttribute[] attributes = [new VertexAttribute(VertexFormat.Float32x3, 0, 0)];
        VertexBufferLayout layout = new VertexBufferLayout
        {
            Stride = (uint)Unsafe.SizeOf<Float3>(),
            StepMode = VertexStepMode.Vertex,
            Attributes = attributes,
        };

        // Opaque terrain writes the whole gbuffer: the shaded colour, the view space normal,
        // the motion vector, the material terms and the diffuse albedo. The forward pass binds
        // all five, so the pipeline must declare all five.
        //
        // Each one is CONSTRUCTED rather than left to the array's zeroes: a struct's field
        // initializers live in its parameterless constructor, which `new ColorTargetState[5]`
        // never runs, so the elements would carry a write mask of nought and the terrain would
        // rasterize into every target while writing no channel of any of them.
        ColorTargetState[] targets =
        [
            new ColorTargetState { Format = colorFormat },
            new ColorTargetState { Format = RenderFormats.GNormal },
            new ColorTargetState { Format = RenderFormats.GVelocity },
            new ColorTargetState { Format = RenderFormats.GMaterial },
            new ColorTargetState { Format = RenderFormats.GAlbedo },
        ];

        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = holes ? m_holePipelineLayout : m_pipelineLayout,
            Fragment = new FragmentState
            {
                Shader = new ProgrammableStage(ps, Diligent.RHI.ShaderStage.Fragment),
                Targets = targets,
            },
            DepthStencil = new DepthStencilState
            {
                Format = m_depthFormat,
                DepthTestEnabled = true,
                DepthWriteEnabled = true,

                // An equal depth fragment from the prepass must PASS, so each pixel shades
                // once.
                DepthCompare = Depth.NearerOrEqual,
            },
            Label = holes ? "terrain.holes" : "terrain",
        };

        VertexBufferLayout[] buffers = [layout];
        desc.Vertex.Shader = new ProgrammableStage(vs, Diligent.RHI.ShaderStage.Vertex);
        desc.Vertex.Buffers = buffers;
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;

        // The grid winds counter clockwise seen from above, which is the default front face,
        // so the top surface IS the front: cull the backs. Getting this the other way round
        // culls the top and the frame goes black.
        desc.Primitive.CullMode = CullMode.Back;
        desc.Multisample.Count = samples;

        if (!m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pso))
        {
            return RenderPipelineHandle.Invalid;
        }

        entry.Pso = pso;
        entry.Format = colorFormat;
        entry.Samples = samples;
        entry.ShaderVersion = shaderVersion;
        return pso;
    }

    /// The depth only pipeline: vertex stage alone, no colour targets. `biased` adds the
    /// shadow pass's slope scaled bias.
    ///
    /// INVARIANCE. The CAMERA prepass, which takes no bias, uses the MAIN terrain vertex
    /// shader, the very module the colour pass rasterizes with, so both passes produce bit
    /// identical clip positions and the colour pass's equal test never loses fragments to a
    /// last bit difference. A separately compiled twin, source identical though it is, may
    /// reassociate the transform; at distance the per pixel depth gradient falls below that
    /// difference and whole rows of fragments drop out. The extra interpolants are discarded,
    /// there being no fragment stage, and the vertex shader touches the first three sets only,
    /// so the three set layout still fits. The shadow passes keep the cheap depth shader,
    /// cascade depth never being tested against the colour pass.
    ///
    /// `holes` selects the HOLES twin: the depth pass's fragment stage, which discards by the
    /// mask, so the prepass depth and the cascades open where the colour pass does.
    ///
    /// That twin ALWAYS takes the main terrain vertex module, cascades included. The depth
    /// fragment stage declares that module's whole output struct, the stage interface being
    /// matched by location rather than by semantic, so a shorter one is a mismatch and not a
    /// subset. A holed chunk is rare, so the cascade's extra interpolants cost nothing that
    /// matters, and its prepass and colour draws then share one vertex bytecode.
    private RenderPipelineHandle EnsureDepthPipeline(TextureFormat depthFormat, bool biased,
        bool clamped, uint samples, bool holes = false)
    {
        string shaderName = (biased && !holes) ? "terrain_depth" : "terrain";
        int slot = !biased ? 0 : (clamped ? 1 : 2);
        ref DepthPso entry = ref (holes ? ref m_holeDepthPso[slot] : ref m_depthPso[slot]);

        ulong shaderVersion = m_shaders.Version(shaderName);
        if (entry.Pso.IsValid && (entry.Format == depthFormat) && (entry.Samples == samples)
            && (entry.ShaderVersion == shaderVersion))
        {
            return entry.Pso;
        }

        if (entry.Pso.IsValid)
        {
            m_device.DestroyRenderPipeline(ref entry.Pso);
        }

        ShaderFlags flags = holes ? ShaderFlags.Holes : ShaderFlags.None;
        ShaderModuleHandle vs = m_shaders.GetVariant(shaderName, Diligent.Shaders.ShaderStage.Vertex,
            flags);
        ShaderModuleHandle holePs = holes
            ? m_shaders.GetVariant("terrain_depth", Diligent.Shaders.ShaderStage.Fragment, flags)
            : ShaderModuleHandle.Invalid;
        if (!vs.IsValid || (holes && !holePs.IsValid))
        {
            return RenderPipelineHandle.Invalid;
        }

        VertexAttribute[] attributes = [new VertexAttribute(VertexFormat.Float32x3, 0, 0)];
        VertexBufferLayout layout = new VertexBufferLayout
        {
            Stride = (uint)Unsafe.SizeOf<Float3>(),
            StepMode = VertexStepMode.Vertex,
            Attributes = attributes,
        };

        DepthStencilState depthStencil = new DepthStencilState
        {
            Format = depthFormat,
            DepthTestEnabled = true,
            DepthWriteEnabled = true,
            DepthCompare = Depth.Nearer,
        };

        if (biased)
        {
            depthStencil.DepthBias = Depth.BiasAwayFromViewer(50);
            depthStencil.DepthBiasSlopeScale = Depth.SlopeBiasAwayFromViewer(1.5f);
        }

        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            // Three sets, the material left out: the depth vertex shader samples none of it.
            Layout = holes ? m_holeDepthPipelineLayout : m_depthPipelineLayout,
            DepthStencil = depthStencil,
            Label = holes ? "terrain.depth.holes" : "terrain.depth",
        };

        VertexBufferLayout[] buffers = [layout];
        desc.Vertex.Shader = new ProgrammableStage(vs, Diligent.RHI.ShaderStage.Vertex);
        desc.Vertex.Buffers = buffers;

        // No fragment stage and no colour targets is what makes it depth only; the HOLES twin
        // adds the discarding stage, still with no colour target.
        if (holes)
        {
            desc.Fragment = new FragmentState
            {
                Shader = new ProgrammableStage(holePs, Diligent.RHI.ShaderStage.Fragment),
            };
        }

        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.CullMode = CullMode.Back;

        // A cascade's shadow pass clamps depth where the device can: terrain rising toward the
        // light past the cascade's near plane still casts, as the mesh renderer's casters do. A
        // spot's or point's does not (RenderRecordContext.ClampShadowCasters).
        desc.Primitive.DepthClipEnabled = !(clamped && m_device.Features.DepthClamp);
        desc.Multisample.Count = samples;

        if (!m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pso))
        {
            return RenderPipelineHandle.Invalid;
        }

        entry.Pso = pso;
        entry.Format = depthFormat;
        entry.Samples = samples;
        entry.ShaderVersion = shaderVersion;
        return pso;
    }

    /// The pick pipeline: the depth cast's layout and vertex path with the id writing fragment
    /// into the single RG32Uint target, no bias, the nearest surface owning the texel.
    private RenderPipelineHandle EnsurePickPipeline(TextureFormat colorFormat,
        TextureFormat depthFormat, bool holes = false)
    {
        ulong shaderVersion = m_shaders.Version("terrain_pick");
        ref PickPso entry = ref (holes ? ref m_holePickPso : ref m_pickPso);
        if (entry.Pso.IsValid && (entry.ColorFormat == colorFormat)
            && (entry.DepthFormat == depthFormat) && (entry.ShaderVersion == shaderVersion))
        {
            return entry.Pso;
        }

        if (entry.Pso.IsValid)
        {
            m_device.DestroyRenderPipeline(ref entry.Pso);
        }

        ShaderFlags flags = holes ? ShaderFlags.Holes : ShaderFlags.None;
        ShaderModuleHandle vs = m_shaders.GetVariant("terrain_pick", Diligent.Shaders.ShaderStage.Vertex,
            flags);
        ShaderModuleHandle ps = m_shaders.GetVariant("terrain_pick",
            Diligent.Shaders.ShaderStage.Fragment, flags);
        if (!vs.IsValid || !ps.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        VertexAttribute[] attributes = [new VertexAttribute(VertexFormat.Float32x3, 0, 0)];
        VertexBufferLayout layout = new VertexBufferLayout
        {
            Stride = (uint)Unsafe.SizeOf<Float3>(),
            StepMode = VertexStepMode.Vertex,
            Attributes = attributes,
        };

        // Constructed, for the reason the colour pipeline's targets are: an array's zeroed
        // element writes no channel, so the ids would never reach the pick target.
        ColorTargetState[] targets = [new ColorTargetState { Format = colorFormat }];

        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = holes ? m_holeDepthPipelineLayout : m_depthPipelineLayout,
            Fragment = new FragmentState
            {
                Shader = new ProgrammableStage(ps, Diligent.RHI.ShaderStage.Fragment),
                Targets = targets,
            },
            DepthStencil = new DepthStencilState
            {
                Format = depthFormat,
                DepthTestEnabled = true,
                DepthWriteEnabled = true,
                DepthCompare = Depth.Nearer,
            },
            Label = holes ? "terrain.pick.holes" : "terrain.pick",
        };

        VertexBufferLayout[] buffers = [layout];
        desc.Vertex.Shader = new ProgrammableStage(vs, Diligent.RHI.ShaderStage.Vertex);
        desc.Vertex.Buffers = buffers;
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.CullMode = CullMode.Back;

        if (!m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pso))
        {
            return RenderPipelineHandle.Invalid;
        }

        entry.Pso = pso;
        entry.ColorFormat = colorFormat;
        entry.DepthFormat = depthFormat;
        entry.ShaderVersion = shaderVersion;
        return pso;
    }

    // ==================== Creation ====================

    private Result CreateLayouts()
    {
        // Set nought: the per terrain view constants at a dynamic offset, the cascade array,
        // and the comparison sampler. The depth cast pass reads only the constants, but
        // sharing one layout keeps a single pipeline layout across both passes.
        BindGroupLayoutEntry viewEntry = BindGroupLayoutEntry.UniformBuffer(0,
            Diligent.RHI.ShaderStage.Vertex | Diligent.RHI.ShaderStage.Fragment);
        viewEntry.HasDynamicOffset = true;

        BindGroupLayoutEntry shadowTextureEntry = BindGroupLayoutEntry.SampledTexture(1,
            Diligent.RHI.ShaderStage.Fragment, TextureViewDimension.Texture2DArray);
        shadowTextureEntry.TextureSampleType = TextureSampleType.Depth;

        BindGroupLayoutEntry shadowSamplerEntry = new BindGroupLayoutEntry
        {
            Binding = 0,
            Visibility = Diligent.RHI.ShaderStage.Fragment,
            Type = BindingType.ComparisonSampler,
        };

        BindGroupLayoutEntry[] viewEntries =
            [viewEntry, shadowTextureEntry, shadowSamplerEntry];
        BindGroupLayoutDesc viewDesc = new BindGroupLayoutDesc { Entries = viewEntries };
        if (!m_device.CreateBindGroupLayout(viewDesc)
            .TryGetValue(out BindGroupLayoutHandle viewLayout))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        m_viewLayout = viewLayout;

        // Set one: the per chunk placement, one slot per visible chunk.
        BindGroupLayoutEntry chunkEntry = BindGroupLayoutEntry.UniformBuffer(0,
            Diligent.RHI.ShaderStage.Vertex | Diligent.RHI.ShaderStage.Fragment);
        chunkEntry.HasDynamicOffset = true;

        BindGroupLayoutEntry[] chunkEntries = [chunkEntry];
        BindGroupLayoutDesc chunkDesc = new BindGroupLayoutDesc { Entries = chunkEntries };
        if (!m_device.CreateBindGroupLayout(chunkDesc)
            .TryGetValue(out BindGroupLayoutHandle chunkLayout))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        m_chunkLayout = chunkLayout;

        // Set two: the height texture, fetched exactly in the vertex shader, and again in the
        // pixel shader for the normal.
        BindGroupLayoutEntry heightEntry = BindGroupLayoutEntry.SampledTexture(0,
            Diligent.RHI.ShaderStage.Vertex | Diligent.RHI.ShaderStage.Fragment);
        heightEntry.TextureSampleType = TextureSampleType.Uint;

        BindGroupLayoutEntry[] heightEntries = [heightEntry];
        BindGroupLayoutDesc heightDesc = new BindGroupLayoutDesc { Entries = heightEntries };
        if (!m_device.CreateBindGroupLayout(heightDesc)
            .TryGetValue(out BindGroupLayoutHandle heightLayout))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        m_heightLayout = heightLayout;

        // Set two for a HOLED chunk: the same height texture, plus the R8 hole mask and the
        // bilinear sampler the HOLES pixel shaders discard by.
        BindGroupLayoutEntry holeMaskEntry = BindGroupLayoutEntry.SampledTexture(1,
            Diligent.RHI.ShaderStage.Fragment);
        BindGroupLayoutEntry[] holeEntries =
        [
            heightEntry,
            holeMaskEntry,
            BindGroupLayoutEntry.Sampler(0, Diligent.RHI.ShaderStage.Fragment),
        ];

        BindGroupLayoutDesc heightHoleDesc = new BindGroupLayoutDesc { Entries = holeEntries };
        if (!m_device.CreateBindGroupLayout(heightHoleDesc)
            .TryGetValue(out BindGroupLayoutHandle heightHoleLayout))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        m_heightHoleLayout = heightHoleLayout;

        // Set three: the top layer splat material. The indices and the weights are read
        // exactly; filtering a layer id would interpolate one layer into another and produce
        // a layer nobody painted.
        BindGroupLayoutEntry indexEntry = BindGroupLayoutEntry.SampledTexture(0,
            Diligent.RHI.ShaderStage.Fragment);
        indexEntry.TextureSampleType = TextureSampleType.Uint;
        BindGroupLayoutEntry weightEntry = BindGroupLayoutEntry.SampledTexture(1,
            Diligent.RHI.ShaderStage.Fragment);
        weightEntry.TextureSampleType = TextureSampleType.UnfilterableFloat;

        BindGroupLayoutEntry[] materialEntries =
        [
            indexEntry,
            weightEntry,
            BindGroupLayoutEntry.SampledTexture(2, Diligent.RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(3, Diligent.RHI.ShaderStage.Fragment,
                TextureViewDimension.Texture2DArray),
            BindGroupLayoutEntry.StorageBuffer(4, Diligent.RHI.ShaderStage.Fragment, true,
                sizeof(float)),
            BindGroupLayoutEntry.SampledTexture(5, Diligent.RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(6, Diligent.RHI.ShaderStage.Fragment,
                TextureViewDimension.Texture2DArray),
            BindGroupLayoutEntry.SampledTexture(7, Diligent.RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(8, Diligent.RHI.ShaderStage.Fragment,
                TextureViewDimension.Texture2DArray),
            BindGroupLayoutEntry.SampledTexture(9, Diligent.RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(10, Diligent.RHI.ShaderStage.Fragment,
                TextureViewDimension.Texture2DArray),
            BindGroupLayoutEntry.SampledTexture(11, Diligent.RHI.ShaderStage.Fragment,
                TextureViewDimension.Texture2DArray),
            BindGroupLayoutEntry.Sampler(0, Diligent.RHI.ShaderStage.Fragment),
        ];

        BindGroupLayoutDesc materialDesc = new BindGroupLayoutDesc
        {
            Entries = materialEntries,
        };

        if (!m_device.CreateBindGroupLayout(materialDesc)
            .TryGetValue(out BindGroupLayoutHandle materialLayout))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        m_materialLayout = materialLayout;

        BindGroupLayoutHandle[] colorLayouts =
            [m_viewLayout, m_chunkLayout, m_heightLayout, m_materialLayout];
        PipelineLayoutDesc colorDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = colorLayouts,
        };

        if (!m_device.CreatePipelineLayout(colorDesc)
            .TryGetValue(out PipelineLayoutHandle pipelineLayout))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        m_pipelineLayout = pipelineLayout;

        BindGroupLayoutHandle[] depthLayouts = [m_viewLayout, m_chunkLayout, m_heightLayout];
        PipelineLayoutDesc depthDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = depthLayouts,
        };

        if (!m_device.CreatePipelineLayout(depthDesc)
            .TryGetValue(out PipelineLayoutHandle depthPipelineLayout))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        m_depthPipelineLayout = depthPipelineLayout;

        // The HOLES twins, the same sets with the mask carrying set two.
        BindGroupLayoutHandle[] holeColorLayouts =
            [m_viewLayout, m_chunkLayout, m_heightHoleLayout, m_materialLayout];
        PipelineLayoutDesc holeColorDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = holeColorLayouts,
        };

        if (!m_device.CreatePipelineLayout(holeColorDesc)
            .TryGetValue(out PipelineLayoutHandle holePipelineLayout))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        m_holePipelineLayout = holePipelineLayout;

        BindGroupLayoutHandle[] holeDepthLayouts =
            [m_viewLayout, m_chunkLayout, m_heightHoleLayout];
        PipelineLayoutDesc holeDepthDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = holeDepthLayouts,
        };

        if (!m_device.CreatePipelineLayout(holeDepthDesc)
            .TryGetValue(out PipelineLayoutHandle holeDepthPipelineLayout))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        m_holeDepthPipelineLayout = holeDepthPipelineLayout;

        return Result.Ok;
    }

    private Result CreateGridBuffers()
    {
        List<Float3> vertices = [];
        TerrainMesh.BuildChunkGridVertices(vertices);
        m_gridVertexCount = (uint)vertices.Count;

        BufferDesc vertexDesc = new BufferDesc
        {
            Size = (ulong)vertices.Count * (ulong)Unsafe.SizeOf<Float3>(),
            Usage = BufferUsage.Vertex | BufferUsage.CopyDst,
            Memory = MemoryLocation.CpuToGpu,
            Label = "terrain.grid.verts",
        };

        if (!m_device.CreateBuffer(vertexDesc).TryGetValue(out BufferHandle vertexBuffer))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        m_gridVertexBuffer = vertexBuffer;

        void* mappedVertices = m_device.Map(m_gridVertexBuffer);
        if (mappedVertices != null)
        {
            CollectionsMarshal.AsSpan(vertices)
                .CopyTo(new Span<Float3>(mappedVertices, vertices.Count));
            m_device.Unmap(m_gridVertexBuffer);
        }

        // One index buffer per level, each a stride of two to the level over the shared grid.
        for (uint lod = 0; lod <= TerrainMesh.MaxChunkLod; lod++)
        {
            List<uint> indices = [];
            TerrainMesh.BuildChunkGridIndices(lod, indices);

            ref LodMesh mesh = ref m_lodMeshes[(int)lod];
            mesh.IndexCount = (uint)indices.Count;
            mesh.SurfaceIndexCount = TerrainMesh.ChunkLodSurfaceIndexCount(lod);
            if (mesh.IndexCount == 0)
            {
                continue;
            }

            BufferDesc indexDesc = new BufferDesc
            {
                Size = (ulong)indices.Count * sizeof(uint),
                Usage = BufferUsage.Index | BufferUsage.CopyDst,
                Memory = MemoryLocation.CpuToGpu,
                Label = "terrain.grid.indices",
            };

            if (!m_device.CreateBuffer(indexDesc).TryGetValue(out BufferHandle indexBuffer))
            {
                return Result.Fail(ErrorCode.Unknown);
            }

            mesh.IndexBuffer = indexBuffer;

            void* mappedIndices = m_device.Map(mesh.IndexBuffer);
            if (mappedIndices != null)
            {
                CollectionsMarshal.AsSpan(indices)
                    .CopyTo(new Span<uint>(mappedIndices, indices.Count));
                m_device.Unmap(mesh.IndexBuffer);
            }
        }

        return Result.Ok;
    }

    private Result CreateShadowResources()
    {
        SamplerDesc samplerDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Linear,
            MagFilter = FilterMode.Linear,
            MipmapFilter = MipmapFilterMode.Nearest,
            AddressU = AddressMode.ClampToEdge,
            AddressV = AddressMode.ClampToEdge,
            AddressW = AddressMode.ClampToEdge,

            // Lit when the receiver is at or nearer than the occluder.
            Compare = Depth.NearerOrEqual,
            Label = "terrain.shadowSampler",
        };

        if (!m_device.CreateSampler(samplerDesc).TryGetValue(out SamplerHandle sampler))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        m_shadowSampler = sampler;

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.Depth32Float,
            Width = 1,
            Height = 1,
            ArrayLayerCount = 1,
            Usage = TextureUsage.DepthStencil | TextureUsage.Sampled,
            Label = "terrain.dummyShadow",
        };

        if (!m_device.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        m_dummyShadowTexture = texture;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.Depth32Float,
            Aspect = TextureAspect.DepthOnly,
            Dimension = TextureViewDimension.Texture2DArray,
            ArrayLayerCount = 1,
        };

        if (!m_device.CreateTextureView(m_dummyShadowTexture, viewDesc)
            .TryGetValue(out TextureViewHandle view))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        m_dummyShadowView = view;
        m_activeShadowView = m_dummyShadowView;

        return Result.Ok;
    }

    private Result CreateMaterialFallbacks()
    {
        SamplerDesc samplerDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Linear,
            MagFilter = FilterMode.Linear,

            // Trilinear across the albedo mips, which the base and the palette slices carry.
            MipmapFilter = MipmapFilterMode.Linear,
            AddressU = AddressMode.Repeat,
            AddressV = AddressMode.Repeat,
            AddressW = AddressMode.Repeat,
            Label = "terrain.albedoSampler",
        };

        if (!m_device.CreateSampler(samplerDesc).TryGetValue(out SamplerHandle sampler))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        m_albedoSampler = sampler;

        // The hole mask's, bilinear and clamped: the rim IS the half iso line of that filter.
        SamplerDesc holeSamplerDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Linear,
            MagFilter = FilterMode.Linear,
            MipmapFilter = MipmapFilterMode.Nearest,
            AddressU = AddressMode.ClampToEdge,
            AddressV = AddressMode.ClampToEdge,
            AddressW = AddressMode.ClampToEdge,
            Label = "terrain.holeSampler",
        };

        if (!m_device.CreateSampler(holeSamplerDesc).TryGetValue(out SamplerHandle holeSampler))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        m_holeSampler = holeSampler;

        if (CreateFallback("terrain.white", TextureFormat.RGBA8Unorm, false,
            ref m_whiteTexture, ref m_whiteView).IsError
            || CreateFallback("terrain.zeroWeights", TextureFormat.RGBA8Unorm, false,
                ref m_zeroWeightTexture, ref m_zeroWeightView).IsError
            || CreateFallback("terrain.zeroIndices", TextureFormat.RGBA8Uint, false,
                ref m_zeroIndexTexture, ref m_zeroIndexView).IsError
            || CreateFallback("terrain.whiteArray", TextureFormat.RGBA8Unorm, true,
                ref m_whiteArrayTexture, ref m_whiteArrayView).IsError
            || CreateFallback("terrain.flatNormal", TextureFormat.RGBA8Unorm, false,
                ref m_flatNormalTexture, ref m_flatNormalView).IsError
            || CreateFallback("terrain.flatNormalArray", TextureFormat.RGBA8Unorm, true,
                ref m_flatNormalArrayTexture, ref m_flatNormalArrayView).IsError
            || CreateFallback("terrain.defaultOrm", TextureFormat.RGBA8Unorm, false,
                ref m_defaultOrmTexture, ref m_defaultOrmView).IsError
            || CreateFallback("terrain.defaultOrmArray", TextureFormat.RGBA8Unorm, true,
                ref m_defaultOrmArrayTexture, ref m_defaultOrmArrayView).IsError
            || CreateFallback("terrain.midHeight", TextureFormat.RGBA8Unorm, false,
                ref m_midHeightTexture, ref m_midHeightView).IsError
            || CreateFallback("terrain.midHeightArray", TextureFormat.RGBA8Unorm, true,
                ref m_midHeightArrayTexture, ref m_midHeightArrayView).IsError
            || CreateFallback("terrain.opaqueMaskArray", TextureFormat.RGBA8Unorm, true,
                ref m_opaqueMaskArrayTexture, ref m_opaqueMaskArrayView).IsError)
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        BufferDesc bufferDesc = new BufferDesc
        {
            Size = sizeof(float),
            Usage = BufferUsage.StorageRead | BufferUsage.CopyDst,
            Memory = MemoryLocation.CpuToGpu,
            Label = "terrain.dummyTileScales",
        };

        if (!m_device.CreateBuffer(bufferDesc).TryGetValue(out BufferHandle buffer))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        m_dummyTileBuffer = buffer;

        void* mapped = m_device.Map(m_dummyTileBuffer);
        if (mapped != null)
        {
            *(float*)mapped = 1.0f;
            m_device.Unmap(m_dummyTileBuffer);
        }

        return Result.Ok;
    }

    private Result CreateFallback(string label, TextureFormat format, bool array,
        ref TextureHandle outTexture, ref TextureViewHandle outView)
    {
        TextureDesc textureDesc = new TextureDesc
        {
            Format = format,
            Width = 1,
            Height = 1,
            ArrayLayerCount = 1,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = label,
        };

        if (!m_device.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        outTexture = texture;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = format,
            Dimension = array
                ? TextureViewDimension.Texture2DArray
                : TextureViewDimension.Texture2D,
            ArrayLayerCount = 1,
        };

        if (!m_device.CreateTextureView(texture, viewDesc)
            .TryGetValue(out TextureViewHandle view))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        outView = view;
        return Result.Ok;
    }

    private void UploadFallbackPixels()
    {
        IQueue? queue = m_device.GetQueue(QueueType.Graphics, 0);
        if (queue == null)
        {
            return;
        }

        if (!queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            return;
        }

        TextureDataLayout layout = new TextureDataLayout
        {
            BytesPerRow = 4,
            RowsPerImage = 1,
        };

        byte[] white = [255, 255, 255, 255];
        byte[] zero = [0, 0, 0, 0];

        // Tangent space plus Z.
        byte[] flatNormal = [128, 128, 255, 255];

        // Occlusion one, roughness one, metallic nought.
        byte[] defaultOrm = [255, 255, 0, 255];

        // A height of a half, read from the red channel.
        byte[] midHeight = [128, 128, 128, 255];

        // Full coverage, read the same way.
        byte[] opaqueMask = [255, 255, 255, 255];

        Write(batch, m_whiteTexture, white, layout);
        Write(batch, m_zeroWeightTexture, zero, layout);
        Write(batch, m_zeroIndexTexture, zero, layout);
        Write(batch, m_whiteArrayTexture, white, layout);
        Write(batch, m_flatNormalTexture, flatNormal, layout);
        Write(batch, m_flatNormalArrayTexture, flatNormal, layout);
        Write(batch, m_defaultOrmTexture, defaultOrm, layout);
        Write(batch, m_defaultOrmArrayTexture, defaultOrm, layout);
        Write(batch, m_midHeightTexture, midHeight, layout);
        Write(batch, m_midHeightArrayTexture, midHeight, layout);
        Write(batch, m_opaqueMaskArrayTexture, opaqueMask, layout);

        _ = batch.Submit();
        ITransferBatch? doomedBatch = batch;
        queue.DestroyTransferBatch(ref doomedBatch);
    }

    // ==================== Teardown ====================

    private void Shutdown()
    {
        foreach (KeyValuePair<TextureViewHandle, HeightBindGroup> pair in m_heightBindGroups)
        {
            BindGroupHandle group = pair.Value.BindGroup;
            if (group.IsValid)
            {
                m_device.DestroyBindGroup(ref group);
            }
        }

        m_heightBindGroups.Clear();

        foreach (KeyValuePair<TextureViewHandle, HeightHoleBindGroup> pair
            in m_heightHoleBindGroups)
        {
            BindGroupHandle group = pair.Value.BindGroup;
            if (group.IsValid)
            {
                m_device.DestroyBindGroup(ref group);
            }
        }

        m_heightHoleBindGroups.Clear();

        foreach (KeyValuePair<TextureViewHandle, MaterialBindGroup> pair in m_materialBindGroups)
        {
            BindGroupHandle group = pair.Value.BindGroup;
            if (group.IsValid)
            {
                m_device.DestroyBindGroup(ref group);
            }
        }

        m_materialBindGroups.Clear();

        if (m_viewBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_viewBindGroup);
        }

        if (m_depthViewBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_depthViewBindGroup);
        }

        if (m_chunkBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_chunkBindGroup);
        }

        if (m_colorPso.Pso.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_colorPso.Pso);
        }

        if (m_holeColorPso.Pso.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_holeColorPso.Pso);
        }

        for (int i = 0; i < m_depthPso.Length; i++)
        {
            if (m_depthPso[i].Pso.IsValid)
            {
                m_device.DestroyRenderPipeline(ref m_depthPso[i].Pso);
            }

            if (m_holeDepthPso[i].Pso.IsValid)
            {
                m_device.DestroyRenderPipeline(ref m_holeDepthPso[i].Pso);
            }
        }

        if (m_pickPso.Pso.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_pickPso.Pso);
        }

        if (m_holePickPso.Pso.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_holePickPso.Pso);
        }

        for (int i = 0; i < m_lodMeshes.Length; i++)
        {
            if (m_lodMeshes[i].IndexBuffer.IsValid)
            {
                m_device.DestroyBuffer(ref m_lodMeshes[i].IndexBuffer);
            }
        }

        if (m_gridVertexBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref m_gridVertexBuffer);
        }

        if (m_dummyShadowView.IsValid)
        {
            m_device.DestroyTextureView(ref m_dummyShadowView);
        }

        if (m_dummyShadowTexture.IsValid)
        {
            m_device.DestroyTexture(ref m_dummyShadowTexture);
        }

        if (m_shadowSampler.IsValid)
        {
            m_device.DestroySampler(ref m_shadowSampler);
        }

        m_activeShadowView = TextureViewHandle.Invalid;

        DestroyFallback(ref m_whiteTexture, ref m_whiteView);
        DestroyFallback(ref m_zeroWeightTexture, ref m_zeroWeightView);
        DestroyFallback(ref m_zeroIndexTexture, ref m_zeroIndexView);
        DestroyFallback(ref m_whiteArrayTexture, ref m_whiteArrayView);
        DestroyFallback(ref m_flatNormalTexture, ref m_flatNormalView);
        DestroyFallback(ref m_flatNormalArrayTexture, ref m_flatNormalArrayView);
        DestroyFallback(ref m_defaultOrmTexture, ref m_defaultOrmView);
        DestroyFallback(ref m_defaultOrmArrayTexture, ref m_defaultOrmArrayView);
        DestroyFallback(ref m_midHeightTexture, ref m_midHeightView);
        DestroyFallback(ref m_midHeightArrayTexture, ref m_midHeightArrayView);
        DestroyFallback(ref m_opaqueMaskArrayTexture, ref m_opaqueMaskArrayView);

        if (m_dummyTileBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref m_dummyTileBuffer);
        }

        if (m_albedoSampler.IsValid)
        {
            m_device.DestroySampler(ref m_albedoSampler);
        }

        if (m_holeSampler.IsValid)
        {
            m_device.DestroySampler(ref m_holeSampler);
        }

        if (m_depthPipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_depthPipelineLayout);
        }

        if (m_holeDepthPipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_holeDepthPipelineLayout);
        }

        if (m_pipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_pipelineLayout);
        }

        if (m_holePipelineLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_holePipelineLayout);
        }

        if (m_materialLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_materialLayout);
        }

        if (m_heightLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_heightLayout);
        }

        if (m_heightHoleLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_heightHoleLayout);
        }

        if (m_chunkLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_chunkLayout);
        }

        if (m_viewLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_viewLayout);
        }
    }

    private void DestroyFallback(ref TextureHandle texture, ref TextureViewHandle view)
    {
        if (view.IsValid)
        {
            m_device.DestroyTextureView(ref view);
        }

        if (texture.IsValid)
        {
            m_device.DestroyTexture(ref texture);
        }
    }

    private struct LodMesh
    {
        public BufferHandle IndexBuffer = BufferHandle.Invalid;

        /// The surface plus the skirt walls.
        public uint IndexCount;

        /// The surface prefix alone, which is the skirtless draw range.
        public uint SurfaceIndexCount;

        public LodMesh()
        {
        }
    }

    private struct DepthPso
    {
        public RenderPipelineHandle Pso = RenderPipelineHandle.Invalid;
        public TextureFormat Format = TextureFormat.Undefined;
        public uint Samples = 1;
        public ulong ShaderVersion;

        public DepthPso()
        {
        }
    }

    private struct ColorPso
    {
        public RenderPipelineHandle Pso = RenderPipelineHandle.Invalid;
        public TextureFormat Format = TextureFormat.Undefined;
        public uint Samples = 1;
        public ulong ShaderVersion;

        public ColorPso()
        {
        }
    }

    private struct PickPso
    {
        public RenderPipelineHandle Pso = RenderPipelineHandle.Invalid;
        public TextureFormat ColorFormat = TextureFormat.Undefined;
        public TextureFormat DepthFormat = TextureFormat.Undefined;
        public ulong ShaderVersion;

        public PickPso()
        {
        }
    }

    /// Keyed by the view's handle, which never names another view once its own is destroyed.
    private struct HeightBindGroup
    {
        public BindGroupHandle BindGroup;
    }

    /// The holed twin, keyed by the MASK view and validated by the height view it was built
    /// with.
    private struct HeightHoleBindGroup
    {
        public BindGroupHandle BindGroup;
        public TextureViewHandle Height;
    }

    /// The same contract over the whole splat set: index, weight, base albedo, palette, then
    /// the base and array normal, ORM, height, and the coverage mask.
    private struct MaterialBindGroup
    {
        public BindGroupHandle BindGroup;
        public TextureViewHandle[] Views;
        public ulong TileGeneration;
    }
}
