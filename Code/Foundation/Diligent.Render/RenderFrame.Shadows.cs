using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;

using static Diligent.Core.Hashing;

namespace Diligent.Render;

/// The per scene shadow inputs: each scene's camera independent caster list, the signature that
/// invalidates its cached atlas tiles, and the frame's tile layout across the one atlas.
public sealed partial class RenderFrame
{
    private void BuildShadowCasterList(ExtractedScene scene, SceneShadowContext context)
    {
        context.Casters.Clear();
        context.AnimatedSpheres.Clear();
        context.MovingCasters = 0;

        // Moved casters matter only to the cached (static) atlas tiles; without any, nothing is
        // kept.
        bool cached = false;
        foreach (LocalShadowCaster caster in scene.LocalShadowCasters)
        {
            cached = cached || caster.IsStatic;
        }

        context.BoundsFrame ^= 1;
        Dictionary<ulong, BoundingSphere> bounds = context.CasterBoundsById[context.BoundsFrame];
        Dictionary<ulong, BoundingSphere> lastBounds =
            context.CasterBoundsById[context.BoundsFrame ^ 1];
        bounds.Clear();
        context.ReceiverBounds = AABB.Empty();

        foreach (RenderData? data in scene.Items)
        {
            if (data == null)
            {
                continue;
            }

            // Everything drawn can receive a shadow, caster or not (a grass filler, a blended
            // glass): by its box where its producer gave one, which a flat ground keeps flat,
            // else its sphere. Bounds that are not finite would make the box meaningless.
            if (data.WorldBounds.IsValid())
            {
                context.ReceiverBounds.Expand(data.WorldBounds.Min);
                context.ReceiverBounds.Expand(data.WorldBounds.Max);
            }
            else if (float.IsFinite(data.WorldRadius) && float.IsFinite(data.WorldCenter.X)
                && float.IsFinite(data.WorldCenter.Y) && float.IsFinite(data.WorldCenter.Z))
            {
                Float3 r = new Float3(data.WorldRadius, data.WorldRadius, data.WorldRadius);
                context.ReceiverBounds.Expand(data.WorldCenter - r);
                context.ReceiverBounds.Expand(data.WorldCenter + r);
            }

            if ((data.Category != RenderCategories.Opaque)
                && (data.Category != RenderCategories.Masked))
            {
                continue;
            }

            if (!data.CastShadows)
            {
                // The producer opted out, vegetation fillers.
                continue;
            }

            // Drawn from the scene's retained meshes: kept out of the list, still tracked below
            // for the cached tiles (a mesh that moved redraws the tiles it touches either way).
            bool retained = (context.MeshScene != null) && MeshScene.DrawnFromMeshScene(data);

            // The list is HETEROGENEOUS: any renderer, terrain or an external one, can produce
            // a caster. Only the GENERIC base fields are read here, SortBatchKey included:
            // every producer sets it at extraction with the same BatchKey the draw list builder
            // sorts by, so there is nothing to recompute.
            uint stateBits = data.SortBatchKey & ((1u << (int)SortKeys.StateBits) - 1);

            // The one mesh specific need, a skinned caster's sphere, asks the data what it IS.
            // It used to gate on RendererId == 0, which is only the first REGISTERED renderer:
            // the terrain probe registers terrain alone, so that read bones out of terrain
            // fields, and the checked cast trapped on it.
            if (data.Kind == RenderDataKind.Mesh)
            {
                MeshRenderData mesh = (MeshRenderData)data;

                // A skinned caster deforms every frame, so its sphere is remembered and only
                // the static tiles whose light volume it overlaps are re-rendered.
                if (!mesh.BoneMatrices.IsEmpty && (mesh.BoneCount > 0))
                {
                    context.AnimatedSpheres.Add(new BoundingSphere(mesh.WorldCenter,
                        mesh.WorldRadius));
                    context.MovingCasters++;
                    if (!retained)
                    {
                        context.Casters.Add(new DrawItem(
                            SortKeys.MakeSortKey(data.Category, stateBits, 0), data));
                    }

                    continue;
                }
            }

            if (cached && (data.EntityId != 0))
            {
                // Any other caster is still unless its bounds changed since the last frame, or
                // it is new: then where it is and where it was both redraw, so its old shadow
                // leaves the cache.
                BoundingSphere sphere = new BoundingSphere(data.WorldCenter, data.WorldRadius);
                bounds[data.EntityId] = sphere;
                bool had = lastBounds.TryGetValue(data.EntityId, out BoundingSphere was);
                if (!had || (was.Center.X != sphere.Center.X)
                    || (was.Center.Y != sphere.Center.Y)
                    || (was.Center.Z != sphere.Center.Z) || (was.Radius != sphere.Radius))
                {
                    context.AnimatedSpheres.Add(sphere);
                    if (had)
                    {
                        context.AnimatedSpheres.Add(was);
                    }

                    context.MovingCasters++;
                }
            }

            if (!retained)
            {
                context.Casters.Add(new DrawItem(
                    SortKeys.MakeSortKey(data.Category, stateBits, 0), data));
            }
        }

        if (cached)
        {
            foreach (KeyValuePair<ulong, BoundingSphere> entry in lastBounds)
            {
                // Gone: its shadow leaves the cache.
                if (!bounds.ContainsKey(entry.Key))
                {
                    context.AnimatedSpheres.Add(entry.Value);
                    context.MovingCasters++;
                }
            }
        }

        if (context.MeshScene != null)
        {
            // The retained meshes receive shadows too, wherever they are drawn; and the casters
            // among them that appeared, moved or went this frame redraw the cached tiles they
            // touch (where they were and where they are), from the mesh scene's own list, not a
            // map by entity.
            foreach (AABB worldBox in context.MeshScene.WorldBoxes)
            {
                if (worldBox.IsValid())
                {
                    context.ReceiverBounds.Expand(worldBox.Min);
                    context.ReceiverBounds.Expand(worldBox.Max);
                }
            }

            if (cached)
            {
                ReadOnlySpan<Float4> changes = context.MeshScene.CasterChanges;
                foreach (Float4 sphere in changes)
                {
                    context.AnimatedSpheres.Add(new BoundingSphere(
                        new Float3(sphere.X, sphere.Y, sphere.Z), sphere.W));
                }

                context.MovingCasters += changes.Length;

                // A posed caster deforms every frame though its sphere may stay where it was (a
                // character animating in place): the tiles under it are drawn again each frame,
                // as for every skinned caster among the items above.
                ReadOnlySpan<Float4> spheres = context.MeshScene.Spheres;
                ReadOnlySpan<byte> casterFlags = context.MeshScene.Casters;
                foreach (uint index in context.MeshScene.Posed)
                {
                    if ((index < (uint)casterFlags.Length) && (casterFlags[(int)index] != 0)
                        && (spheres[(int)index].W >= 0.0f))
                    {
                        Float4 sphere = spheres[(int)index];
                        context.AnimatedSpheres.Add(new BoundingSphere(
                            new Float3(sphere.X, sphere.Y, sphere.Z), sphere.W));
                        context.MovingCasters++;
                    }
                }
            }
        }

        DrawItemSorter.RadixSortDrawItems(context.Casters, m_sortScratch);

        // The compact bounds, aligned to the SORTED order, so the per cascade cull streams them
        // rather than chasing each item.
        context.CasterBounds.Clear();
        foreach (DrawItem item in CollectionsMarshal.AsSpan(context.Casters))
        {
            context.CasterBounds.Add(new Float4(item.Data!.WorldCenter.X,
                item.Data!.WorldCenter.Y, item.Data!.WorldCenter.Z, item.Data!.WorldRadius));
        }
    }

