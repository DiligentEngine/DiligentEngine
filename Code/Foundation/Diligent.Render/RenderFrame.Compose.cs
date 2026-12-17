using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Profiling;
using Diligent.RenderGraph;
using Diligent.RHI;

using static Diligent.Core.Math;

namespace Diligent.Render;

/// Composing the frame: the shared state the renderers are sized by, every pass declared into
/// the one graph, and the atlas and probe capture bodies.
public sealed partial class RenderFrame
{
    /// Composes every collected view into the frame's encoder.
    public void End()
    {
        if (m_encoder == null)
        {
            return;
        }

        ProfileScopeToken phase = GlobalProfiler.ProfileScope("Compose.Head");
        uint totalDraws = 0;
        for (int i = 0; i < m_views.ActiveCount; i++)
        {
            totalDraws += (uint)m_views.At(i).DrawList.Length;

            // A view drawn from a mesh scene draws at most each of its objects once a pass.
            MeshScene? meshScene = m_views.At(i).MeshSceneToDraw;
            if (meshScene != null)
            {
                totalDraws += meshScene.ObjectCount;
            }
        }

        // ---- The per scene shadow composition ----
        //
        // Views can show DIFFERENT scenes in one frame. Every shadow input comes from the
        // VIEW'S OWN scene through these contexts; sourcing them from one primary scene bleeds
        // one scene's shadows into another and never renders the other's at all.
        uint viewCount = (uint)m_views.ActiveCount;
        int sceneCount = BuildSceneContexts();

        bool anyDirectional = false;
        bool anyLocalCasters = false;
        for (int k = 0; k < sceneCount; k++)
        {
            SceneShadowContext context = m_sceneShadowPool[k];
            anyDirectional = anyDirectional || context.Scene!.DirectionalShadowData.Valid;
            anyLocalCasters = anyLocalCasters || !context.Scene!.LocalShadowCasters.IsEmpty;
        }

        // ONE array shared by every view, sized for their cascades. Each view fits and renders
        // its OWN cascades into its own layer range, and samples them.
        bool hasShadow = (m_shadows != null) && anyDirectional;
        TextureViewHandle shadowMap = hasShadow
            ? m_shadows!.PrepareFrame(m_frameIndex, viewCount) : TextureViewHandle.Invalid;
        ulong shadowGeneration = (m_shadows != null) ? m_shadows.Generation : 0;

        for (int k = 0; k < sceneCount; k++)
        {
            SceneShadowContext context = m_sceneShadowPool[k];
            if (context.Scene!.DirectionalShadowData.Valid
                || !context.Scene!.LocalShadowCasters.IsEmpty)
            {
                BuildShadowCasterList(context.Scene!, context);
            }
        }

        m_localShadows.Clear();
        m_realtimeAtlasDraws.Clear();
        m_staticAtlasDraws.Clear();

        TextureViewHandle atlasView = TextureViewHandle.Invalid;
        uint staticTileCount = 0;
        if ((m_shadows != null) && anyLocalCasters)
        {
            atlasView = m_shadows.PrepareAtlas(m_frameIndex);
        }

        if (atlasView.IsValid)
        {
            staticTileCount = BuildLocalShadowTiles(sceneCount);
        }

        ulong atlasGeneration = (m_shadows != null) ? m_shadows.Generation : 0;

        m_staticRenderDraws.Clear();
        for (int k = 0; k < sceneCount; k++)
        {
            SceneShadowContext context = m_sceneShadowPool[k];
            foreach (LocalShadowTile tile in CollectionsMarshal.AsSpan(
                context.StaticRenderTiles))
            {
                m_staticRenderDraws.Add(new AtlasDraw(tile, context));
            }
        }

        // The static layer's pass loads the layer and clears each tile it redraws. Without the
        // tile clear it must clear the whole layer, so a dirty tile redraws every static tile
        // with it.
        RenderPipelineHandle staticTileClear = ((m_shadows != null)
            && (m_staticRenderDraws.Count > 0))
            ? m_shadows.TileClearPipeline() : RenderPipelineHandle.Invalid;
        if ((m_staticRenderDraws.Count > 0) && !staticTileClear.IsValid)
        {
            m_staticRenderDraws.Clear();
            for (int k = 0; k < sceneCount; k++)
            {
                SceneShadowContext context = m_sceneShadowPool[k];
                foreach (LocalShadowTile tile in CollectionsMarshal.AsSpan(context.StaticTiles))
                {
                    m_staticRenderDraws.Add(new AtlasDraw(tile, context));
                }
            }
        }

        bool renderStatic = m_staticRenderDraws.Count > 0;

        // Only the atlas passes that actually re-emit casters this frame count toward the
        // renderers' ring sizing.
        uint localPassCount = (uint)(m_realtimeAtlasDraws.Count + m_staticRenderDraws.Count);

        phase.Dispose();
        phase = GlobalProfiler.ProfileScope("Compose.Prepare");
        PrepareRenderers(totalDraws, sceneCount, shadowMap, shadowGeneration, atlasView,
            atlasGeneration, localPassCount);

        phase.Dispose();
        phase = GlobalProfiler.ProfileScope("Compose.Declare");
        DeclareFrame(sceneCount, hasShadow, shadowMap, atlasView, staticTileCount, renderStatic,
            staticTileClear);

        // Unmap the decal ring before the graph executes.
        m_decalPass?.EndFrame();

        phase.Dispose();
        phase = GlobalProfiler.ProfileScope("Compose.Execute");
        _ = m_graph.Execute(m_encoder);
        phase.Dispose();

        // Age out the transient pool. Executing only RETURNS transients to it; this is what
        // destroys the entries nothing has used for a while. Without it the pool keeps every
        // size ever seen, which is invisible while one size recurs and an unbounded leak once
        // a viewport starts resizing.
        phase = GlobalProfiler.ProfileScope("Compose.GraphEndFrame");
        m_graph.EndFrame();
        phase.Dispose();

        phase = GlobalProfiler.ProfileScope("Compose.FinishFrame");
        foreach (Renderer renderer in m_registry.Unique)
        {
            renderer.FinishFrame();
        }

        phase.Dispose();

        // This frame's matrices become next frame's previous ones.
        m_prevViewProj.Clear();
        m_prevViewProj.AddRange(m_curViewProj);
        m_prevSkyViewProj.Clear();
        m_prevSkyViewProj.AddRange(m_curSkyViewProj);
        m_prevJitter.Clear();
        m_prevJitter.AddRange(m_curJitter);

        // The jitter's phase advances once per frame, if any view used it.
        if (m_anyViewTaa)
        {
            m_jitterIndex = (m_jitterIndex + 1) % 8;
        }

        m_anyViewTaa = false;

        m_encoder = null;
    }

