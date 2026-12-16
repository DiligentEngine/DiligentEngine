using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Profiling;
using Diligent.RHI;

using static Diligent.Core.Math;

namespace Diligent.Render;

/// The depth and shadow recording bodies: what each depth only pass re-emits when the graph
/// executes.
public sealed partial class RenderFrame
{
    /// The pick system's record entry: re-emits a view's opaque, masked and blended draws as
    /// pick id writers with the cropped world to clip.
    private void RecordPickIds(IRenderPassEncoder pass, Float4x4 viewProj, PickRect rect,
        object? viewContext)
    {
        if (viewContext is not RenderView view)
        {
            return;
        }

        uint viewIndex = 0;
        for (int k = 0; k < m_views.ActiveCount; k++)
        {
            if (ReferenceEquals(m_views.At(k), view))
            {
                viewIndex = (uint)k;
                break;
            }
        }

        RenderRecordContext context = RenderRecordContext.ForCamera(view, m_timeSeconds,
            m_prevTimeSeconds);
        context.Pass = pass;

        // The CROPPED camera projection.
        context.ViewProj = viewProj;
        context.ColorFormat = PickSystem.IdFormat;
        context.DepthFormat = m_pass.DepthFormat;
        context.SampleCount = 1;
        context.DepthPrepass = false;
        context.FrameIndex = m_frameIndex;
        context.ViewIndex = viewIndex;

        // Never feeds the forward.
        context.FillInstanceCache = false;
        context.NeedsMotion = false;

        m_pickResolved.Clear();

        // A view drawn from a retained mesh scene picks its batches' meshes there, not from the
        // items.
        MeshScene? meshScene = view.MeshSceneToDraw;
        ReadOnlySpan<DrawItem> items = view.DrawList;
        int i = 0;
        while (i < items.Length)
        {
            if ((meshScene != null) && MeshScene.DrawnFromMeshScene(items[i].Data))
            {
                i++;
                continue;
            }

            // Grouped by category AND renderer, the prepass rule: a run never crosses
            // renderers.
            ushort category = items[i].Data!.Category;
            ushort rendererId = items[i].Data!.RendererId;
            int j = i + 1;
            while ((j < items.Length) && (items[j].Data!.Category == category)
                && (items[j].Data!.RendererId == rendererId)
                && ((meshScene == null) || !MeshScene.DrawnFromMeshScene(items[j].Data)))
            {
                j++;
            }

            Renderer? renderer = m_registry.ById(rendererId);
            renderer?.ResolvePickIds(context, items[i..j], m_pickResolved);
            i = j;
        }

        if (meshScene != null)
        {
            foreach (Renderer renderer in m_registry.Unique)
            {
                renderer.ResolveMeshSceneDepth(context, meshScene, MeshSceneDepthPass.Pick,
                    m_pickResolved);
            }
        }

        DrawEmitState state = default;
        foreach (ResolvedDraw draw in CollectionsMarshal.AsSpan(m_pickResolved))
        {
            DrawEmitter.EmitDraw(pass, draw, ref state);
        }
    }