    /// A signature over the STATIC casters' quantised transforms and their count. When it
    /// moves, the cached static layer re-renders for one cycle of frames in flight.
    ///
    /// Only the lights themselves feed this: a caster that moves, appears or goes redraws the
    /// tiles it touches on its own (BuildShadowCasterList's moving spheres).
    ///
    /// The Beef's mixin is a LOCAL FUNCTION, which closes over the running signature by
    /// reference as the mixin did.
    private static ulong StaticCasterSignature(ExtractedScene? scene)
    {
        if (scene == null)
        {
            return 0;
        }

        ulong signature = FnvOffsetBasis;

        foreach (LocalShadowCaster caster in scene.LocalShadowCasters)
        {
            if (!caster.IsStatic)
            {
                continue;
            }

            Mix(caster.Type);
            Mix(caster.PositionWS.X);
            Mix(caster.PositionWS.Y);
            Mix(caster.PositionWS.Z);
            Mix(caster.DirectionWS.X);
            Mix(caster.DirectionWS.Y);
            Mix(caster.DirectionWS.Z);
            Mix(caster.Range);
            Mix(caster.OuterAngle);
        }

        return signature;

        void Mix(float value)
        {
            // About a millimetre, which is finer than any change that ought to matter.
            ulong quantised = (ulong)(long)(value * 1000.0f);
            signature = unchecked((signature ^ quantised) * FnvPrime);
        }
    }