    /// Hands the renderers this frame's shared state and sizes their transients ONCE.
    private void PrepareRenderers(uint totalDraws, int sceneCount, TextureViewHandle shadowMap,
        ulong shadowGeneration, TextureViewHandle atlasView, ulong atlasGeneration,
        uint localPassCount)
    {
        foreach (Renderer renderer in m_registry.Unique)
        {
            renderer.SetShadowMap(shadowMap, shadowGeneration);
        }

        foreach (Renderer renderer in m_registry.Unique)
        {
            renderer.SetShadowAtlas(atlasView, atlasGeneration, localPassCount);
        }

        // A probe capture re-emits the draws once per face, and those passes count into the per
        // object rings or they starve the forward and its draws silently disappear.
        uint captureFaces = ((m_probeSystem != null) && !m_probeSystem.Captures.IsEmpty)
            ? 6u : 0u;
        foreach (Renderer renderer in m_registry.Unique)
        {
            renderer.SetCaptureFacePasses(captureFaces);
        }

        uint pickPasses = (m_pick != null) ? m_pick.PendingTotal() : 0;
        foreach (Renderer renderer in m_registry.Unique)
        {
            renderer.SetPickPasses(pickPasses);
        }

        // Each scene's lights go up once a frame, whatever views and passes draw it.
        uint sceneLights = 0;
        for (int k = 0; k < sceneCount; k++)
        {
            sceneLights += (uint)m_sceneShadowPool[k].Scene!.Lights.Length;
        }

        foreach (Renderer renderer in m_registry.Unique)
        {
            renderer.SetSceneLights(sceneLights);
            renderer.SetViewCount((uint)m_views.ActiveCount);
        }

        // Each view draws its own cascades from its scene's caster list, so the shadow passes'
        // draws are every view's scene's casters together.
        uint casterDraws = 0;
        for (int i = 0; i < m_views.ActiveCount; i++)
        {
            if (m_viewSceneIndex[i] >= 0)
            {
                SceneShadowContext sceneContext = m_sceneShadowPool[m_viewSceneIndex[i]];

                // The retained meshes' casters draw from its batches, at most one each per
                // pass.
                casterDraws += (uint)sceneContext.Casters.Count
                    + ((sceneContext.MeshScene != null)
                        ? sceneContext.MeshScene.ObjectCount : 0);
            }
        }

        foreach (Renderer renderer in m_registry.Unique)
        {
            renderer.SetShadowCasterDraws(casterDraws);
        }

        if ((m_probeSystem != null) && (m_probeSystem.ActiveCount > 0))
        {
            m_probeSystem.Upload();
            foreach (Renderer renderer in m_registry.Unique)
            {
                renderer.SetProbes(m_probeSystem.PrefilterArrayView, m_probeSystem.ProbeBuffer,
                    m_probeSystem.ActiveCount);
            }
        }
        else
        {
            foreach (Renderer renderer in m_registry.Unique)
            {
                renderer.SetProbes(TextureViewHandle.Invalid, BufferHandle.Invalid, 0);
            }
        }

        // Any pending programmatic environment source, before the graph executes.
        if ((m_ibl != null) && m_ibl.Ready)
        {
            m_ibl.Upload(m_encoder!);
        }

        foreach (Renderer renderer in m_registry.Unique)
        {
            renderer.PrepareFrame(totalDraws, m_frameIndex);
        }

        foreach (Renderer renderer in m_registry.Unique)
        {
            renderer.UploadLocalShadows(CollectionsMarshal.AsSpan(m_localShadows),
                m_frameIndex);
        }

        // The skinning: each distinct skeleton's matrices written ONCE into the pool and copied
        // to the device, before any pass reads them. Every distinct scene at once (a scene's
        // instances cover every view of it): uploaded one scene at a time, each upload lost the
        // one before it, and every page but the last drew its skinned meshes in their bind pose.
        m_frameScenes.Clear();
        for (int k = 0; k < sceneCount; k++)
        {
            m_frameScenes.Add(m_sceneShadowPool[k].Scene!);
        }

        // The retained mesh scenes the camera views draw from, each once: their records, and
        // what the skinning upload then gives bones (their skinned objects' palettes).
        m_frameMeshScenes.Clear();
        for (int v = 0; v < m_views.ActiveCount; v++)
        {
            MeshScene? meshScene = m_views.At(v).MeshSceneToDraw;
            if ((meshScene != null) && !m_frameMeshScenes.Contains(meshScene))
            {
                m_frameMeshScenes.Add(meshScene);
            }
        }

        if (m_frameMeshScenes.Count > 0)
        {
            foreach (Renderer renderer in m_registry.Unique)
            {
                renderer.UploadMeshScenes(CollectionsMarshal.AsSpan(m_frameMeshScenes),
                    m_encoder!);
            }
        }

        foreach (Renderer renderer in m_registry.Unique)
        {
            renderer.UploadSkinning(CollectionsMarshal.AsSpan(m_frameScenes), m_encoder!);
        }

        m_clusters?.PrepareFrame(m_frameIndex, (uint)m_views.ActiveCount);

        // The per worker pools are reset once, before any view.
        m_pass.BeginFrame(m_frameIndex);
    }