    /// The depth prepass: this view's OPAQUE draws, depth only from the camera, with NO bias so
    /// the depth equals the forward's exactly and the equal test accepts the redrawn fragments.
    ///
    /// Masked geometry is not prepassed, the depth only shader having no way to discard, and
    /// blended geometry writes no depth at all.
    private void RecordDepthPrepass(IRenderPassEncoder encoder, RenderView view,
        RendererRegistry registry, uint viewIndex)
    {
        // The view keys the share cache (the prepass fills it and the forward reuses it); the
        // camera's matrix and position are the forward's, or the prepass selects other levels
        // and fades from another place, and the two surfaces' depths fight.
        RenderRecordContext context = RenderRecordContext.ForCamera(view, m_timeSeconds,
            m_prevTimeSeconds);
        context.ViewProj = view.Camera.ViewProjection;
        context.DepthFormat = m_pass.DepthFormat;
        context.DepthPrepass = true;

        // The prepass runs at the view's sample count, so the early rejection matches the
        // forward exactly.
        context.SampleCount = (view.Settings.Post.MsaaSamples > 1)
            ? view.Settings.Post.MsaaSamples
            : (byte)1;
        context.FrameIndex = m_frameIndex;
        context.ViewIndex = viewIndex;

        // Build the FULL per instance data here, once, and record each group's range for the
        // forward to reuse. It needs the same previous world the forward would use, so the
        // motion condition is mirrored.
        context.FillInstanceCache = m_instanceSharing;
        context.NeedsMotion = view.Settings.Post.NeedsMotion;

        m_prepassResolved.Clear();
        MeshScene? meshScene = view.MeshSceneToDraw;
        ReadOnlySpan<DrawItem> items = view.DrawList;
        int i = 0;
        while (i < items.Length)
        {
            // Grouped by CATEGORY AND RENDERER. An opaque run can interleave renderers, meshes
            // and terrain in one scene, and handing a whole category run to the first item's
            // renderer makes it read foreign data as its own.
            ushort category = items[i].Data!.Category;
            ushort rendererId = items[i].Data!.RendererId;
            int j = i + 1;
            while ((j < items.Length) && (items[j].Data!.Category == category)
                && (items[j].Data!.RendererId == rendererId))
            {
                j++;
            }

            if (category == RenderCategories.Opaque)
            {
                Renderer? renderer = registry.ById(rendererId);
                if (renderer != null)
                {
                    // The runs of the span the retained mesh scene does not draw (all of it
                    // without one).
                    int k = i;
                    while (k < j)
                    {
                        if ((meshScene != null) && MeshScene.DrawnFromMeshScene(items[k].Data))
                        {
                            k++;
                            continue;
                        }

                        int end = k + 1;
                        while ((end < j) && ((meshScene == null)
                            || !MeshScene.DrawnFromMeshScene(items[end].Data)))
                        {
                            end++;
                        }

                        renderer.ResolveDepthOnly(context, items[k..end], m_prepassResolved);
                        k = end;
                    }
                }
            }

            i = j;
        }

        if (meshScene != null)
        {
            foreach (Renderer renderer in registry.Unique)
            {
                renderer.ResolveMeshSceneDepth(context, meshScene, MeshSceneDepthPass.Prepass,
                    m_prepassResolved);
            }
        }

        DrawEmitState state = default;
        foreach (ResolvedDraw draw in CollectionsMarshal.AsSpan(m_prepassResolved))
        {
            DrawEmitter.EmitDraw(encoder, draw, ref state);
        }
    }

