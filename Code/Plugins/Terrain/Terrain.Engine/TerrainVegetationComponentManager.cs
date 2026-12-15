using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Heightfield;
using Diligent.Materials;
using Diligent.Render;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Terrain;

/// The scene's render data provider for vegetation.
///
/// Per layer and chunk it scatters on demand, through Terrain's pure function of
/// the seed, keeps the set's terrain local instances composed into world space, and emits ONE
/// MultiMeshRenderData per set in range with the fade prefix as its count. Sets out of range
/// are absent from the snapshot, and the renderer evicts their GPU buffers after its eviction
/// window.
///
/// Invalidation: the heightfield uid and version, the splat uid and version, the entity world
/// matrix and the layer's scatter hash. A region notice, which the editor brushes send,
/// regrows only the touched chunks.
public class TerrainVegetationComponentManager
    : ResourceBindingComponentManager<TerrainVegetationComponent>, IRenderDataProvider,
    IStaticColliderSource
{
    /// The chunks scattered per extraction, per layer: a cold start spreads over frames.
    public const uint DefaultBuildBudget = 4;

    /// A layer's SLOT: its index in its own list, with the PROP list flagged in the top bit.
    ///
    /// The cache key, the chunk seed, which is the renderer's persistent buffer key, and the
    /// log lines all speak in slots, so a procedural layer and a prop layer at the same index
    /// never collide.
    public const uint PropSlotBit = 0x80000000;

    /// Keyed by the layer entity's tag.
    private readonly Dictionary<ulong, LayerCache> m_caches = [];
    private readonly List<HeightfieldRegion> m_pendingRegions = [];
    private readonly ScatterResult m_scatterScratch = new ScatterResult();
    private readonly List<uint> m_touchedScratch = [];
    private readonly List<ulong> m_staleScratch = [];

    /// BORROWED: the scene outlives its systems.
    private Scene? m_scene;
    private uint m_buildBudget = DefaultBuildBudget;
    private ulong m_builds;

    /// Every set's versions come from here, never from the set: a cache reset rebuilds its sets
    /// at 0, and a set counting from 0 again matched what the renderer (which keys sets by
    /// chunk) had uploaded, so a rescatter after the reset was never drawn.
    private uint m_nextVersion;

    /// A capsule per instance of every solid layer (CollisionRadius above 0) over the whole
    /// terrain, built through the same chunk path the drawing uses (the scatter with its rules
    /// for a procedural layer, the bucketed authored instances for a prop layer), so the trees
    /// physics has are the trees drawn.
    public override IStaticColliderSource AsStaticColliderSource => this;

    /// Vegetation draws in an editor as well as in a player, so this is NOT simulation gated.
    public override bool IsSimulationOnly => false;

    public uint BuildBudget => m_buildBudget;

    /// The region notices waiting for the next extraction, which is what a brush test reads
    /// to see that a stamp scoped its regrow.
    public int PendingRegionCount => m_pendingRegions.Count;

    /// The sets holding instances, for the tests and the heads up display.
    public int BuiltSetCount
    {
        get
        {
            int n = 0;
            foreach (KeyValuePair<ulong, LayerCache> entry in m_caches)
            {
                foreach (ChunkSet set in entry.Value.Sets)
                {
                    n += (set.Built && (set.World.Count != 0)) ? 1 : 0;
                }
            }

            return n;
        }
    }

    /// The instances across the built sets.
    public int InstanceCount
    {
        get
        {
            int n = 0;
            foreach (KeyValuePair<ulong, LayerCache> entry in m_caches)
            {
                foreach (ChunkSet set in entry.Value.Sets)
                {
                    n += set.Built ? set.World.Count : 0;
                }
            }

            return n;
        }
    }

    /// The scatters run, ever.
    public ulong BuildCount => m_builds;

    public static uint ProceduralSlot(uint index) => index;

    public static uint PropSlot(uint index) => index | PropSlotBit;

    public override void OnSceneCreate(Scene scene) => m_scene = scene;

    public void SetBuildBudget(uint chunksPerFrame) => m_buildBudget = chunksPerFrame;

    /// A sculpt or a paint over a region, in the sample grid coordinates of the heightfield
    /// the layers grow on: only the chunks it touches regrow on the next extraction. Without a
    /// notice, a heightfield or splat version bump regrows every chunk, the conservative
    /// fallback.
    public void InvalidateRegion(HeightfieldRegion region)
    {
        if (!region.IsEmpty)
        {
            m_pendingRegions.Add(region);
        }
    }

    /// The same notice from a nought to one FOOTPRINT rect, which is a mask or splat texel
    /// rect over the terrain footprint, mapped onto the heightfield's sample grid.
    public void InvalidateFootprint(float u0, float v0, float u1, float v1, int gridSize)
    {
        if ((gridSize <= 1) || (u1 < u0) || (v1 < v0))
        {
            return;
        }

        float span = gridSize - 1;
        HeightfieldRegion region = new HeightfieldRegion
        {
            MinX = Clamp((int)System.MathF.Floor(Clamp(u0, 0.0f, 1.0f) * span), 0, gridSize - 1),
            MaxX = Clamp((int)System.MathF.Ceiling(Clamp(u1, 0.0f, 1.0f) * span), 0,
                gridSize - 1),
            MinZ = Clamp((int)System.MathF.Floor(Clamp(v0, 0.0f, 1.0f) * span), 0, gridSize - 1),
            MaxZ = Clamp((int)System.MathF.Ceiling(Clamp(v1, 0.0f, 1.0f) * span), 0,
                gridSize - 1),
        };

        InvalidateRegion(region);
    }

    /// One MultiMeshRenderData per layer slot and chunk in range of the snapshot's view
    /// origin, or every chunk when the snapshot has none, which is a headless extraction.
    public void ExtractRenderData(ExtractedScene snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        if (m_scene == null)
        {
            return;
        }

        foreach (KeyValuePair<ulong, LayerCache> entry in m_caches)
        {
            entry.Value.SeenThisFrame = false;
        }

        uint budget = m_buildBudget;

        ForEach((ref TerrainVegetationComponent component, EntityHandle owner) =>
        {
            // Hidden or inactive: the layers keep their caches, marked seen, and draw nothing.
            bool active = component.Visible && m_scene!.IsEffectivelyActive(owner);
            List<ProceduralVegetationLayer> procedural = component.ProceduralLayers ?? [];
            List<PropVegetationLayer> props = component.PropLayers ?? [];

            EntityHandle terrainEntity = EntityHandle.Invalid;
            TerrainResource? res = null;
            if (active && FindTerrainFor(owner, out terrainEntity, out TerrainComponent terrain))
            {
                res = terrain.Terrain.Get;
            }

            Diligent.Heightfield.Heightfield? hf = res?.Heightfield.Get;
            if ((hf == null) || hf.IsEmpty)
            {
                for (int li = 0; li < procedural.Count; li++)
                {
                    CacheFor(owner, ProceduralSlot((uint)li)).SeenThisFrame = true;
                }

                for (int li = 0; li < props.Count; li++)
                {
                    CacheFor(owner, PropSlot((uint)li)).SeenThisFrame = true;
                }

                return;
            }

            SplatWeights? splat = res!.Weights.Get;
            VegetationMask? mask = component.Mask.Get;
            Guid ownerId = m_scene.GetEntityId(owner);
            Float4x4 entityWorld = m_scene.GetWorldMatrix(terrainEntity);
            for (int li = 0; li < procedural.Count; li++)
            {
                ProceduralVegetationLayer authored = procedural[li];
                ExtractLayer(snapshot, owner, ownerId, ProceduralSlot((uint)li), authored,
                    authored.ToScatterLayer(), default, hf, splat, mask, entityWorld,
                    ref budget);
            }

            for (int li = 0; li < props.Count; li++)
            {
                PropVegetationLayer authored = props[li];
                ExtractLayer(snapshot, owner, ownerId, PropSlot((uint)li), authored,
                    authored.ToScatterLayer(),
                    CollectionsMarshal.AsSpan(authored.Instances), hf, splat, mask, entityWorld,
                    ref budget);
            }
        });

        // A layer slot that no longer exists, a removed slot, a removed component or a
        // destroyed entity, drops its cache, and the renderer evicts its buffers.
        m_staleScratch.Clear();
        foreach (KeyValuePair<ulong, LayerCache> entry in m_caches)
        {
            if (!entry.Value.SeenThisFrame)
            {
                m_staleScratch.Add(entry.Key);
            }
        }

        foreach (ulong key in m_staleScratch)
        {
            _ = m_caches.Remove(key);
        }

        m_pendingRegions.Clear();
    }

    /// Not ready while a solid layer's heightfield, splat, mask or mesh is still resolving. An
    /// inactive terrain has no trunks, as an inactive rigid body has no body; the view toggles
    /// (the component's and a layer's Visible) do not matter.
    public bool CollectStaticCapsules(Scene scene, List<StaticCapsule> outCapsules)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outCapsules);

        if (m_scene == null)
        {
            return true;
        }

        bool ready = true;
        ForEach((ref TerrainVegetationComponent component, EntityHandle owner) =>
        {
            List<ProceduralVegetationLayer> procedural = component.ProceduralLayers ?? [];
            List<PropVegetationLayer> props = component.PropLayers ?? [];

            bool any = false;
            foreach (ProceduralVegetationLayer layer in procedural)
            {
                any |= IsSolid(layer);
            }

            foreach (PropVegetationLayer layer in props)
            {
                any |= IsSolid(layer);
            }

            if (!any || !scene.IsEffectivelyActive(owner))
            {
                return;
            }

            // No terrain to stand on: nothing grows, nothing is solid.
            if (!FindTerrainFor(owner, out EntityHandle terrainEntity,
                out TerrainComponent terrain))
            {
                return;
            }

            TerrainResource? res = terrain.Terrain.Get;
            Diligent.Heightfield.Heightfield? hf = res?.Heightfield.Get;
            if ((hf == null) || hf.IsEmpty || Pending(res!.Weights) || Pending(component.Mask))
            {
                ready = false;
                return;
            }

            SplatWeights? splat = res.Weights.Get;
            VegetationMask? mask = component.Mask.Get;
            Guid ownerId = scene.GetEntityId(owner);
            Float4x4 entityWorld = scene.GetWorldMatrix(terrainEntity);
            for (int li = 0; li < procedural.Count; li++)
            {
                ProceduralVegetationLayer grown = procedural[li];
                if (!CollectLayer(owner, ownerId, ProceduralSlot((uint)li), grown,
                    grown.ToScatterLayer(), default, hf, splat, mask, entityWorld, outCapsules))
                {
                    ready = false;
                }
            }

            for (int li = 0; li < props.Count; li++)
            {
                PropVegetationLayer placed = props[li];
                if (!CollectLayer(owner, ownerId, PropSlot((uint)li), placed,
                    placed.ToScatterLayer(), CollectionsMarshal.AsSpan(placed.Instances), hf,
                    splat, mask, entityWorld, outCapsules))
                {
                    ready = false;
                }
            }
        });

        return ready;
    }

    /// The component is a struct, so it cannot carry a field destructor: the manager owns the
    /// layer lists' lifetime. Here they are plain lists the collector takes, so the destroy
    /// only lets go of them.
    protected override void OnComponentCreated(ref TerrainVegetationComponent component,
        EntityHandle entity)
    {
        component.ProceduralLayers = [];
        component.PropLayers = [];
    }

    protected override void OnComponentDestroyed(ref TerrainVegetationComponent component,
        EntityHandle entity)
    {
        component.ProceduralLayers = null;
        component.PropLayers = null;
    }

    /// The largest axis scale a matrix applies: a bounds radius scales by at most this.
    private static float MaxAxisScale(in Float4x4 m)
    {
        float sx = Length(new Float3(m[0, 0], m[0, 1], m[0, 2]));
        float sy = Length(new Float3(m[1, 0], m[1, 1], m[1, 2]));
        float sz = Length(new Float3(m[2, 0], m[2, 1], m[2, 2]));
        return Max(sx, Max(sy, sz));
    }

    /// One cache per layer SLOT of an entity: the entity tag hashed with the slot index, so
    /// removing a slot drops exactly its cache.
    private static ulong CacheKey(EntityHandle owner, uint slot)
    {
        ulong entity = RenderExtract.PackEntity(owner);
        ReadOnlySpan<uint> one = new ReadOnlySpan<uint>(in slot);
        return Hashing.HashBytes(MemoryMarshal.AsBytes(one), entity);
    }

    private static void DirtyAll(LayerCache cache)
    {
        foreach (ChunkSet set in cache.Sets)
        {
            set.Dirty = true;
        }
    }

    /// The chunk an authored instance belongs to, by its terrain local XZ: exactly one, so a
    /// prop is never drawn twice.
    private static void ChunkOfInstance(LayerCache cache, in Float4x4 instance, out int outX,
        out int outZ)
    {
        TerrainChunk origin = cache.Chunks[0];
        float width = Max(origin.Bounds.Max.X - origin.Bounds.Min.X, 1.0e-6f);
        float depth = Max(origin.Bounds.Max.Z - origin.Bounds.Min.Z, 1.0e-6f);
        int last = cache.ChunksPerSide - 1;
        outX = Clamp((int)System.MathF.Floor((instance[3, 0] - origin.Bounds.Min.X) / width), 0,
            last);
        outZ = Clamp((int)System.MathF.Floor((instance[3, 2] - origin.Bounds.Min.Z) / depth), 0,
            last);
    }

    /// A resource that is named but not resolved yet: still loading, or never will be (a
    /// deleted asset, which the drawing warns about on its own).
    private static bool Pending<T>(Ref<T> reference)
        where T : class =>
        (reference.Id != Guid.Empty) && (reference.Get == null);

    private static bool IsSolid(VegetationLayerBase layer) => layer.CollisionRadius > 0.0f;

    /// The terrain a layer entity grows on: its own TerrainComponent, else the nearest
    /// ancestor's. False when there is none, and the terrain entity is left unassigned.
    private bool FindTerrainFor(EntityHandle layerEntity, out EntityHandle terrainEntity,
        out TerrainComponent outTerrain)
    {
        terrainEntity = EntityHandle.Invalid;
        outTerrain = default;

        TerrainComponentManager? terrains = m_scene!.GetSystem<TerrainComponentManager>();
        if (terrains == null)
        {
            return false;
        }

        EntityHandle e = layerEntity;
        for (uint depth = 0; (depth < 64) && e.IsAssigned; depth++)
        {
            if (terrains.Has(e))
            {
                terrainEntity = e;
                outTerrain = terrains.Get(e);
                return true;
            }

            e = m_scene.GetParent(e);
        }

        return false;
    }

    private LayerCache CacheFor(EntityHandle owner, uint slot)
    {
        ulong key = CacheKey(owner, slot);
        if (m_caches.TryGetValue(key, out LayerCache? found))
        {
            return found;
        }

        LayerCache created = new LayerCache { Slot = slot };
        m_caches[key] = created;
        return created;
    }

    private static void ResetCache(LayerCache cache, Diligent.Heightfield.Heightfield hf,
        Guid ownerId, uint slot)
    {
        cache.OwnerId = ownerId;
        cache.Slot = slot;
        cache.HeightfieldUid = hf.Uid;
        cache.HeightfieldVersion = hf.Version;
        cache.SplatUid = 0;
        cache.SplatVersion = 0;
        cache.Composed = false;
        cache.Chunks.Clear();
        TerrainChunks.BuildChunks(hf, cache.Chunks);
        cache.ChunksPerSide = TerrainChunks.ChunksPerSide(hf.Size);
        cache.Sets.Clear();
        foreach (TerrainChunk chunk in cache.Chunks)
        {
            cache.Sets.Add(new ChunkSet
            {
                Key = Scatter.ChunkSeed(ownerId, slot, chunk.ChunkX, chunk.ChunkZ),
            });
        }
    }

    private void Compose(LayerCache cache, ChunkSet set)
    {
        set.World.Clear();
        foreach (Float4x4 local in set.Local)
        {
            set.World.Add(local * cache.EntityWorld);
        }

        // The world bounds are the local box's corners through the entity matrix.
        AABB world = AABB.Empty();
        Float3 lo = set.LocalBounds.Min;
        Float3 hi = set.LocalBounds.Max;
        for (uint corner = 0; corner < 8; corner++)
        {
            Float3 p = new Float3(
                ((corner & 1) != 0) ? hi.X : lo.X,
                ((corner & 2) != 0) ? hi.Y : lo.Y,
                ((corner & 4) != 0) ? hi.Z : lo.Z);
            world.Expand(TransformPoint(p, cache.EntityWorld));
        }

        set.WorldCenter = world.Center();
        set.WorldRadius = Length(world.Extents());
        set.WorldBounds = world;

        // The renderer re-uploads the set's buffer on a version change.
        set.Version = ++m_nextVersion;
    }

    /// The authored instances this chunk holds, with the bounds grown as the scatter's are.
    private void BucketAuthored(LayerCache cache, int chunkIndex, ScatterLayer layer,
        AABB meshBounds, ReadOnlySpan<Float4x4> authored, Diligent.Heightfield.Heightfield? hf)
    {
        TerrainChunk chunk = cache.Chunks[chunkIndex];
        bool holes = (hf != null) && hf.HasHoles;
        m_scatterScratch.Clear();
        m_scatterScratch.LocalBounds = chunk.Bounds;
        foreach (Float4x4 instance in authored)
        {
            ChunkOfInstance(cache, instance, out int cx, out int cz);
            if ((cx != chunk.ChunkX) || (cz != chunk.ChunkZ))
            {
                continue;
            }

            // A prop standing over a CUT cell has no surface under it. It stays in the
            // authored list, so a fill brings it back and the eraser can still reach it, but
            // it does not draw: the one rule everywhere, props included.
            if (holes)
            {
                hf!.CellOfLocal(instance[3, 0], instance[3, 2], out int hx, out int hz);
                if (hf.CellHasHole(hx, hz))
                {
                    continue;
                }
            }

            m_scatterScratch.Transforms.Add(instance);
        }

        if ((m_scatterScratch.Transforms.Count != 0)
            && (meshBounds.Max.X >= meshBounds.Min.X))
        {
            float reach = Length(meshBounds.Extents()) + Length(meshBounds.Center());
            float grow = reach * Max(layer.ScaleRange.X, layer.ScaleRange.Y);
            AABB bounds = m_scatterScratch.LocalBounds;
            bounds.Min -= new Float3(grow, grow, grow);
            bounds.Max += new Float3(grow, grow, grow);
            m_scatterScratch.LocalBounds = bounds;
        }
    }

    private void BuildSet(LayerCache cache, int chunkIndex, Diligent.Heightfield.Heightfield hf,
        SplatWeights? splat, VegetationMask? mask, ScatterLayer layer, AABB meshBounds,
        ReadOnlySpan<Float4x4> authored, bool isProp)
    {
        ChunkSet set = cache.Sets[chunkIndex];

        // A PROP layer is placed rather than grown: its instances are bucketed by their own
        // position, and the procedural scatter is not run at all.
        if (isProp)
        {
            BucketAuthored(cache, chunkIndex, layer, meshBounds, authored, hf);
        }
        else
        {
            Scatter.ScatterChunk(set.Key, cache.Chunks[chunkIndex], hf, splat, mask, layer,
                meshBounds, m_scatterScratch);
        }

        if (m_scatterScratch.DensityClamped && !cache.WarnedClamp)
        {
            cache.WarnedClamp = true;
            GlobalLogger.Log(LogLevel.Warning,
                $"Vegetation: a layer is over budget, {layer.Density} instances per square metre wanted and {m_scatterScratch.EffectiveDensity} used, the cap being {layer.MaxInstancesPerChunk}");
        }

        // The previous list may be BORROWED by a snapshot still being recorded, so the
        // contents are replaced rather than the list: what a recorded snapshot borrowed stays
        // live for the frame it was taken in.
        set.Local.Clear();
        set.Local.AddRange(m_scatterScratch.Transforms);
        set.LocalBounds = m_scatterScratch.LocalBounds;
        set.Built = true;
        set.Dirty = false;
        Compose(cache, set);
        m_builds++;
    }

    /// Brings one layer slot's cache up to date with its sources: another heightfield, mesh or
    /// rule resets it; a sculpt, a paint or a new instance list dirties its chunks; a moved
    /// terrain recomposes them. Null when the layer's mesh does not resolve. The drawing and
    /// the colliders both go through it, then build the dirty chunks they need.
    private LayerCache? PrepareLayer(EntityHandle owner, Guid ownerId, uint slot,
        VegetationLayerBase authored, ScatterLayer layer, ReadOnlySpan<Float4x4> instances,
        Diligent.Heightfield.Heightfield hf, SplatWeights? splat, VegetationMask? mask,
        in Float4x4 entityWorld)
    {
        bool isProp = (slot & PropSlotBit) != 0;
        LayerCache cache = CacheFor(owner, slot);
        StaticMesh? mesh = authored.Mesh.Get;
        if (mesh == null)
        {
            // A reference that NAMES an asset whose load failed, one deleted, stale or that
            // failed to build, draws nothing: say so once, because a silently empty layer reads
            // as a broken brush. A nil reference is just an unfinished layer, and one not bound
            // yet, still loading or waiting for the editor's cook draws once its mesh arrives, so
            // those stay quiet.
            bool failed = authored.Mesh.IsBound && (authored.Mesh.State == ResourceState.Failed);
            if ((authored.Mesh.Id != Guid.Empty) && failed && !cache.WarnedNoMesh)
            {
                cache.WarnedNoMesh = true;
                string kind = isProp ? "prop" : "procedural";
                GlobalLogger.Log(LogLevel.Warning,
                    $"Vegetation: {kind} layer {slot & ~PropSlotBit} '{authored.Name}' has a mesh reference that does not resolve, one deleted, stale or that failed to build, so nothing will draw");
            }

            return null;
        }

        cache.WarnedNoMesh = false;

        ulong layerHash = VegetationLayers.LayerScatterHash(layer);

        // An identity change rebuilds the whole cache: another heightfield or its size, the
        // owner's persistent id, the mesh, or any scatter parameter.
        if ((cache.Chunks.Count == 0) || (cache.HeightfieldUid != hf.Uid)
            || (cache.OwnerId != ownerId) || (cache.MeshUid != mesh.Uid)
            || (cache.LayerHash != layerHash))
        {
            ResetCache(cache, hf, ownerId, slot);
            cache.LayerHash = layerHash;
            cache.MeshUid = mesh.Uid;
            cache.WarnedClamp = false;
        }

        // The placed instances ARE the content of a prop layer, so a stroke, or an undo of
        // one, is a hash change and the whole layer re-buckets. Props are few, and a sculpt
        // regrows everything anyway.
        ulong instancesHash = 0;
        if (isProp)
        {
            ulong count = (ulong)instances.Length;
            ReadOnlySpan<ulong> one = new ReadOnlySpan<ulong>(in count);
            instancesHash = Hashing.HashBytes(MemoryMarshal.AsBytes(one),
                0x9E3779B97F4A7C15UL);
            if (count > 0)
            {
                instancesHash = Hashing.HashBytes(MemoryMarshal.AsBytes(instances),
                    instancesHash);
            }
        }

        if (cache.InstancesHash != instancesHash)
        {
            DirtyAll(cache);
            cache.InstancesHash = instancesHash;
        }

        // A content change, a sculpt or a paint, regrows the touched chunks when the editor
        // said which, else every chunk.
        ulong splatUid = (splat != null) ? splat.Uid : 0;
        ulong splatVersion = (splat != null) ? splat.Version : 0;
        ulong maskUid = (mask != null) ? mask.Uid : 0;
        ulong maskVersion = (mask != null) ? mask.Version : 0;
        if ((cache.HeightfieldVersion != hf.Version) || (cache.SplatUid != splatUid)
            || (cache.SplatVersion != splatVersion) || (cache.MaskUid != maskUid)
            || (cache.MaskVersion != maskVersion))
        {
            if (m_pendingRegions.Count == 0)
            {
                DirtyAll(cache);
            }
            else
            {
                m_touchedScratch.Clear();
                foreach (HeightfieldRegion region in m_pendingRegions)
                {
                    Scatter.ChunksTouchedBy(region, cache.ChunksPerSide, m_touchedScratch);
                }

                foreach (uint index in m_touchedScratch)
                {
                    if (index < (uint)cache.Sets.Count)
                    {
                        cache.Sets[(int)index].Dirty = true;
                    }
                }
            }

            cache.HeightfieldVersion = hf.Version;
            cache.SplatUid = splatUid;
            cache.SplatVersion = splatVersion;
            cache.MaskUid = maskUid;
            cache.MaskVersion = maskVersion;
        }

        // The terrain entity's world matrix places the terrain local instances; a move
        // recomposes the built sets without rescattering them.
        if (!cache.Composed || (cache.EntityWorld != entityWorld))
        {
            cache.EntityWorld = entityWorld;
            cache.Composed = true;
            foreach (ChunkSet set in cache.Sets)
            {
                if (set.Built)
                {
                    Compose(cache, set);
                }
            }
        }

        return cache;
    }

    /// One layer slot's sets: the cache, its invalidation, and the emit of every chunk in
    /// range with the fade prefix as its count.
    private void ExtractLayer(ExtractedScene snapshot, EntityHandle owner, Guid ownerId,
        uint slot, VegetationLayerBase authored, ScatterLayer layer,
        ReadOnlySpan<Float4x4> instances, Diligent.Heightfield.Heightfield hf, SplatWeights? splat,
        VegetationMask? mask, in Float4x4 entityWorld, ref uint budget)
    {
        bool isProp = (slot & PropSlotBit) != 0;

        // A hidden layer keeps its sets, so unhiding regrows nothing.
        CacheFor(owner, slot).SeenThisFrame = true;
        if (!authored.Visible)
        {
            return;
        }

        LayerCache? cache = PrepareLayer(owner, ownerId, slot, authored, layer, instances, hf,
            splat, mask, entityWorld);
        if (cache == null)
        {
            return;
        }

        StaticMesh mesh = authored.Mesh.Get!;

        bool hasOrigin = snapshot.HasViewOrigin;
        Float3 origin = snapshot.ViewOrigin;
        float entityScale = MaxAxisScale(entityWorld);
        cache.Materials.Clear();
        foreach (Ref<Material> reference in authored.Materials)
        {
            cache.Materials.Add(reference.Get);
        }

        Material? material = (cache.Materials.Count == 0) ? null : cache.Materials[0];

        // Submesh routing ONLY when the mesh is given more than one material, a mesh
        // component's rule: a single entry is the whole mesh path, which keeps the batching.
        bool multiMaterial = cache.Materials.Count > 1;
        for (int i = 0; i < cache.Sets.Count; i++)
        {
            ChunkSet set = cache.Sets[i];

            // The distance from the view to the chunk: its built bounds, else the terrain's.
            float distance = 0.0f;
            if (hasOrigin)
            {
                Float3 center = set.WorldCenter;
                float radius = set.WorldRadius;
                if (!set.Built)
                {
                    TerrainChunk chunk = cache.Chunks[i];
                    center = TransformPoint(chunk.Bounds.Center(), entityWorld);
                    radius = Length(chunk.Bounds.Extents()) * entityScale;
                }

                distance = Max(0.0f, Length(origin - center) - radius);

                // Out of range: absent from the snapshot, and the renderer evicts it.
                if (distance >= layer.FadeEnd)
                {
                    continue;
                }
            }

            if (set.Dirty)
            {
                // Authored props re-bucket in one copy, outside the budget, which exists for
                // the procedural scatter, so a stroke lands whole. A procedural set past the
                // budget waits for a later frame, but one that was ALREADY built keeps drawing
                // what it had meanwhile: a dropped frame under a brush is a flicker.
                if (isProp || (budget > 0))
                {
                    BuildSet(cache, i, hf, splat, mask, layer, mesh.Bounds, instances, isProp);
                    if (!isProp)
                    {
                        budget--;
                    }
                }
                else if (!set.Built)
                {
                    // Never built: nothing stale to show until its turn.
                    continue;
                }
            }

            if (set.World.Count == 0)
            {
                continue;
            }

            float density = hasOrigin
                ? Scatter.DensityAtDistance(distance, layer.FadeStart, layer.FadeEnd)
                : 1.0f;
            uint count = Scatter.FadePrefix((uint)set.World.Count, density);
            if (count == 0)
            {
                continue;
            }

            MultiMeshRenderData rd = snapshot.Add<MultiMeshRenderData>();

            // The renderer dispatches on this flag, not on the type.
            rd.MultiMesh = true;
            rd.Key = set.Key;

            // Borrowed for the frame, the snapshot being immutable: the set replaces its
            // list's CONTENTS on a rebuild, never the list.
            rd.Transforms = set.WorldMemory;

            // The fade prefix, per frame.
            rd.InstanceCount = count;

            // The WHOLE set, uploaded once: the prefix then moves with the camera without a
            // re-upload, and no region ever draws a tail it was not written with.
            rd.UploadCount = (uint)set.World.Count;

            // The layer's own window, which is what the vertex shaders dissolve against per
            // instance: the prefix above stays the coarse bound and this removes the seam
            // between neighbouring chunks.
            rd.FadeStart = layer.FadeStart;
            rd.FadeEnd = layer.FadeEnd;

            // The scatter, so a re-upload only on a change.
            rd.Version = set.Version;
            rd.Mesh = mesh;
            rd.Material = material;
            rd.SubmeshMaterials = multiMaterial ? cache.MaterialsMemory : default;
            rd.WorldCenter = set.WorldCenter;
            rd.WorldRadius = set.WorldRadius;
            rd.WorldBounds = set.WorldBounds;
            rd.EntityId = RenderExtract.PackEntity(owner);
            rd.Category = RenderCategories.CategoryForMaterial(material);
            rd.SortBatchKey = SortKeys.BatchKey(mesh, material);
            rd.CastShadows = layer.CastShadows;
        }
    }

    /// One layer's capsules, every chunk whatever the camera sees: the same build the drawing
    /// does. False when its mesh is still resolving.
    private bool CollectLayer(EntityHandle owner, Guid ownerId, uint slot,
        VegetationLayerBase authored, ScatterLayer layer, ReadOnlySpan<Float4x4> instances,
        Diligent.Heightfield.Heightfield hf, SplatWeights? splat, VegetationMask? mask,
        in Float4x4 entityWorld, List<StaticCapsule> outCapsules)
    {
        if (!IsSolid(authored))
        {
            return true;
        }

        if (Pending(authored.Mesh))
        {
            return false;
        }

        LayerCache? cache = PrepareLayer(owner, ownerId, slot, authored, layer, instances, hf,
            splat, mask, entityWorld);
        if (cache == null)
        {
            return true;
        }

        bool isProp = (slot & PropSlotBit) != 0;
        AABB meshBounds = authored.Mesh.Get!.Bounds;
        for (int i = 0; i < cache.Sets.Count; i++)
        {
            ChunkSet set = cache.Sets[i];
            if (set.Dirty)
            {
                BuildSet(cache, i, hf, splat, mask, layer, meshBounds, instances, isProp);
            }

            foreach (Float4x4 m in set.World)
            {
                // The instance's scale from its matrix (its X axis's length: the scatter's
                // scale is uniform), its foot its translation.
                float scale = Length(new Float3(m[0, 0], m[0, 1], m[0, 2]));
                outCapsules.Add(new StaticCapsule
                {
                    Foot = new Float3(m[3, 0], m[3, 1], m[3, 2]),
                    Radius = authored.CollisionRadius * scale,
                    Height = authored.CollisionHeight * scale,
                    Group = authored.CollisionGroup,
                });
            }
        }

        return true;
    }

    /// One chunk's instances.
    private sealed class ChunkSet
    {
        /// The ChunkSeed, which is the renderer's persistent buffer key.
        public ulong Key;

        /// A fresh value per rebuild (m_nextVersion), so the renderer re-uploads on a change.
        public uint Version;
        public bool Built;

        /// Needs a rescatter before it can draw.
        public bool Dirty = true;

        public Float3 WorldCenter = new Float3(0, 0, 0);
        public float WorldRadius;
        public AABB WorldBounds = AABB.Empty();
        public AABB LocalBounds = AABB.Empty();

        /// The composed instances: terrain local through the entity world.
        public List<Float4x4> World { get; } = [];

        private Float4x4[]? m_worldCopy;

        /// The scatter itself, kept so a moved entity recomposes without rescattering.
        public List<Float4x4> Local { get; } = [];

        /// What a render data borrows: an array the list's contents are copied into, which the
        /// rebuild replaces in place, so the borrow stays valid for the frame it was taken in.
        /// The Beef handed over the list's own pointer; C# has no memory over a List.
        public ReadOnlyMemory<Float4x4> WorldMemory
        {
            get
            {
                if ((m_worldCopy == null) || (m_worldCopy.Length < World.Count))
                {
                    m_worldCopy = new Float4x4[System.Math.Max(World.Count, 16)];
                }

                CollectionsMarshal.AsSpan(World).CopyTo(m_worldCopy);
                return new ReadOnlyMemory<Float4x4>(m_worldCopy, 0, World.Count);
            }
        }
    }

    /// One layer entity's cache.
    private sealed class LayerCache
    {
        public Guid OwnerId;
        public uint Slot;
        public ulong HeightfieldUid;
        public ulong HeightfieldVersion;
        public ulong SplatUid;
        public ulong SplatVersion;
        public ulong MaskUid;
        public ulong MaskVersion;

        /// Scattered: a content hash of the authored instances.
        public ulong InstancesHash;
        public ulong LayerHash;
        public ulong MeshUid;
        public Float4x4 EntityWorld = Float4x4.Identity();
        public bool Composed;
        public int ChunksPerSide;
        public bool SeenThisFrame;

        /// The over budget warning fires once per layer.
        public bool WarnedClamp;

        /// And the unresolved mesh warning, likewise once per layer.
        public bool WarnedNoMesh;

        public List<TerrainChunk> Chunks { get; } = [];

        /// One per chunk, row major.
        public List<ChunkSet> Sets { get; } = [];

        /// The layer's materials, one per mesh slot, refreshed from its refs at each
        /// extraction: what the snapshot's submesh routing points at.
        public List<Material?> Materials { get; } = [];

        private Material?[]? m_materialCopy;

        /// The same for the material slots, which the submesh routing borrows.
        public ReadOnlyMemory<Material?> MaterialsMemory
        {
            get
            {
                if ((m_materialCopy == null) || (m_materialCopy.Length < Materials.Count))
                {
                    m_materialCopy = new Material?[System.Math.Max(Materials.Count, 4)];
                }

                CollectionsMarshal.AsSpan(Materials).CopyTo(m_materialCopy);
                return new ReadOnlyMemory<Material?>(m_materialCopy, 0, Materials.Count);
            }
        }
    }
}