    /// Declares every pass of the frame into the one graph.
    private void DeclareFrame(int sceneCount, bool hasShadow, TextureViewHandle shadowMap,
        TextureViewHandle atlasView, uint staticTileCount, bool renderStatic,
        RenderPipelineHandle staticTileClear)
    {
        if (m_views.ActiveCount > 0)
        {
            m_graph.SetOutputSize(m_views.At(0).Width, m_views.At(0).Height);
        }

        uint cascadeCount = (m_shadows != null) ? ShadowSystem.CascadeCount : 4;
        uint shadowResolution = (m_shadows != null) ? m_shadows.Resolution : 1024;

        // The environment precompute, PER SCENE: each scene's authored sky builds into ITS
        // context's persistent products when dirty, and each view samples its own set. The
        // procedural sky follows that scene's key light, so its disc and its ambient agree.
        if ((m_ibl != null) && m_ibl.Ready)
        {
            m_ibl.BeginFrame(m_graph);
            for (int k = 0; k < sceneCount; k++)
            {
                SceneShadowContext context = m_sceneShadowPool[k];
                DirectionalShadow directional = context.Scene!.DirectionalShadowData;
                Float3 sun = directional.Valid
                    ? directional.Direction : new Float3(0.0f, -1.0f, 0.0f);
                context.Ibl = m_ibl.Prepare(context.Scene!, context.Scene!.Sky, sun, m_graph);
            }
        }

        // The local light atlas is a two layer array. The realtime layer re-renders every
        // frame; the static one only its dirty tiles. Each pass targets its own layer and
        // renders its tiles at their own viewports. The realtime pass clears its layer; the
        // static pass loads its layer, which holds the clean tiles, and clears each tile it
        // redraws (staticTileClear), or clears whole when it redraws every tile. Every forward
        // pass reads the array, which orders both ahead of it and barriers it readable.
        RGHandle atlasHandle = RGHandle.Invalid;
        bool atlasActive = atlasView.IsValid
            && ((m_realtimeAtlasDraws.Count > 0) || (staticTileCount > 0));

        if (atlasActive)
        {
            atlasHandle = m_shadows!.ImportAtlas(m_graph, m_frameIndex);
            DeclareAtlasLayer(atlasHandle, 0, m_realtimeAtlasDraws,
                RenderPipelineHandle.Invalid);
            if (renderStatic)
            {
                DeclareAtlasLayer(atlasHandle, 1, m_staticRenderDraws, staticTileClear);
            }
        }

        RGHandle shadowHandle = RGHandle.Invalid;
        bool shadowActive = hasShadow && shadowMap.IsValid;
        if (shadowActive)
        {
            shadowHandle = m_shadows!.ImportTarget(m_graph, m_frameIndex);
        }

        // EVERY view's cascade passes are declared up front, before any forward pass. The
        // array is one imported resource: a forward pass sampling the whole of it declared
        // before a later view's cascade writes would find those layers still in the attachment
        // state rather than readable. Fitting them all first means every layer is written and
        // barriered before the first sample.
        m_viewShadows.Clear();
        m_viewShadowDebug.Clear();
        for (int s = 0; s < 1 + ShadowCascades.Count; s++)
        {
            m_shadowCasterSums[s] = 0.0;
        }

        while (m_cascadeCasters.Count
            < (int)ShadowSystem.MaxShadowViews * ShadowCascades.Count)
        {
            m_cascadeCasters.Add([]);
            m_cascadeCasterBounds.Add([]);
        }

        while (m_cascadeMeshCasters.Count < (int)ShadowSystem.MaxShadowViews)
        {
            m_cascadeMeshCasters.Add([]);
            m_cascadeMeshCasterCounts.Add(0);
        }

        for (int i = 0; i < m_views.ActiveCount; i++)
        {
            m_viewShadows.Add(new ShadowBinding());
            m_viewShadowDebug.Add(new ViewShadowDebug());
        }

        // A shadow lookup reaches past its texel (the PCF kernel, the normal offset): the
        // caster's sphere is widened by that much in the cascade's texels. Taken ONCE, outside
        // the view loop, where the Beef declared them inside: a C# stackalloc in a loop body
        // allocates again each turn rather than reusing the slot.
        Span<BoundingFrustum> slices = stackalloc BoundingFrustum[ShadowCascades.Count];
        Span<float> margins = stackalloc float[ShadowCascades.Count];

        for (int i = 0; i < m_views.ActiveCount; i++)
        {
            // Every view, shadowed or not, carries its scene's entry base: its lights' scene
            // relative indices offset into the frame's concatenated buffer.
            SceneShadowContext? context = (m_viewSceneIndex[i] >= 0)
                ? m_sceneShadowPool[m_viewSceneIndex[i]] : null;
            Span<ShadowBinding> bindings = CollectionsMarshal.AsSpan(m_viewShadows);
            Span<ViewShadowDebug> debug = CollectionsMarshal.AsSpan(m_viewShadowDebug);
            bindings[i].LocalShadowEntryBase = (context != null) ? context.EntryBase : 0;
            debug[i].LocalEntryBase = bindings[i].LocalShadowEntryBase;

            if (!shadowActive)
            {
                continue;
            }

            // The map exists this frame, so EVERY view binds and declares it, the views whose
            // scenes cast nothing and the views past the cascade budget included.
            bindings[i].SampleView = shadowMap;
            bindings[i].Handle = shadowHandle;
            debug[i].MapBound = true;

            if (i >= (int)ShadowSystem.MaxShadowViews)
            {
                continue;
            }

            // THIS view's scene must have a caster of its own: another scene's key light must
            // never shadow, or leak light into, this one.
            if ((context == null) || !context.Scene!.DirectionalShadowData.Valid)
            {
                continue;
            }

            RenderView view = m_views.At(i);
            Float3 lightDirection = context.Scene!.DirectionalShadowData.Direction;

            // The scene's reach (its environment settings), from the view's eye (ShadowReach).
            SceneShadowSettings reach = context.Scene!.ShadowSettings;
            float distance = ShadowMath.ShadowReach(view.Camera, reach.Distance);

            // Fitted to what the scene draws: a slice over its edge shrinks to the overlap, and
            // one with nothing in it (up into the sky) draws no casters.
            AABB receiverBounds = context.ReceiverBounds;
            ShadowCascades cascades = ShadowMath.ComputeCascades(view.Camera, lightDirection,
                distance, shadowResolution, System.Math.Clamp(reach.CascadeSplit, 0.0f, 1.0f),
                receiverBounds);
            for (uint c = 0; c < cascadeCount; c++)
            {
                debug[i].CascadesWithReceivers += cascades.HasReceivers[(int)c] ? 1u : 0u;
            }

            cascades.FarFade = reach.FadeDistance;

            // The caster light's own biases and strength ride with its cascades.
            DirectionalShadow caster = context.Scene!.DirectionalShadowData;
            cascades.NormalBias = caster.NormalBias;
            cascades.DepthBias = caster.DepthBias;
            cascades.Strength = caster.Strength;
            uint layerBase = (uint)i * cascadeCount;

            // The casters whose shadow can reach this view. They come from the view's SCENE's
            // camera independent list, not this view's culled draw list, since an off camera
            // caster can shadow what the view sees; but one whose shadow, swept along the light
            // as far as a cascade carries it, misses everything the view receives shadows on is
            // dropped here. Each cascade then draws only the casters whose shadow lands on what
            // it shades: its slice of the view and the blend band before it
            // (CascadeReceiverDepths). Without this every cascade whose box holds a forest
            // draws all of it, four times over.
            using (GlobalProfiler.ProfileScope("shadow.viewCull"))
            {
                BoundingFrustum receivers = ShadowMath.ShadowReceiverFrustum(view.Camera,
                    distance);
                Float3 lightDir = Normalized(lightDirection);

                for (uint c = 0; c < cascadeCount; c++)
                {
                    ShadowMath.CascadeReceiverDepths(cascades, view.Camera.NearPlane, (int)c,
                        out float nearDepth, out float farDepth);
                    slices[(int)c] = ShadowMath.ShadowSliceFrustum(view.Camera, nearDepth,
                        farDepth);
                    margins[(int)c] = cascades.TexelWorldSize[(int)c]
                        * (2.0f + cascades.NormalBias);
                    m_cascadeCasters[(i * ShadowCascades.Count) + (int)c].Clear();
                    m_cascadeCasterBounds[(i * ShadowCascades.Count) + (int)c].Clear();
                }

                uint reaching = 0;
                for (int k = 0; k < context.Casters.Count; k++)
                {
                    Float4 casterBounds = context.CasterBounds[k];

                    // Its shadow runs along the light no further than the scene's bounds: past
                    // them there is nothing to land on (a tree's shadow ends at the ground).
                    float sweep = ShadowMath.ShadowSweepLength(casterBounds, lightDir,
                        cascades.CasterReach, context.ReceiverBounds);
                    if (!ShadowMath.CasterShadowReachesView(receivers, lightDir, sweep,
                        casterBounds))
                    {
                        continue;
                    }

                    reaching++;
                    for (uint c = 0; c < cascadeCount; c++)
                    {
                        Float4 widened = new Float4(casterBounds.X, casterBounds.Y,
                            casterBounds.Z, casterBounds.W + margins[(int)c]);
                        if (cascades.HasReceivers[(int)c]
                            && ShadowMath.CasterShadowReachesView(slices[(int)c], lightDir,
                                sweep + margins[(int)c], widened))
                        {
                            m_cascadeCasters[(i * ShadowCascades.Count) + (int)c]
                                .Add(context.Casters[k]);
                            m_cascadeCasterBounds[(i * ShadowCascades.Count) + (int)c]
                                .Add(casterBounds);
                        }
                    }
                }

                // The mesh scene's casters, chosen the same way: a bit per cascade, per object.
                m_cascadeMeshCasterCounts[i] = 0;
                if (context.MeshScene != null)
                {
                    ReadOnlySpan<Float4> spheres = context.MeshScene.Spheres;
                    ReadOnlySpan<byte> casts = context.MeshScene.Casters;
                    if (m_cascadeMeshCasters[i].Length < spheres.Length)
                    {
                        m_cascadeMeshCasters[i] = new byte[spheres.Length];
                    }

                    m_cascadeMeshCasterCounts[i] = spheres.Length;
                    Span<byte> masks = m_cascadeMeshCasters[i].AsSpan(0, spheres.Length);
                    masks.Clear();
                    for (int k = 0; k < spheres.Length; k++)
                    {
                        Float4 casterBounds = spheres[k];
                        if ((casterBounds.W < 0.0f) || (casts[k] == 0))
                        {
                            continue;
                        }

                        float sweep = ShadowMath.ShadowSweepLength(casterBounds, lightDir,
                            cascades.CasterReach, context.ReceiverBounds);
                        if (!ShadowMath.CasterShadowReachesView(receivers, lightDir, sweep,
                            casterBounds))
                        {
                            continue;
                        }

                        reaching++;
                        byte mask = 0;
                        for (uint c = 0; c < cascadeCount; c++)
                        {
                            Float4 widened = new Float4(casterBounds.X, casterBounds.Y,
                                casterBounds.Z, casterBounds.W + margins[(int)c]);
                            if (cascades.HasReceivers[(int)c]
                                && ShadowMath.CasterShadowReachesView(slices[(int)c], lightDir,
                                    sweep + margins[(int)c], widened))
                            {
                                mask |= (byte)(1U << (int)c);
                            }
                        }

                        masks[k] = mask;
                    }
                }

                debug[i].DirectionalCasters = reaching;
                for (uint c = 0; c < cascadeCount; c++)
                {
                    debug[i].CascadeCasters[(int)c] =
                        (uint)m_cascadeCasters[(i * ShadowCascades.Count) + (int)c].Count;
                }

                CountShadowCasters(reaching, i, cascadeCount);
            }

            for (uint c = 0; c < cascadeCount; c++)
            {
                Float4x4 cascadeViewProj = cascades.ViewProjection[(int)c];
                uint layer = layerBase + c;

                // Still cleared when it has nothing to shadow, so its layer never holds an old
                // frame.
                bool draws = cascades.HasReceivers[(int)c];
                List<DrawItem> kept = m_cascadeCasters[(i * ShadowCascades.Count) + (int)c];
                List<Float4> keptBounds =
                    m_cascadeCasterBounds[(i * ShadowCascades.Count) + (int)c];
                ReadOnlyMemory<byte> meshCascades =
                    new ReadOnlyMemory<byte>(m_cascadeMeshCasters[i], 0,
                        m_cascadeMeshCasterCounts[i]);
                byte cascadeBit = (byte)(1U << (int)c);
                SceneShadowContext cascadeContext = context;

                _ = m_graph.AddRenderPass("shadow.cascade", builder =>
                {
                    _ = builder.SetDepthTarget(shadowHandle, LoadOp.Clear, StoreOp.Store,
                        Depth.ClearValue, new RGSubresourceRange(0, 0, layer, 1));
                    _ = builder.SetViewport(0, 0, shadowResolution, shadowResolution);

                    _ = builder.SetExecute(encoder =>
                    {
                        if (!draws)
                        {
                            return;
                        }

                        // A cascade follows its OWNING view's level selection, so the
                        // shadow matches what that view draws.
                        RecordShadowCasters(encoder, CollectionsMarshal.AsSpan(kept),
                            m_registry, cascadeViewProj, default, 0.0f, true,
                            CollectionsMarshal.AsSpan(keptBounds), view, cascadeContext.Scene,
                            true, cascadeContext.MeshScene, meshCascades, cascadeBit);
                    });
                });
            }

            bindings[i].Cascades = cascades;
            bindings[i].LayerBase = layerBase;
            bindings[i].Valid = true;
            debug[i].Directional = true;
        }

        // The probe arrays: the captured one's layout is initialised once, so the slices no
        // probe has claimed are readable rather than undefined under the whole array binding,
        // and both are imported ONCE so the capture passes and the forward share one resource,
        // which is what orders the capture ahead of the shading.
        RGHandle probeCaptured = RGHandle.Invalid;
        RGHandle probePrefiltered = RGHandle.Invalid;
        bool probeActive = false;
        if ((m_probeSystem != null) && (m_probeSystem.ActiveCount > 0))
        {
            m_probeSystem.InitLayouts(m_encoder!);
            probeCaptured = m_probeSystem.ImportCaptured(m_graph);
            probePrefiltered = m_probeSystem.ImportPrefiltered(m_graph);
            probeActive = true;
        }

        if (probeActive)
        {
            DeclareProbeCapture(sceneCount, probeCaptured, probePrefiltered, atlasHandle,
                atlasActive);
        }

        // The frame global resources end here; the debug lookup searches a view's own range
        // first, names repeating per view, and falls back to this prefix.
        int frameGlobalResourceEnd = m_graph.Resources.Length;

        m_imported.Clear();

        // The decal ring brackets the WHOLE view loop once, each view accumulating its own
        // slots within it.
        m_decalPass?.BeginFrame(m_frameIndex);

        for (int i = 0; i < m_views.ActiveCount; i++)
        {
            DeclareView(i, atlasHandle, atlasActive, probePrefiltered, probeActive,
                frameGlobalResourceEnd);
        }

        // The view independent screen overlay: drawn ONCE per distinct target at its full
        // extent rather than per viewport, so a whole window overlay is not duplicated across a
        // split screen. Declared after every view's passes, so it composites on top.
        if ((m_debugPass != null) && (m_debugScreen != null))
        {
            uint overlayIndex = (uint)m_views.ActiveCount;
            foreach (TargetImport import in CollectionsMarshal.AsSpan(m_imported))
            {
                m_debugPass.DeclareScreen(m_graph, import.Handle, Float4x4.Identity(),
                    m_debugScreen, null, null, import.Format, 0, 0, import.Width,
                    import.Height, m_frameIndex, overlayIndex);
                overlayIndex++;
            }
        }
    }