    /// Re-emits a caster list as depth only draws from a light's point of view.
    ///
    /// The casters are camera independent for a local light, being that scene's whole list, or
    /// the view's own list for a cascade. A positive cull radius rejects a caster whose sphere
    /// does not meet the light's.
    ///
    /// The level view is the CAMERA whose selection the casters follow: a cascade passes its
    /// owning view, so the shadow matches what that view draws; a camera independent tile
    /// passes null, which takes each chain's coarsest level, shadows never needing to be finer
    /// than anything on screen.
    private void RecordShadowCasters(IRenderPassEncoder encoder, ReadOnlySpan<DrawItem> casters,
        RendererRegistry registry, Float4x4 lightViewProj, Float3 cullCenter = default,
        float cullRadius = 0.0f, bool frustumCull = false,
        ReadOnlySpan<Float4> cullBounds = default, RenderView? lodView = null,
        ExtractedScene? scene = null, bool clampCasters = false, MeshScene? meshScene = null,
        ReadOnlyMemory<byte> meshSceneCascades = default, byte cascadeBit = 0)
    {
        RenderRecordContext context = new RenderRecordContext();
        context.ClampShadowCasters = clampCasters;
        context.MeshSceneCascades = meshSceneCascades;
        context.CascadeBit = cascadeBit;

        // The WIND clock: the CASTERS' scene clock, else the frame's fallback. A caster sways
        // with the scene it belongs to, which need not be the one the level view came from.
        context.TimeSeconds = m_timeSeconds;
        context.PrevTimeSeconds = m_prevTimeSeconds;
        if ((scene != null) && scene.HasTime)
        {
            context.TimeSeconds = scene.TimeSeconds;
            context.PrevTimeSeconds = scene.PrevTimeSeconds;
        }

        // The level coupling only; the light's own matrices follow.
        context.View = lodView;
        if (lodView != null)
        {
            // The owning camera's matrices, for the coverage maths ALONE. The light's matrix
            // below still drives the culling and the draw itself.
            context.ViewMatrix = lodView.Camera.View;
            context.CameraPos = lodView.Camera.Position;
        }

        context.ViewProj = lightViewProj;
        context.DepthFormat = (m_shadows != null)
            ? ShadowSystem.Format : TextureFormat.Depth32Float;
        context.FrameIndex = m_frameIndex;
        context.ViewIndex = 0;

        ReadOnlySpan<DrawItem> items = casters;

        if (frustumCull)
        {
            // A cascade: reject a caster whose sphere does not meet THIS cascade's frustum.
            // The cascade's matrix already reaches back toward the light, so its frustum is the
            // right assignment volume and each caster lands in about one cascade rather than
            // being drawn into all of them.
            using (GlobalProfiler.ProfileScope("shadow.cull"))
            {
                BoundingFrustum frustum = new BoundingFrustum(lightViewProj);
                m_shadowCullScratch.Clear();

                if (cullBounds.Length == casters.Length)
                {
                    // The compact bounds stream linearly, four to a cache line, rather than
                    // chasing each item's own allocation. This is the hot path at scale.
                    for (int k = 0; k < casters.Length; k++)
                    {
                        Float4 bounds = cullBounds[k];
                        Float3 center = new Float3(bounds.X, bounds.Y, bounds.Z);

                        // Inline, with an early exit: outside ANY plane is out. The normals
                        // point outward, so a positive distance beyond the radius rejects.
                        bool inside = true;
                        for (int p = 0; p < BoundingFrustum.PlaneCount; p++)
                        {
                            if ((Dot(frustum.Planes[p].Normal, center) + frustum.Planes[p].D)
                                > bounds.W)
                            {
                                inside = false;
                                break;
                            }
                        }

                        if (inside)
                        {
                            m_shadowCullScratch.Add(casters[k]);
                        }
                    }
                }
                else
                {
                    foreach (DrawItem item in casters)
                    {
                        if (Intersects(frustum, new BoundingSphere(item.Data!.WorldCenter,
                            item.Data!.WorldRadius)))
                        {
                            m_shadowCullScratch.Add(item);
                        }
                    }
                }
            }

            items = CollectionsMarshal.AsSpan(m_shadowCullScratch);
        }
        else if (cullRadius > 0.0f)
        {
            m_shadowCullScratch.Clear();
            foreach (DrawItem item in casters)
            {
                Float3 delta = item.Data!.WorldCenter - cullCenter;
                float reach = cullRadius + item.Data!.WorldRadius;
                if (Dot(delta, delta) <= (reach * reach))
                {
                    m_shadowCullScratch.Add(item);
                }
            }

            items = CollectionsMarshal.AsSpan(m_shadowCullScratch);
        }

        // Grouped by RENDERER rather than by category: the caster list can be a view's draw
        // list, whose blended span mixes transparent meshes and sprites interleaved by depth,
        // and handing a whole category run to the first item's renderer would give one
        // renderer another's data to read as its own. A sprite's depth only resolve does
        // nothing, sprites casting no shadows.
        using (GlobalProfiler.ProfileScope("shadow.resolve"))
        {
            m_shadowResolved.Clear();
            int i = 0;
            while (i < items.Length)
            {
                ushort rendererId = items[i].Data!.RendererId;
                int j = i + 1;
                while ((j < items.Length) && (items[j].Data!.RendererId == rendererId))
                {
                    j++;
                }

                Renderer? renderer = registry.ById(rendererId);
                renderer?.ResolveDepthOnly(context, items[i..j], m_shadowResolved);

                i = j;
            }

            // The casters a retained mesh scene draws, from its batches, culled against the
            // light's frustum.
            if (meshScene != null)
            {
                foreach (Renderer renderer in registry.Unique)
                {
                    renderer.ResolveMeshSceneDepth(context, meshScene,
                        MeshSceneDepthPass.Shadow, m_shadowResolved);
                }
            }

            DrawEmitState state = default;
            foreach (ResolvedDraw draw in CollectionsMarshal.AsSpan(m_shadowResolved))
            {
                DrawEmitter.EmitDraw(encoder, draw, ref state);
            }
        }
    }

    /// The profiler's counters of the casters a view's shadows draw (set as each view adds its
    /// share: the frame keeps the last, the total), which show how many each cascade draws.
    private void CountShadowCasters(uint reaching, int view, uint cascadeCount)
    {
        if (!GlobalProfiler.Has)
        {
            return;
        }

        Profiler profiler = GlobalProfiler.Current!;
        if (!ReferenceEquals(m_shadowCountersProfiler, profiler))
        {
            m_shadowCounterIds[0] = profiler.RegisterCounter("Shadow casters",
                CounterUnit.Count);
            for (int c = 0; c < ShadowCascades.Count; c++)
            {
                m_shadowCounterIds[1 + c] = profiler.RegisterCounter(
                    $"Shadow casters cascade {c + 1}", CounterUnit.Count);
            }

            m_shadowCountersProfiler = profiler;
        }

        m_shadowCasterSums[0] += reaching;
        profiler.SetCounter(m_shadowCounterIds[0], m_shadowCasterSums[0]);
        for (uint c = 0; c < cascadeCount; c++)
        {
            m_shadowCasterSums[(int)(1 + c)] +=
                m_cascadeCasters[(view * ShadowCascades.Count) + (int)c].Count;
            profiler.SetCounter(m_shadowCounterIds[(int)(1 + c)],
                m_shadowCasterSums[(int)(1 + c)]);
        }
    }
}