    /// Pools this frame's DISTINCT scenes in order of first appearance and records which one
    /// each view reads. Returns how many there are.
    private int BuildSceneContexts()
    {
        m_viewSceneIndex.Clear();
        for (int i = 0; i < m_views.ActiveCount; i++)
        {
            m_viewSceneIndex.Add(-1);
        }

        int sceneCount = 0;
        for (int i = 0; i < m_views.ActiveCount; i++)
        {
            ExtractedScene? scene = m_views.At(i).Scene;
            if (scene == null)
            {
                continue;
            }

            int slot = sceneCount;
            for (int k = 0; k < sceneCount; k++)
            {
                if (ReferenceEquals(m_sceneShadowPool[k].Scene, scene))
                {
                    slot = k;
                    break;
                }
            }

            if (slot == sceneCount)
            {
                while (m_sceneShadowPool.Count <= slot)
                {
                    m_sceneShadowPool.Add(new SceneShadowContext());
                }

                SceneShadowContext context = m_sceneShadowPool[slot];
                context.Scene = scene;
                context.MeshScene = null;
                context.Casters.Clear();
                context.CasterBounds.Clear();

                // Last frame's moving casters, kept to redraw what they left.
                context.PrevAnimatedSpheres.Clear();
                context.PrevAnimatedSpheres.AddRange(context.AnimatedSpheres);
                context.AnimatedSpheres.Clear();
                context.StaticTiles.Clear();
                context.StaticRenderTiles.Clear();
                context.EntryBase = 0;
                context.Ibl = null;
                sceneCount++;
            }

            m_viewSceneIndex[i] = slot;
            MeshScene? meshScene = m_views.At(i).MeshSceneToDraw;
            if (meshScene != null)
            {
                // The scene's views draw from it.
                m_sceneShadowPool[slot].MeshScene = meshScene;
            }
        }

        // A stale slot must not alias a fresh frame's set of scenes.
        for (int k = sceneCount; k < m_sceneShadowPool.Count; k++)
        {
            m_sceneShadowPool[k].Scene = null;
        }

        return sceneCount;
    }