    /// One atlas layer's depth pass over a list of tiles, which can span several scenes: each
    /// draw records ITS OWN scene's casters. With `tileClear` the pass loads the layer and
    /// clears each tile it draws to the far depth first; without it the pass clears the layer.
    private void DeclareAtlasLayer(RGHandle atlasHandle, uint layer, List<AtlasDraw> draws,
        RenderPipelineHandle tileClear)
    {
        if (draws.Count == 0)
        {
            return;
        }

        uint atlasResolution = m_shadows!.AtlasResolution;

        _ = m_graph.AddRenderPass("shadow.atlas", builder =>
        {
            _ = builder.SetDepthTarget(atlasHandle,
                tileClear.IsValid ? LoadOp.Load : LoadOp.Clear, StoreOp.Store,
                Depth.ClearValue, new RGSubresourceRange(0, 0, layer, 1));

            // The pass's default; each tile sets its own below.
            _ = builder.SetViewport(0, 0, atlasResolution, atlasResolution);

            _ = builder.SetExecute(encoder =>
            {
                foreach (AtlasDraw draw in CollectionsMarshal.AsSpan(draws))
                {
                    LocalShadowTile tile = draw.Tile;
                    encoder.SetViewport(tile.X, tile.Y, tile.Width, tile.Height);
                    encoder.SetScissor((int)tile.X, (int)tile.Y, tile.Width, tile.Height);
                    if (tileClear.IsValid)
                    {
                        // This tile to the far depth.
                        encoder.SetPipeline(tileClear);
                        encoder.Draw(3, 1, 0, 0);
                    }

                    RecordShadowCasters(encoder,
                        CollectionsMarshal.AsSpan(draw.Context!.Casters), m_registry,
                        tile.ViewProjection, tile.CullCenter, tile.CullRadius, false, default,
                        null, draw.Context!.Scene, false, draw.Context!.MeshScene);
                }
            });
        });
    }

