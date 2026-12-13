using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Engine.Render;
using Diligent.Render;
using Diligent.RHI;
using Diligent.Scenes;
using static Diligent.Core.Math;
using static Diligent.Profiling.GlobalProfiler;

namespace Terrain;

/// The pool of terrains, which is also a render data provider.
///
/// It owns the GPU side: the height, splat and palette caches, and the chunk model built per
/// heightfield.
public class TerrainComponentManager : ResourceBindingComponentManager<TerrainComponent>,
    IRenderDataProvider, IStaticGeometrySource
{
    /// DESCENDING coverage thresholds over the chunk levels. The first is one, which is the
    /// level nought fallback.
    private static readonly float[] DefaultThresholds =
        [1.0f, 0.25f, 0.08f, 0.03f, 0.012f, 0.005f, 0.002f];

    private readonly TerrainHeightTextureCache m_heightTextures = new TerrainHeightTextureCache();

    /// The holed chunks' own index buffers, which only a terrain with a cut sample has.
    private readonly TerrainHoledMeshCache m_holedMeshes = new TerrainHoledMeshCache();

    /// The R8 hole mask the HOLES shaders sample, which only a cut terrain has.
    private readonly TerrainHoleTextureCache m_holeTextures = new TerrainHoleTextureCache();
    private readonly TerrainSplatTextureCache m_splatTextures = new TerrainSplatTextureCache();
    private readonly TerrainPaletteTextureCache m_paletteTextures =
        new TerrainPaletteTextureCache();

    /// The chunk model per heightfield, shared by every terrain referencing it. Keyed by the
    /// heightfield's UID for the same reason the texture caches are.
    private readonly Dictionary<ulong, TerrainChunkCache> m_chunkCache = [];

    private readonly List<float> m_scaleScratch = [];

    /// The per frame copies a render data borrows: one pool per array it carries, each buffer
    /// handed out once per extract.
    ///
    /// THE COPIES ARE ARRAYS, where the Beef copied into the frame's ARENA and handed the item
    /// a pointer. The invariant is the same one its comment states, that nothing points into
    /// the manager's live caches, and a borrowed ReadOnlyMemory holds it without a raw pointer:
    /// a buffer handed out this frame is not touched again until the next extract.
    private readonly List<TerrainChunk[]> m_chunkScratch = [];
    private readonly List<TerrainQuadtreeNode[]> m_nodeScratch = [];
    private readonly List<HoledChunkMesh[]> m_holedScratch = [];
    private int m_chunkScratchUsed;
    private int m_nodeScratchUsed;
    private int m_holedScratchUsed;

    /// BORROWED: the scene outlives its systems.
    private Scene? m_scene;

    /// BORROWED, wired by the subsystem once the render systems exist.
    private IDevice? m_device;
    private ushort m_rendererId;

    public override IStaticGeometrySource AsStaticGeometrySource => this;

    /// Terrain draws in an editor as well as in a player, so this is NOT simulation gated.
    public override bool IsSimulationOnly => false;

    public int HeightTextureCount => m_heightTextures.Size;

    /// The hole masks cached, one per cut heightfield.
    public int HoleTextureCount => m_holeTextures.Size;

    public int SplatTextureCount => m_splatTextures.Size;

    public int PaletteTextureCount => m_paletteTextures.Size;

    public override void OnSceneCreate(Scene scene) => m_scene = scene;

    /// A terrain is level ground: its surface, holes left open, is static geometry, sampled no
    /// finer than `detail` (Recast re-voxelises to its own cells anyway), so navigation walks it
    /// whether or not a heightfield collider covers it too: the same surface twice rasterises
    /// the same.
    public void CollectStaticGeometry(Scene scene, AABB bounds, float detail,
        List<Float3> outTriangles)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outTriangles);

        foreach (EntityHandle entity in Owners)
        {
            TerrainResource? terrain = Get(entity).Terrain.Get;
            Diligent.Heightfield.Heightfield? field = terrain?.Heightfield.Get;
            if ((field == null) || (field.Size < 2) || !scene.IsEffectivelyActive(entity))
            {
                continue;
            }

            Float4x4 terrainWorld = scene.GetWorldMatrix(entity);
            Float2 footprint = field.WorldSize;
            AABB localBox = new AABB(
                new Float3(-footprint.X * 0.5f, field.MinY, -footprint.Y * 0.5f),
                new Float3(footprint.X * 0.5f, field.MaxY, footprint.Y * 0.5f));
            if (!TransformAABB(localBox, terrainWorld).Intersects(bounds))
            {
                continue;
            }

            // The box in terrain local space bounds the grid range to triangulate.
            AABB boundsLocal = TransformAABB(bounds, Inverse(terrainWorld));
            int last = field.Size - 1;
            Float2 g0 = field.WorldToGrid(boundsLocal.Min.X, boundsLocal.Min.Z);
            Float2 g1 = field.WorldToGrid(boundsLocal.Max.X, boundsLocal.Max.Z);
            int x0 = Clamp((int)System.MathF.Floor(g0.X), 0, last);
            int z0 = Clamp((int)System.MathF.Floor(g0.Y), 0, last);
            int x1 = Clamp((int)System.MathF.Ceiling(g1.X), 0, last);
            int z1 = Clamp((int)System.MathF.Ceiling(g1.Y), 0, last);
            if ((x1 <= x0) || (z1 <= z0))
            {
                continue;
            }

            // The sample coordinates along each axis: stride steps, the last row and column
            // always included so the surface reaches the edge of the range.
            float spacing = footprint.X / last;
            int stride = Max(1, (int)(detail / Max(spacing, 0.0001f)));
            List<int> xs = [];
            List<int> zs = [];
            for (int gx = x0; gx < x1; gx += stride)
            {
                xs.Add(gx);
            }

            xs.Add(x1);
            for (int gz = z0; gz < z1; gz += stride)
            {
                zs.Add(gz);
            }

            zs.Add(z1);

            for (int row = 0; (row + 1) < zs.Count; row++)
            {
                for (int col = 0; (col + 1) < xs.Count; col++)
                {
                    // A hole anywhere in this block, the stride square with its interior, is no
                    // surface: its two triangles are left out, so the navmesh opens there.
                    if (field.BlockHasHole(xs[col], zs[row], xs[col + 1], zs[row + 1]))
                    {
                        continue;
                    }

                    Float3 v00 = SurfacePoint(field, terrainWorld, xs[col], zs[row]);
                    Float3 v10 = SurfacePoint(field, terrainWorld, xs[col + 1], zs[row]);
                    Float3 v01 = SurfacePoint(field, terrainWorld, xs[col], zs[row + 1]);
                    Float3 v11 = SurfacePoint(field, terrainWorld, xs[col + 1], zs[row + 1]);

                    // Counter clockwise seen from above: the faces point up.
                    outTriangles.AddRange([v00, v01, v11, v00, v11, v10]);
                }
            }
        }
    }

    /// Wired by the subsystem after it creates and registers the renderer: the device the
    /// uploads go through and the dispatch id stamped on each item. A rebuild destroys the old
    /// textures through the device, which keeps them while a frame in flight still samples them.
    public void SetRenderContext(IDevice device, ushort rendererId)
    {
        m_device = device;
        m_rendererId = rendererId;
    }

    /// Tears down the GPU state THROUGH the wired device.
    ///
    /// A finalizer cannot do this: a scene's teardown can outlive the render device, and
    /// destroying a texture through a dead device is how the device itself leaks. The
    /// subsystem calls this at both points where the device is still alive. Safe to repeat,
    /// since a later extract finds no device and does nothing.
    public void ClearGpu()
    {
        if (m_device == null)
        {
            return;
        }

        m_heightTextures.Clear(m_device);
        m_holedMeshes.Clear(m_device);
        m_holeTextures.Clear(m_device);
        m_splatTextures.Clear(m_device);
        m_paletteTextures.Clear(m_device);
        m_device = null;
    }

    /// The holed chunk meshes cached for a heightfield, which is the holes test's observable.
    public int HoledMeshCount(ulong heightfieldUid) => m_holedMeshes.MeshCount(heightfieldUid);

    /// One item per visible terrain: the WHOLE terrain is a single draw list entry, and the
    /// renderer culls and picks levels for its chunks per view.
    public void ExtractRenderData(ExtractedScene snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        // No device means a headless consumer, which has nothing to draw.
        if (m_device == null)
        {
            return;
        }

        m_chunkScratchUsed = 0;
        m_nodeScratchUsed = 0;
        m_holedScratchUsed = 0;

        using (ProfileScope("Terrain.Extract"))
        {
            ForEach((ref TerrainComponent component, EntityHandle owner) =>
                ExtractTerrain(ref component, owner, snapshot));
        }
    }

    /// A grid sample's world position.
    private static Float3 SurfacePoint(Diligent.Heightfield.Heightfield field,
        in Float4x4 terrainWorld, int gx, int gz)
    {
        Float2 xz = field.GridToWorld(gx, gz);
        return TransformPoint(new Float3(xz.X, field.GetHeightAtGrid(gx, gz), xz.Y),
            terrainWorld);
    }

    private void ExtractTerrain(ref TerrainComponent component, EntityHandle owner,
        ExtractedScene snapshot)
    {
        if (!component.Visible || ((m_scene != null) && !m_scene.IsEffectivelyActive(owner)))
        {
            return;
        }

        TerrainResource? resource = component.Terrain.Get;
        if (resource == null)
        {
            return;
        }

        Diligent.Heightfield.Heightfield? heightfield = resource.Heightfield.Get;
        if ((heightfield == null) || heightfield.IsEmpty)
        {
            return;
        }

        TerrainChunkCache cache = GetOrBuildChunks(heightfield);
        if (cache.Chunks.Count == 0)
        {
            return;
        }

        TextureViewHandle heightView = m_heightTextures.GetOrCreate(m_device!, heightfield,
            heightfield.Version);
        if (!heightView.IsValid)
        {
            return;
        }

        // COPY the grid and the tree into this frame's own buffers. The snapshot is read at
        // record time, after arbitrary mid frame mutation, so borrowing the cache's storage
        // would be reading what a rebuild had already replaced.
        TerrainChunk[] chunkCopy = AcquireChunkScratch(cache.Chunks.Count);
        CollectionsMarshal.AsSpan(cache.Chunks).CopyTo(chunkCopy);

        ReadOnlySpan<TerrainQuadtreeNode> nodes = cache.Quadtree.Nodes;
        TerrainQuadtreeNode[] nodeCopy = AcquireNodeScratch(nodes.Length);
        nodes.CopyTo(nodeCopy);

        TerrainRenderData data = snapshot.Add<TerrainRenderData>();
        data.Category = RenderCategories.Opaque;
        data.RendererId = m_rendererId;
        data.Chunks = new ReadOnlyMemory<TerrainChunk>(chunkCopy, 0, cache.Chunks.Count);
        data.Nodes = new ReadOnlyMemory<TerrainQuadtreeNode>(nodeCopy, 0, nodes.Length);
        data.ChunkCount = (uint)cache.Chunks.Count;
        data.NodeCount = (uint)nodes.Length;
        data.HeightView = heightView;

        // The holed chunks' own buffers, none for the common terrain, copied the same way: the
        // records are by value and the buffers outlive the frame through the queue.
        ReadOnlySpan<HoledChunkMesh> holed = m_holedMeshes.GetOrBuild(m_device!, heightfield,
            CollectionsMarshal.AsSpan(cache.Chunks), heightfield.Version);
        if (!holed.IsEmpty)
        {
            HoledChunkMesh[] holedCopy = AcquireHoledScratch(holed.Length);
            holed.CopyTo(holedCopy);
            data.HoledMeshes = new ReadOnlyMemory<HoledChunkMesh>(holedCopy, 0, holed.Length);
            data.HoledMeshCount = (uint)holed.Length;
        }

        // The mask the rim is cut against, asked for only where there is something to cut.
        if (heightfield.HasHoles)
        {
            data.HoleView = m_holeTextures.GetOrCreate(m_device!, heightfield,
                heightfield.Version);
        }

        data.ChunkToWorld = (m_scene != null)
            ? m_scene.GetWorldMatrix(owner)
            : Float4x4.Identity();

        // The GPU pick's tag.
        data.EntityId = EntityTag.Pack(owner.Index, owner.Generation);
        data.GridSize = heightfield.Size;
        data.WorldSizeXZ = heightfield.WorldSize;
        data.MinY = heightfield.MinY;
        data.MaxY = heightfield.MaxY;

        int thresholdCount = System.Math.Min(DefaultThresholds.Length,
            TerrainRenderData.MaxLodThresholds);
        for (int i = 0; i < thresholdCount; i++)
        {
            data.Thresholds[i] = DefaultThresholds[i];
        }

        data.ThresholdCount = (uint)thresholdCount;
        data.LodBias = component.LodBias;

        ExtractMaterial(resource, data);

        // The WHOLE terrain's bounds, so the framework does not cull it while any chunk of it
        // is still visible.
        data.WorldCenter = TransformPoint(cache.LocalBounds.Center(), data.ChunkToWorld);
        data.WorldRadius = Length(cache.LocalBounds.Extents());
        data.WorldBounds = TransformAABB(cache.LocalBounds, data.ChunkToWorld);
    }

    private void ExtractMaterial(TerrainResource resource, TerrainRenderData data)
    {
        // The painted weights are the source of truth, and the texture pair derives from them.
        // A paint bumps the version, which re-uploads and rebuilds the renderer's cached
        // binding on the new view identities.
        SplatWeights? weights = resource.Weights.Get;
        if (weights != null)
        {
            SplatTextureViews views = m_splatTextures.GetOrCreate(m_device!, weights,
                weights.Version);
            data.WeightView = views.WeightView;
            data.IndexView = views.IndexView;
        }

        Diligent.Textures.Resource.Texture? albedo = resource.Base.Albedo.Get;
        if (albedo != null)
        {
            data.BaseAlbedoView = albedo.View;
        }

        Diligent.Textures.Resource.Texture? normal = resource.Base.Normal.Get;
        if (normal != null)
        {
            data.BaseNormalView = normal.View;
        }

        Diligent.Textures.Resource.Texture? orm = resource.Base.Orm.Get;
        if (orm != null)
        {
            data.BaseOrmView = orm.View;
        }

        Diligent.Textures.Resource.Texture? height = resource.Base.Height.Get;
        if (height != null)
        {
            data.BaseHeightView = height.View;
        }

        data.BaseTileScale = resource.Base.TileScale;
        data.HeightBlendContrast = resource.HeightBlendContrast;

        TerrainPaletteData? palette = resource.PaletteData;
        if ((palette == null) || !palette.IsValid)
        {
            // No cooked palette, so the base layer alone covers it.
            data.PaletteCount = 0;
            return;
        }

        m_scaleScratch.Clear();
        foreach (TerrainLayer layer in resource.Palette)
        {
            m_scaleScratch.Add(layer.TileScale);
        }

        PaletteGpu gpu = m_paletteTextures.GetOrCreate(m_device!, palette,
            CollectionsMarshal.AsSpan(m_scaleScratch));
        data.PaletteArrayView = gpu.ArrayView;
        data.NormalArrayView = gpu.NormalArrayView;
        data.OrmArrayView = gpu.OrmArrayView;
        data.HeightArrayView = gpu.HeightArrayView;
        data.MaskArrayView = gpu.MaskArrayView;
        data.TileScaleBuffer = gpu.TileScaleBuffer;
        data.TileScaleGeneration = gpu.Generation;
        data.PaletteCount = palette.SliceCount;
    }

    /// The chunk model for a heightfield, built on first sight.
    ///
    /// Keyed by the heightfield's UID rather than its address, for the same reason the texture
    /// caches are. A hot reload swaps the object, which is a new identity, and a sculpt bumps
    /// the version; either rebuilds, because the chunk bounds move with the heights and both
    /// culling and level selection read them.
    private TerrainChunkCache GetOrBuildChunks(Diligent.Heightfield.Heightfield heightfield)
    {
        if (m_chunkCache.TryGetValue(heightfield.Uid, out TerrainChunkCache? found))
        {
            if (found.Version == heightfield.Version)
            {
                return found;
            }

            _ = m_chunkCache.Remove(heightfield.Uid);
        }

        TerrainChunkCache cache = new TerrainChunkCache { Version = heightfield.Version };

        TerrainChunks.BuildChunks(heightfield, cache.Chunks);
        cache.Quadtree.Build(CollectionsMarshal.AsSpan(cache.Chunks),
            TerrainChunks.ChunksPerSide(heightfield.Size));

        foreach (TerrainChunk chunk in cache.Chunks)
        {
            cache.LocalBounds = Merge(cache.LocalBounds, chunk.Bounds);
        }

        m_chunkCache[heightfield.Uid] = cache;
        return cache;
    }

    private TerrainChunk[] AcquireChunkScratch(int count)
    {
        if (m_chunkScratchUsed >= m_chunkScratch.Count)
        {
            m_chunkScratch.Add(new TerrainChunk[Max(count, 64)]);
        }
        else if (m_chunkScratch[m_chunkScratchUsed].Length < count)
        {
            m_chunkScratch[m_chunkScratchUsed] = new TerrainChunk[count];
        }

        return m_chunkScratch[m_chunkScratchUsed++];
    }

    private TerrainQuadtreeNode[] AcquireNodeScratch(int count)
    {
        if (m_nodeScratchUsed >= m_nodeScratch.Count)
        {
            m_nodeScratch.Add(new TerrainQuadtreeNode[Max(count, 64)]);
        }
        else if (m_nodeScratch[m_nodeScratchUsed].Length < count)
        {
            m_nodeScratch[m_nodeScratchUsed] = new TerrainQuadtreeNode[count];
        }

        return m_nodeScratch[m_nodeScratchUsed++];
    }

    private HoledChunkMesh[] AcquireHoledScratch(int count)
    {
        if (m_holedScratchUsed >= m_holedScratch.Count)
        {
            m_holedScratch.Add(new HoledChunkMesh[Max(count, 16)]);
        }
        else if (m_holedScratch[m_holedScratchUsed].Length < count)
        {
            m_holedScratch[m_holedScratchUsed] = new HoledChunkMesh[count];
        }

        return m_holedScratch[m_holedScratchUsed++];
    }
}