    /// Lays out this frame's local light tiles across the ONE atlas, per scene, and decides
    /// which static tiles are dirty enough to re-render.
    private uint BuildLocalShadowTiles(int sceneCount)
    {
        uint capacity = ShadowSystem.AtlasTileCapacity;
        uint atlasResolution = m_shadows!.AtlasResolution;
        uint tileResolution = m_shadows.AtlasTileResolution;
        uint framesInFlight = m_shadows.FramesInFlight;

        // The per layer tile counters are GLOBAL, running across the scenes: one physical
        // atlas, its tile space handed out to whoever asks.
        uint realtimeTile = 0;
        uint staticTile = 0;
        uint staticTileCount = 0;

        for (int k = 0; k < sceneCount; k++)
        {
            SceneShadowContext context = m_sceneShadowPool[k];
            context.EntryBase = (uint)m_localShadows.Count;
            uint sceneStaticTileBase = staticTile;

            foreach (LocalShadowCaster caster in context.Scene!.LocalShadowCasters)
            {
                // A point light needs all six faces; a spot needs one.
                uint need = (caster.Type == 1) ? 6u : 1u;

                uint tileCounter = caster.IsStatic ? staticTile : realtimeTile;

                // Extraction already gave this caster an index within its own scene; whether it
                // FITS depends on the whole frame's budget. One that does not fit still
                // consumes its slots, as DEGENERATE entries the shading reads as unshadowed, so
                // every later caster's index stays aligned.
                bool fits = ((tileCounter + need) <= capacity)
                    && (((uint)m_localShadows.Count + need)
                        <= RenderLimits.MaxLocalShadowEntries);

                if (!fits)
                {
                    for (uint f = 0; (f < need)
                        && ((uint)m_localShadows.Count < RenderLimits.MaxLocalShadowEntries);
                        f++)
                    {
                        GpuLocalShadow dead = new GpuLocalShadow
                        {
                            // The shader's own guard reads this as unshadowed.
                            AtlasScaleBias = new Float4(0, 0, 0, 0),
                        };

                        m_localShadows.Add(dead);
                    }

                    continue;
                }

                List<AtlasDraw> destination = caster.IsStatic
                    ? m_staticAtlasDraws : m_realtimeAtlasDraws;
                for (uint f = 0; f < need; f++)
                {
                    uint tileIndex = tileCounter + f;
                    GpuLocalShadow entry = (need == 6)
                        ? ShadowMath.BuildPointShadowFace(caster, f, tileIndex, atlasResolution,
                            tileResolution)
                        : ShadowMath.BuildSpotShadow(caster, tileIndex, atlasResolution,
                            tileResolution);
                    entry.AtlasSelect = caster.IsStatic ? 1.0f : 0.0f;

                    AtlasTile rect = ShadowMath.AtlasTileRect(tileIndex, atlasResolution,
                        tileResolution);

                    LocalShadowTile tile = new LocalShadowTile
                    {
                        ViewProjection = entry.ViewProjection,
                        X = rect.X,
                        Y = rect.Y,
                        Width = rect.Width,
                        Height = rect.Height,

                        // A point and a spot share their position and reach, so one sphere
                        // culls the casters for either.
                        CullCenter = caster.PositionWS,
                        CullRadius = System.Math.Max(0.1f, caster.Range),
                    };

                    destination.Add(new AtlasDraw(tile, context));
                    m_localShadows.Add(entry);
                }

                tileCounter += need;
                if (caster.IsStatic)
                {
                    staticTile = tileCounter;
                }
                else
                {
                    realtimeTile = tileCounter;
                }
            }

            // The static layer, per scene: each tile is cached and re-rendered only when it has
            // to be, tracked by a COUNTDOWN so a dirtied tile refreshes every frame in flight's
            // copy. It is dirtied by the scene's static set changing, by the scene landing on a
            // different slot or tile range, which shifts the layout under it, by a new atlas
            // (its size changed, so its static layer starts empty), or by an animated caster
            // overlapping it.
            context.StaticTiles.Clear();
            foreach (AtlasDraw draw in CollectionsMarshal.AsSpan(m_staticAtlasDraws))
            {
                if (ReferenceEquals(draw.Context, context))
                {
                    context.StaticTiles.Add(draw.Tile);
                }
            }

            while (context.StaticTileDirty.Count < context.StaticTiles.Count)
            {
                context.StaticTileDirty.Add(0);
            }

            ulong signature = StaticCasterSignature(context.Scene);
            if ((signature != context.StaticSignature)
                || !ReferenceEquals(context.Scene, context.LastStaticScene)
                || (sceneStaticTileBase != context.StaticTileBase)
                || (m_shadows.AtlasGeneration != context.StaticAtlasGeneration))
            {
                context.StaticSignature = signature;
                context.LastStaticScene = context.Scene;
                context.StaticTileBase = sceneStaticTileBase;
                context.StaticAtlasGeneration = m_shadows.AtlasGeneration;
                Span<uint> dirty = CollectionsMarshal.AsSpan(context.StaticTileDirty);
                for (int t = 0; t < dirty.Length; t++)
                {
                    dirty[t] = framesInFlight;
                }
            }

            for (int t = 0; t < context.StaticTiles.Count; t++)
            {
                if (ShadowMath.MovingCasterTouchesTile(context.StaticTiles[t].CullCenter,
                    context.StaticTiles[t].CullRadius,
                    CollectionsMarshal.AsSpan(context.AnimatedSpheres),
                    CollectionsMarshal.AsSpan(context.PrevAnimatedSpheres)))
                {
                    CollectionsMarshal.AsSpan(context.StaticTileDirty)[t] = framesInFlight;
                }
            }

            context.StaticRenderTiles.Clear();
            for (int t = 0; t < context.StaticTiles.Count; t++)
            {
                if (context.StaticTileDirty[t] > 0)
                {
                    context.StaticRenderTiles.Add(context.StaticTiles[t]);
                    CollectionsMarshal.AsSpan(context.StaticTileDirty)[t]--;
                }
            }

            staticTileCount += (uint)context.StaticTiles.Count;
        }

        return staticTileCount;
    }
}