    /// Renders one dirty probe's six faces into its slices, BEFORE the main views, which then
    /// sample the result.
    ///
    /// Feedback safe: the capture's own shading samples its scene's environment only, never the
    /// probe array it is writing.
    private void DeclareProbeCapture(int sceneCount, RGHandle captured, RGHandle prefiltered,
        RGHandle atlasHandle, bool atlasActive)
    {
        if ((m_ibl == null) || !m_ibl.Ready || (m_sky == null))
        {
            return;
        }

        ReadOnlySpan<ProbeCaptureTask> captures = m_probeSystem!.Captures;
        if (captures.IsEmpty)
        {
            return;
        }

        // The arrays' size: BeginFrame keeps them at it.
        uint resolution = m_probeSystem.Resolution;
        float nearZ = ReflectionProbeSystem.CaptureNear;
        float farZ = ReflectionProbeSystem.CaptureFar;

        // Round robin: ONE dirty probe per frame, cycling. That keeps a capture to six faces a
        // frame and spreads a multi probe scene's work out.
        ProbeCaptureTask task = captures[(int)(m_probeCaptureCursor % (uint)captures.Length)];
        m_probeCaptureCursor++;

        // The capture renders the probe's OWNING scene, a probe in one scene never baking
        // another's geometry, and lights it with ITS scene's environment.
        ExtractedScene? captureScene = task.Scene;
        IblContext? captureIbl = null;

        // The scene's retained meshes, if its views draw them.
        MeshScene? captureMeshes = null;
        for (int k = 0; k < sceneCount; k++)
        {
            if (ReferenceEquals(m_sceneShadowPool[k].Scene, captureScene))
            {
                captureIbl = m_sceneShadowPool[k].Ibl;
                captureMeshes = m_sceneShadowPool[k].MeshScene;
                break;
            }
        }

        if ((captureScene == null) || (captureIbl == null))
        {
            return;
        }

        IblBinding ibl = new IblBinding
        {
            PrefilterHandle = captureIbl.PrefilterHandle,
            BrdfHandle = m_ibl.BrdfHandle,
            ShHandle = captureIbl.ShHandle,
            ShBuffer = captureIbl.ShBuffer,
            PrefilterView = captureIbl.PrefilterView,
            BrdfView = m_ibl.BrdfView,
            MaxLod = IBLSystem.MaxLod,
            Generation = captureIbl.Generation,
            Valid = true,
        };

        // The primary view's cascade binding is reused, along with the local atlas. The capture
        // shading samples both depth textures statically, so the binding MUST be valid or the
        // graph never barriers them readable and they stay in their attachment state. The
        // cascades are geometrically the main camera's, which is an approximation for a face.
        ShadowBinding shadow = (m_viewShadows.Count == 0)
            ? new ShadowBinding() : m_viewShadows[0];
        shadow.AtlasHandle = atlasHandle;
        shadow.AtlasValid = atlasActive;

        uint layerBase = ReflectionProbeSystem.LayerBase(task.Slot);
        float sunIntensity = captureIbl.HasSunDisc ? captureIbl.Sky.SunIntensity : 0.0f;

        for (uint face = 0; face < 6; face++)
        {
            ViewCamera camera = ProbeCapture.FaceCamera(task.Center, face, nearZ, farZ);
            RenderView view = m_captureViews[(int)face];
            view.Bind(captureScene, camera, new ViewSettings(), TextureViewHandle.Invalid,
                ReflectionProbeSystem.CubeFormat, resolution, resolution);

            // A face draws what the scene's cameras draw from.
            view.SetMeshScene(captureMeshes);
            view.BuildDrawList(m_sortScratch);

            RGHandle depth = m_graph.CreateTransient("probe.depth",
                new RGTextureDesc(m_pass.DepthFormat, resolution, resolution));
            RGHandle normal = m_graph.CreateTransient("probe.normal",
                new RGTextureDesc(RenderFormats.GNormal, resolution, resolution));
            RGHandle velocity = m_graph.CreateTransient("probe.velocity",
                new RGTextureDesc(RenderFormats.GVelocity, resolution, resolution));
            RGHandle material = m_graph.CreateTransient("probe.material",
                new RGTextureDesc(RenderFormats.GMaterial, resolution, resolution));
            RGHandle albedo = m_graph.CreateTransient("probe.albedo",
                new RGTextureDesc(RenderFormats.GAlbedo, resolution, resolution));

            RGSubresourceRange subresource = new RGSubresourceRange(0, 0, layerBase + face, 1);
            Float4x4 faceViewProj = camera.ViewProjection;

            // Lit forward, with no cluster binding, so the shading falls back to looping every
            // light rather than building a grid per face; the depth clears, there being no
            // prepass; and only the first colour slot writes, into this cube face.
            m_pass.DeclarePass(view, m_registry, m_graph, m_frameIndex,
                ProbeCapture.ViewIndexBase + face, captured, depth, true,
                ReflectionProbeSystem.CubeFormat, normal, velocity, material, albedo,
                faceViewProj, new Float2(0, 0), new Float2(0, 0), null, shadow, ibl,
                LoadOp.Clear, subresource);

            // The sky into the same face, after the forward, loading the captured depth. It
            // takes the capture's own view indices (the forward's, above): never a main view's,
            // so the capture never shares the sky's per-view slot with one, or with another
            // face; the last recorder would otherwise win the slot and the captured sky would
            // read another view's camera.
            m_sky.DeclareSky(m_graph, captured, velocity, depth, captureIbl.EnvHandle,
                captureIbl.EnvView, ReflectionProbeSystem.CubeFormat, m_pass.DepthFormat,
                Inverse(faceViewProj), faceViewProj, new Float2(0, 0), new Float2(0, 0),
                task.Center, captureIbl.Sky.BackgroundIntensity, captureIbl.SunDir,
                captureIbl.Sky.SunAngularSize, new Float3(1.0f, 0.98f, 0.92f), sunIntensity, 0,
                0, resolution, resolution, m_frameIndex, ProbeCapture.ViewIndexBase + face,
                captureIbl.Uid, 1, subresource);
        }

        // Bridge the captured faces into the prefiltered array's first level, correcting the
        // mirror, so the shading samples a SEPARATE texture and never the cube just written;
        // then convolve that level into the rougher ones.
        m_probeSystem.DeclareBlit(m_graph, captured, prefiltered, task.Slot);
        m_probeSystem.DeclarePrefilter(m_graph, prefiltered, task.Slot);
        m_probeSystem.MarkCaptured(task.Slot);
    }
}
