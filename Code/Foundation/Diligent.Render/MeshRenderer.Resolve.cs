using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Render;

/// MeshRenderer: resolving. The forward pass, the depth prepass, the shadows and the pick ids,
/// each turning a sorted run of items into instanced draws.
public sealed partial class MeshRenderer
{
    /// The ranges of a mesh's depth like draw (the depth prepass, shadows, or the pick), into
    /// `outRanges`: each of `subMeshes` with its slot's material (`slots[MaterialIndex]`, else
    /// `slot0`), as the forward pass draws them, so a masked material, an active effect or a
    /// material's own depth program in any slot casts and prepasses as itself. One whole range
    /// when there are no submeshes, or, outside a detail chain (`chain`: a level is its own
    /// ranges), when every range draws alike (one material, or the plain program with no material
    /// set for all). For `only`, an item of a mesh split by category (CategorySlots), its
    /// category's ranges alone.
    public static void DepthLikeRanges(RenderRecordContext context, Material? slot0,
        ReadOnlySpan<Material?> slots, ReadOnlySpan<SubMesh> subMeshes, bool chain, bool pick,
        List<DepthLikeRange> outRanges, MeshRenderData? only = null)
    {
        ArgumentNullException.ThrowIfNull(outRanges);

        bool filter = (only != null) && only.CategorySlots;
        outRanges.Clear();
        if (subMeshes.IsEmpty)
        {
            outRanges.Add(new DepthLikeRange(slot0, 0, 0, true));
            return;
        }

        foreach (SubMesh sub in subMeshes)
        {
            Material? material = ((sub.MaterialIndex >= 0) && (sub.MaterialIndex < slots.Length))
                ? slots[sub.MaterialIndex] : null;
            uint slot = (material != null) ? (uint)sub.MaterialIndex : 0;

            // An unresolved slot draws as slot zero, as the forward does.
            material ??= slot0;
            if (filter
                && (RenderCategories.MeshSlotCategory(material, only!.Fade) != only.Category))
            {
                // Another of the mesh's items draws it (in its own pass, or none).
                continue;
            }

            outRanges.Add(new DepthLikeRange(material, (uint)sub.StartIndex,
                (uint)sub.IndexCount, false, slot));
        }

        if (chain || filter || (outRanges.Count == 0))
        {
            // A level is its ranges (the buffer holds every level), as is a filtered mesh's.
            return;
        }

        // One draw of the whole mesh when every range draws alike: one material, or the plain
        // program with no material set for all (opaque slots), as most meshes' shadows are.
        DepthLikeChoice first = DepthLikeFor(context, outRanges[0].Material, pick);
        bool alike = true;
        for (int i = 1; (i < outRanges.Count) && alike; i++)
        {
            if (ReferenceEquals(outRanges[i].Material, outRanges[0].Material))
            {
                continue;
            }

            DepthLikeChoice other = DepthLikeFor(context, outRanges[i].Material, pick);
            alike = !first.MaterialSet && !other.MaterialSet && other.Config.Equals(first.Config);
        }

        if (alike)
        {
            Material? material = outRanges[0].Material;
            outRanges.Clear();
            outRanges.Add(new DepthLikeRange(material, 0, 0, true));
        }
    }

    /// The vertex stream a depth like draw's pipeline reads, set on `config` (from
    /// DepthLikeFor): a skinned mesh's full stream and its skinning; else, when the mesh has a
    /// depth stream (`depthStream`), a shadow or depth prepass draw of the built in program reads
    /// that slim stream (VertexLayoutType.DepthStream, the DEPTH_STREAM variant), since it uses
    /// only position and uv. A material's own program and the pick take the full vertex. True
    /// when the draw reads the depth stream, which the caller then binds.
    public static bool ChooseDepthLikeStream(ref PipelineConfig config, bool skinned,
        bool depthStream, bool pick)
    {
        if (skinned)
        {
            config.VertexLayout = VertexLayoutType.SkinnedMesh;
            config.ShaderFlags |= ShaderFlags.Skinned;
            return false;
        }

        // The built in shadow and prepass program reads only position (and uv for a cut-out):
        // given the mesh's slim stream, its vertex fetch is 20 bytes, not the full 52. A shadow
        // pass of a forest is bound by the triangles it pushes, so what each vertex fetches
        // counts.
        if (!depthStream || pick
            || !string.Equals(config.ShaderName, "shadow_depth", StringComparison.Ordinal))
        {
            return false;
        }

        config.VertexLayout = VertexLayoutType.DepthStream;
        config.ShaderFlags |= ShaderFlags.DepthStream;
        return true;
    }

    public override void Resolve(RenderRecordContext context, ReadOnlySpan<DrawItem> items,
        List<ResolvedDraw> outDraws)
    {
        if (!m_ready || items.IsEmpty)
        {
            return;
        }

        if (!PrepareForwardView(context, out uint viewOffset,
            out BindGroupHandle clusterBindGroup))
        {
            return;
        }

        // Blended items are runs of one, each joining only the one before it: their back to front
        // order has to dominate.
        bool allowInstancing = items[0].Data!.Category != RenderCategories.Transparent;
        m_drawMerger.Clear();

        int i = 0;
        while (i < items.Length)
        {
            MeshRenderData head = (MeshRenderData)items[i].Data!;

            // An instanced SET is one item drawn many times from its own persistent buffer,
            // handled on its own and never merged into a neighbouring run.
            if (head.MultiMesh)
            {
                if (m_meshes.GetOrUpload(head.Mesh).TryGetValue(out GpuMesh setMesh))
                {
                    if (!allowInstancing)
                    {
                        EmitMergedSoFar(outDraws);
                    }

                    ResolveMultiMesh(context, viewOffset, clusterBindGroup,
                        (MultiMeshRenderData)head, setMesh, outDraws);
                }

                i++;
                continue;
            }

            // Skinned and faded meshes batch like any other: identical instances collapse into
            // one instanced draw, and a lone one into an instanced draw of one, each instance with
            // its own bones and fade.
            bool headFaded = head.Fade > 0.0f;

            // A run draws skinned or not by its head: an item that is the other breaks it.
            bool headSkinned = !head.BoneMatrices.IsEmpty && (head.BoneCount > 0);

            // The run extends while the mesh and its materials (every slot's: the run draws with
            // its head's) match, and while it stays faded or solid as a whole: the two draw with
            // different pipelines (DITHER). A mesh with material overrides draws alone, with
            // instances of its own.
            int j = i + 1;
            if (allowInstancing && (head.OverrideCount == 0))
            {
                while (j < items.Length)
                {
                    MeshRenderData next = (MeshRenderData)items[j].Data!;
                    if (next.MultiMesh || !ReferenceEquals(next.Mesh, head.Mesh)
                        || !ReferenceEquals(next.Material, head.Material)
                        || !next.SameSubmeshMaterials(head)
                        || ((next.Fade > 0.0f) != headFaded)
                        || ((!next.BoneMatrices.IsEmpty && (next.BoneCount > 0)) != headSkinned)
                        || (next.OverrideCount > 0)

                        // A split mesh's item draws some slots only.
                        || (next.CategorySlots != head.CategorySlots))
                    {
                        break;
                    }

                    j++;
                }
            }

            uint runLength = (uint)(j - i);
            if (m_meshes.GetOrUpload(head.Mesh).TryGetValue(out GpuMesh gpuMesh))
            {
                // A run of one draws as an instanced draw of one: one path for every mesh.
                ResolveInstanced(context, viewOffset, clusterBindGroup, items, i, runLength, head,
                    gpuMesh, outDraws);
            }

            i = j;
        }

        _ = EmitMerged("forward", outDraws);
    }

    /// Re-emits this view's draws as DEPTH ONLY casters, the context's matrix being the
    /// light's. It mirrors the batching above but produces depth only draws, reusing the draw
    /// offsets ring, which is what it was sized for, and the instance table.
    public override void ResolveDepthOnly(RenderRecordContext context,
        ReadOnlySpan<DrawItem> items, List<ResolvedDraw> outDraws) =>
        ResolveDepthLike(context, items, outDraws, false);

    /// Re-emits this view's draws as PICK ID writers, the context's matrix being the cropped
    /// camera projection and its colour format the RG32Uint id target: the depth only path
    /// with the pick_ids shader, whose fragment writes each draw's entity index plus one and
    /// generation. Static, skinned, instanced and multi mesh draws all pick; a masked material
    /// keeps its cutout.
    public override void ResolvePickIds(RenderRecordContext context, ReadOnlySpan<DrawItem> items,
        List<ResolvedDraw> outDraws) =>
        ResolveDepthLike(context, items, outDraws, true);

    /// The forward's state for a camera view (its set nought group, its lights, its clustered
    /// light lists, its view block in the view ring): the view block's offset and the cluster
    /// bind group. False when it cannot be had.
    private unsafe bool PrepareForwardView(RenderRecordContext context, out uint viewOffset,
        out BindGroupHandle clusterBindGroup)
    {
        viewOffset = 0;
        clusterBindGroup = BindGroupHandle.Invalid;

        // This VIEW's set nought group, carrying its own scene's environment.
        if (!EnsureViewBindGroup(context))
        {
            return false;
        }

        uint lightCount = UploadViewLights(context, out uint lightOffset);

        // This view's clustered light lists. Without them the grid width stays nought, which
        // is what makes the shader fall back to looping every light. No lights uploaded: the
        // binned indices name none, so the lists are not bound.
        clusterBindGroup = m_dummyClusterBindGroup;
        if (context.Cluster.Valid && (lightCount > 0))
        {
            // A slot per view AND frame: two views in one frame have different buffers and must
            // not share a group, or it thrashes and frees a set still in flight.
            clusterBindGroup = EnsureClusterBindGroup(context.ViewIndex, context.FrameIndex,
                context.Cluster.Offsets, context.Cluster.LightIndices, context.Cluster.Version);
        }

        MeshViewData viewData = new MeshViewData
        {
            ViewProj = context.ViewProj,
            PrevViewProj = context.PrevViewProj,
            Jitter = context.Jitter,
            PrevJitter = context.PrevJitter,
            View = context.ViewMatrix,
            CameraPos = context.CameraPos,
            Ambient = context.Ambient,
        };

        bool iblActive = context.Ibl.Valid && context.Ibl.ShBuffer.IsValid
            && context.Ibl.PrefilterView.IsValid && context.Ibl.BrdfView.IsValid;

        // Below nought means the shading falls back to flat ambient.
        viewData.IblMaxLod = iblActive ? context.Ibl.MaxLod : -1.0f;

        // The probes are off DURING a probe capture, so a metallic surface reflects the sky
        // rather than the probe that is not built yet, which would bake it black.
        viewData.ProbeBase = context.ProbeBase;
        viewData.ProbeCount = context.ProbesEnabled ? context.ProbeCount : 0;

        viewData.LightCount = lightCount;
        viewData.LightOffset = lightOffset;

        if (context.Cascades.Valid)
        {
            for (int c = 0; c < ShadowCascades.Count; c++)
            {
                viewData.CascadeViewProj[c] = context.Cascades.ViewProjection[c];
            }

            viewData.CascadeSplitFar = new Float4(context.Cascades.SplitFar[0],
                context.Cascades.SplitFar[1], context.Cascades.SplitFar[2],
                context.Cascades.SplitFar[3]);
            viewData.CascadeTexelSize = new Float4(context.Cascades.TexelWorldSize[0],
                context.Cascades.TexelWorldSize[1], context.Cascades.TexelWorldSize[2],
                context.Cascades.TexelWorldSize[3]);
            viewData.ShadowCascadeCount = ShadowCascades.Count;
            viewData.CascadeLayerBase = context.CascadeLayerBase;

            // The caster light's own biases (its LightComponent, through DirectionalShadow): the
            // normal offset in TEXELS, scaled by the cascade's world texel size in the shader, and
            // the receiver's compare bias. Defaults: ShadowBiasDefaults.
            viewData.ShadowNormalBias = context.Cascades.NormalBias;
            viewData.ShadowDepthBias = context.Cascades.DepthBias;

            // The scene's fade width at the reach.
            viewData.ShadowFarFade = context.Cascades.FarFade;
        }

        // The vertical sign for a shadow lookup. The shadow map rasterises the same way the
        // colour target does, so a flipped target reads it one way and a negative viewport the
        // other. OUTSIDE the cascade block: a local shadow lookup uses this sign too, and local
        // shadows exist without any directional cascade, where the default would collapse every
        // lookup onto one row of the atlas.
        viewData.ShadowUvYSign = m_device.NeedsClipSpaceYFlip ? 1.0f : -1.0f;
        viewData.DebugMode = (uint)context.DebugSemantic;
        viewData.IblDiffuse = context.IblDiffuseIntensity;
        viewData.IblSpecular = context.IblSpecularIntensity;
        viewData.SceneTime = context.TimeSeconds;

        // The previous position sways at last frame's time.
        viewData.PrevSceneTime = context.PrevTimeSeconds;

        // The ring's base plus THIS view's scene's, the scenes' entries being concatenated and
        // each light's index being relative to its own scene.
        viewData.LocalShadowBase = m_localShadowBase + context.LocalShadowEntryBase;

        if (context.Cluster.Valid)
        {
            viewData.ClusterGridX = context.Cluster.GridX;
            viewData.ClusterGridY = context.Cluster.GridY;
            viewData.ClusterSliceCount = context.Cluster.SliceCount;
            viewData.ClusterTileSize = context.Cluster.TileSize;
            viewData.ClusterViewportX = context.Cluster.ViewportX;
            viewData.ClusterViewportY = context.Cluster.ViewportY;
            viewData.ClusterNear = context.Cluster.NearZ;
            viewData.ClusterFar = context.Cluster.FarZ;
            viewData.ClusterLogScale = context.Cluster.LogScale;
            viewData.ClusterLogBias = context.Cluster.LogBias;
        }

        // Every run of a pass, and every pass of a view, writes the same block: one slot for all.
        return m_viewRing.SlotFor(&viewData, (uint)Unsafe.SizeOf<MeshViewData>(), out viewOffset);
    }

    /// This view's lights into the ring, bound whole: the shader reads them from the offset
    /// stamped into the view block. A scene's lights go up ONCE a frame: this runs per renderer
    /// run in each pass of each view, and an upload per call ran the ring out, after which a view
    /// read slot nought onward, the lights of whichever scene went first.
    private unsafe uint UploadViewLights(RenderRecordContext context, out uint lightOffset)
    {
        uint lightCount = System.Math.Min((uint)context.Lights.Length, MaxLights);
        lightOffset = 0;
        if (lightCount == 0)
        {
            return 0;
        }

        if (m_lightUploads.TryGetValue(context.Lights, out LightUpload upload))
        {
            lightOffset = upload.Offset;
            return upload.Count;
        }

        DynamicUniformRange range = m_lightRing.AllocateRange(lightCount);
        if (range.Ok)
        {
            context.Lights.Span[..(int)lightCount]
                .CopyTo(new Span<GpuLight>(range.Ptr, (int)lightCount));
            lightOffset = range.SlotIndex;
        }
        else
        {
            // SetSceneLights sized the ring for every scene; a renderer driven without it
            // runs out here. The view draws unlit rather than with another scene's lights.
            if (!m_lightOverflowLogged)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"MeshRenderer: the light ring is full ({m_lightRing.SlotsPerFrame} slots a frame); {lightCount} lights dropped, the view drawn unlit");
                m_lightOverflowLogged = true;
            }

            lightCount = 0;
        }

        m_lightUploads[context.Lights] = new LightUpload
        {
            Offset = lightOffset,
            Count = lightCount,
        };

        return lightCount;
    }

    /// The shared body of the depth only and the pick id paths.
    private unsafe void ResolveDepthLike(RenderRecordContext context,
        ReadOnlySpan<DrawItem> items, List<ResolvedDraw> outDraws, bool pick)
    {
        if (!m_ready || items.IsEmpty)
        {
            return;
        }

        DynamicUniformRange shadowView = m_shadowViewRing.Allocate();
        if (!shadowView.Ok)
        {
            return;
        }

        if (pick)
        {
            // The pass level view: the cropped matrix and no group id, the draws carrying
            // their own.
            MeshPickViewData pickView = new MeshPickViewData
            {
                ViewProj = context.ViewProj,
                SceneTime = context.TimeSeconds,

                // The camera the instance fade measures from.
                Camera = context.CameraPos,
            };

            *(MeshPickViewData*)shadowView.Ptr = pickView;
        }
        else
        {
            MeshShadowViewData shadowData = new MeshShadowViewData(context.ViewProj)
            {
                SceneTime = context.TimeSeconds,
                Camera = context.CameraPos,

                // A faded set's shadow fades from the camera the pass couples to; a pass with
                // none (no view) draws every instance.
                FadeFromCamera = (context.View != null) ? 1u : 0u,
            };

            *(MeshShadowViewData*)shadowView.Ptr = shadowData;
        }

        uint shadowViewOffset = shadowView.ByteOffset;

        // Runs whose draws are the same but for their instances (items of different materials that
        // a depth like pass draws alike) are joined into one draw, placed once every run is
        // resolved.
        m_drawMerger.Clear();
        int i = 0;
        while (i < items.Length)
        {
            // OURS ONLY. The dispatcher groups runs by renderer, but a foreign item sharing a
            // category and cast to mesh data is silent nonsense, so the gate is hard.
            if (items[i].Data!.RendererId != RendererId)
            {
                i++;
                continue;
            }

            MeshRenderData head = (MeshRenderData)items[i].Data!;
            if (head.MultiMesh)
            {
                if (m_meshes.GetOrUpload(head.Mesh).TryGetValue(out GpuMesh setMesh))
                {
                    ResolveMultiMeshDepth(context, shadowViewOffset, (MultiMeshRenderData)head,
                        setMesh, outDraws, pick);
                }

                i++;
                continue;
            }

            // Skinned casters batch like static ones, a lone one as a run of one. A run draws
            // skinned or not by its head, so an item that is the other breaks it.
            bool headSkinned = !head.BoneMatrices.IsEmpty && (head.BoneCount > 0);
            int j = i + 1;
            while (j < items.Length)
            {
                MeshRenderData next = (MeshRenderData)items[j].Data!;
                if (next.MultiMesh || !ReferenceEquals(next.Mesh, head.Mesh)
                    || !ReferenceEquals(next.Material, head.Material)
                    || !next.SameSubmeshMaterials(head)
                    || ((!next.BoneMatrices.IsEmpty && (next.BoneCount > 0)) != headSkinned)

                    // A split mesh's item draws some slots only.
                    || (next.CategorySlots != head.CategorySlots))
                {
                    break;
                }

                j++;
            }

            uint runLength = (uint)(j - i);
            if (m_meshes.GetOrUpload(head.Mesh).TryGetValue(out GpuMesh gpuMesh))
            {
                ResolveDepthInstanced(context, shadowViewOffset, items, i, runLength, gpuMesh,
                    outDraws, pick);
            }

            i = j;
        }

        _ = EmitMerged("depth/shadow", outDraws);
    }

    /// The instanced path: one draw for a run sharing a mesh and material.
    private void ResolveInstanced(RenderRecordContext context, uint viewOffset,
        BindGroupHandle clusterBindGroup, ReadOnlySpan<DrawItem> items, int first, uint count,
        MeshRenderData head, GpuMesh mesh, List<ResolvedDraw> outDraws)
    {
        Material? material = head.Material ?? m_defaultMaterial;
        PipelineConfig config = ConfigFor(head, context);

        // The skin stream is per MESH; each instance's bone base rides in its offsets, which is
        // what lets one draw skin many characters. A skeleton the bone pool could not take (it
        // overflowed) draws in its bind pose, not with another skeleton's bones.
        bool skinned = !head.BoneMatrices.IsEmpty && (head.BoneCount > 0) && (head.Mesh != null)
            && head.Mesh.IsSkinned && mesh.SkinBuffer.IsValid && head.BoneSlotted;
        if (skinned)
        {
            config.VertexLayout = VertexLayoutType.SkinnedMesh;
            config.ShaderFlags |= ShaderFlags.Skinned;
        }

        if (!RunHasSlots(items, first, count))
        {
            return;
        }

        CollectionsMarshal.SetCount(m_runRecords, (int)count);
        Span<MeshDrawOffsets> records = CollectionsMarshal.AsSpan(m_runRecords);
        for (int k = 0; k < records.Length; k++)
        {
            MeshRenderData md = (MeshRenderData)items[first + k].Data!;
            bool boned = skinned && md.BoneSlotted;
            records[k] = new MeshDrawOffsets(md.InstanceSlot, boned ? md.BoneBase : 0,
                boned ? md.PrevBoneBase : 0, md.Fade);
        }

        // The camera prepass already wrote this run's records, the same objects in the same order,
        // and recorded the range, which a draw with no material row in its records REUSES. A faded
        // run is never prepassed, and a solid group of the same mesh and material must not lend it
        // its range. Keyed by the run's first item: runs of one mesh and material split by their
        // slots, skinning or fade would share a key by those.
        uint? written = null;
        if ((head.Fade <= 0.0f) && (context.View != null)
            && m_instShareCache.TryGetValue((context.View, head), out InstShare shared)
            && (shared.Count == count))
        {
            written = (uint)shared.OffsetsByteOffset;
        }

        EmitInstanced(context, viewOffset, clusterBindGroup, head, mesh, config, material, skinned,
            written, m_instanceBindGroup, outDraws);
    }

    /// The draws of an instanced run or batch of m_runRecords: its submeshes with their materials,
    /// at the level of detail the head selects, reading the instances from `instances` (the instance
    /// table's group, or another holder's). `written` is where the records are in the offsets ring
    /// when they are there already.
    private void EmitInstanced(RenderRecordContext context, uint viewOffset,
        BindGroupHandle clusterBindGroup, MeshRenderData head, GpuMesh mesh, PipelineConfig config,
        Material? material, bool skinned, uint? written, BindGroupHandle instances,
        List<ResolvedDraw> outDraws)
    {
        ResolvedDraw template = new ResolvedDraw
        {
            ViewSet = m_viewBindGroup,
            ViewOffset = viewOffset,
            ViewDynamic = true,
            DrawSet = instances,

            // Set one: the instances (whole), and each draw's own offsets (DrawOffsets).
            DrawDynamic = true,
            ClusterSet = clusterBindGroup,
            VertexBuffer0 = mesh.VertexBuffer,
            VertexOffset0 = mesh.VertexOffset,
            IndexBuffer = mesh.IndexBuffer,
            IndexFormat = mesh.IndexFormat,
            InstanceCount = (uint)m_runRecords.Count,
        };

        if (skinned)
        {
            template.VertexBuffer1 = mesh.SkinBuffer;
            template.VertexOffset1 = mesh.SkinOffset;
        }

        // A transparent draw keeps its place in the sorted order: it joins only the one before it.
        ForwardRun run = new ForwardRun
        {
            AnyOrder = head.Category != RenderCategories.Transparent,
            WrittenAt = written,
        };

        EmitForward(context, config, template, material, head, mesh, ref run, outDraws);
    }

    /// Emits the forward draws for one item: one per submesh where the mesh has its own
    /// materials or a detail chain, otherwise a single draw for the whole index range.
    ///
    /// A CHAIN ROUTES BOTH BRANCHES through the selected level's submesh table: the whole
    /// buffer path would draw every level's concatenated indices at once.
    private void EmitForward(RenderRecordContext context, PipelineConfig config,
        ResolvedDraw template, Material? fallback, MeshRenderData md, GpuMesh mesh,
        ref ForwardRun run, List<ResolvedDraw> outDraws)
    {
        bool hasChain = (md.Mesh != null) && (md.Mesh.LodCount > 1);
        if ((md.Mesh != null) && (md.Mesh.SubMeshes.Count != 0)
            && ((md.SubmeshMaterialCount > 0) || hasChain))
        {
            ReadOnlySpan<SubMesh> subMeshes = hasChain
                ? md.Mesh.SubMeshesForLod(SelectLod(context, md))
                : CollectionsMarshal.AsSpan(md.Mesh.SubMeshes);
            ReadOnlySpan<Material?> slots = md.SubmeshMaterials.Span;
            ulong stride = (mesh.IndexFormat == IndexFormat.UInt16) ? 2UL : 4UL;

            foreach (SubMesh sub in subMeshes)
            {
                bool inRange = (sub.MaterialIndex >= 0) && (sub.MaterialIndex < slots.Length);
                Material? candidate = inRange ? slots[sub.MaterialIndex] : null;
                uint slot = inRange ? (uint)sub.MaterialIndex : 0;

                // An unresolved or out of range slot falls back to the item's own material,
                // which is slot zero.
                if (candidate == null)
                {
                    candidate = md.Material;
                    slot = 0;
                }

                if (md.CategorySlots
                    && (RenderCategories.MeshSlotCategory(candidate, md.Fade) != md.Category))
                {
                    // Another of this mesh's items draws it, in its own pass.
                    continue;
                }

                EmitForwardSlot(context, config, template, fallback, md, candidate, slot,
                    mesh.IndexOffset + ((ulong)sub.StartIndex * stride), (uint)sub.IndexCount,
                    ref run, outDraws);
            }

            return;
        }

        EmitForwardSlot(context, config, template, fallback, md, fallback, 0, mesh.IndexOffset,
            mesh.IndexCount, ref run, outDraws);
    }

    /// One forward draw: `slot` is the material slot drawn, whose own instance the mesh uses
    /// when it overrides properties there. Where the material's constants are in the material table
    /// it joins m_drawMerger, the run's records after its group's, each with the material's row;
    /// an instanced set's takes the row from the slot's InstanceSet block, its records being
    /// shared. Any other draws the records as they are, with the material's own buffer.
    private void EmitForwardSlot(RenderRecordContext context, PipelineConfig config,
        ResolvedDraw template, Material? fallback, MeshRenderData md, Material? candidate,
        uint slot, ulong indexOffset, uint indexCount, ref ForwardRun run,
        List<ResolvedDraw> outDraws)
    {
        Material? use = candidate ?? fallback;
        if (use == null)
        {
            return;
        }

        BindGroupLayoutHandle set2 = m_materials.GetOrCreateLayout(use);
        PipelineLayoutHandle layout = GetOrCreatePipelineLayout(set2);
        if (!layout.IsValid)
        {
            return;
        }

        PipelineConfig own = SlotConfigFor(md, config, candidate, context);
        MaterialInstance instance = InstanceFor(md, slot, use);
        uint block = 0;
        bool table = InTable(instance);
        if (run.Set != null)
        {
            ReadOnlySpan<Material?> slots = md.SubmeshMaterials.Span;
            block = ((slot < slots.Length) && ReferenceEquals(slots[(int)slot], use))
                ? slot + 1
                : 0;

            // Only by the row the block went up with.
            table = table && (run.Set.Rows[(int)block] == instance.Table.ConstantsRow + 1);
        }

        if (table)
        {
            own.ShaderFlags |= ShaderFlags.MaterialTable;
        }

        RenderPipelineHandle pipeline = m_psoCache.GetPipeline(own, layout, context.ColorFormat);
        if (!pipeline.IsValid)
        {
            return;
        }

        ResolvedDraw draw = template;
        draw.Pso = pipeline;
        draw.IndexOffset = indexOffset;
        draw.IndexCount = indexCount;
        if (run.Set != null)
        {
            draw.DrawSet = run.Set.Group(block);
            draw.DrawOffset = run.WrittenAt!.Value;
            draw.MaterialSet = table
                ? instance.Table.Textures
                : m_materials.PrepareInstance(instance, set2);
            outDraws.Add(draw);
            return;
        }

        if (table)
        {
            draw.MaterialSet = instance.Table.Textures;
            m_drawMerger.Open().Add(draw);
            int group = run.AnyOrder ? m_drawMerger.Join() : m_drawMerger.JoinLast();
            NoteKindDraw(group, slot, true);
            uint row = instance.Table.ConstantsRow;
            foreach (MeshDrawOffsets record in CollectionsMarshal.AsSpan(m_runRecords))
            {
                m_drawMerger.Add(group, new MeshTableDrawOffsets(record, row));
            }

            return;
        }

        if (!PlaceRun(ref run))
        {
            return;
        }

        draw.DrawOffset = run.WrittenAt!.Value;
        draw.MaterialSet = m_materials.PrepareInstance(instance, set2);
        if (!run.AnyOrder)
        {
            EmitMergedSoFar(outDraws);
        }

        outDraws.Add(draw);
    }

    /// The run's records in the offsets ring as they are, written by the first draw that needs
    /// them. False when the ring is full.
    private unsafe bool PlaceRun(ref ForwardRun run)
    {
        if (run.WrittenAt.HasValue)
        {
            return true;
        }

        uint count = (uint)m_runRecords.Count;
        DynamicUniformRange offsets = m_offsetsRing.AllocateRange(count, m_offsetsAlign);
        if (!offsets.Ok)
        {
            WarnInstanceRingFull("forward", count);
            return false;
        }

        CollectionsMarshal.AsSpan(m_runRecords)
            .CopyTo(new Span<MeshDrawOffsets>(offsets.Ptr, (int)count));
        run.WrittenAt = offsets.ByteOffset;
        return true;
    }

    /// A run of items: into m_drawMerger, its instances after its group's, unless the pass feeds
    /// the forward (the camera's prepass), whose runs keep ranges of their own.
    private unsafe void ResolveDepthInstanced(RenderRecordContext context, uint shadowViewOffset,
        ReadOnlySpan<DrawItem> items, int first, uint count, GpuMesh mesh,
        List<ResolvedDraw> outDraws, bool pick)
    {
        MeshRenderData head = (MeshRenderData)items[first].Data!;

        // A skeleton the bone pool could not take (it overflowed) draws in its bind pose.
        bool skinned = !head.BoneMatrices.IsEmpty && (head.BoneCount > 0) && (head.Mesh != null)
            && head.Mesh.IsSkinned && mesh.SkinBuffer.IsValid && head.BoneSlotted;
        if (!RunHasSlots(items, first, count))
        {
            return;
        }

        // The camera's prepass FEEDS the forward, which reuses each run's draw offsets for its own
        // draws, run by run: a run binds them at a dynamic offset, which has to keep the ring's
        // alignment, so it keeps a range of its own and is not joined. A run whose materials are in
        // the material table has records of its own in the forward, with their rows, so its prepass
        // is joined as a shadow's is.
        if (context.FillInstanceCache && !DrawsFromTable(head))
        {
            DynamicUniformRange offsets = m_offsetsRing.AllocateRange(count, m_offsetsAlign);
            if (!offsets.Ok)
            {
                WarnInstanceRingFull("depth/shadow", count);
                return;
            }

            Span<MeshDrawOffsets> offsetData =
                new Span<MeshDrawOffsets>(offsets.Ptr, (int)count);
            for (int k = 0; k < (int)count; k++)
            {
                offsetData[k] = DepthOffsetsOf((MeshRenderData)items[first + k].Data!, skinned);
            }

            if (context.View != null)
            {
                m_instShareCache[(context.View, head)] = new InstShare
                {
                    OffsetsByteOffset = offsets.ByteOffset,
                    Count = count,
                };
            }

            EmitDepthInstanced(context, shadowViewOffset, head, mesh, skinned, offsets.ByteOffset,
                count, m_instanceBindGroup, pick, outDraws);
            return;
        }

        if (!OpenDepthRun(context, shadowViewOffset, head, mesh, skinned, m_instanceBindGroup,
            pick))
        {
            return;
        }

        m_depthRecords.Clear();
        for (int k = 0; k < (int)count; k++)
        {
            MeshRenderData md = (MeshRenderData)items[first + k].Data!;
            if (pick)
            {
                m_depthRecords.Add(MergedInstance.From(new MeshPickDrawOffsets(md.InstanceSlot,
                    (skinned && md.BoneSlotted) ? md.BoneBase : 0,
                    EntityTag.Generation(md.EntityId), EntityTag.Index(md.EntityId) + 1)));
            }
            else
            {
                m_depthRecords.Add(MergedInstance.From(DepthOffsetsOf(md, skinned)));
            }
        }

        MergeDepthRun();
    }

    /// Resolves a run's or a batch's depth like draws into m_depthDraws and m_depthReads; false when
    /// it has none. With its instances' records in m_depthRecords, MergeDepthRun joins it.
    private bool OpenDepthRun(RenderRecordContext context, uint shadowViewOffset,
        MeshRenderData head, GpuMesh mesh, bool skinned, BindGroupHandle instances, bool pick)
    {
        m_depthDraws.Clear();
        m_depthReads.Clear();
        EmitDepthInstanced(context, shadowViewOffset, head, mesh, skinned, 0, 0, instances, pick,
            m_depthDraws, pick ? null : m_depthReads);
        return m_depthDraws.Count > 0;
    }

    /// Puts the run's draws and records into m_drawMerger: the draws that read the material table
    /// each with records of its own, which carry its material, the rest over one set of them. Their
    /// groups are noted in a mesh scene's pass (NoteKindDraw).
    private void MergeDepthRun()
    {
        bool ReadsTable(int draw) => (draw < m_depthReads.Count) && m_depthReads[draw].Table;

        List<ResolvedDraw> shared = m_drawMerger.Open();
        for (int i = 0; i < m_depthDraws.Count; i++)
        {
            if (!ReadsTable(i))
            {
                shared.Add(m_depthDraws[i]);
            }
        }

        int group = m_drawMerger.Join();
        if (group >= 0)
        {
            NoteKindDraw(group, 0, false);
            foreach (MergedInstance record in m_depthRecords)
            {
                m_drawMerger.Add(group, record);
            }
        }

        for (int i = 0; i < m_depthDraws.Count; i++)
        {
            if (!ReadsTable(i))
            {
                continue;
            }

            m_drawMerger.Open().Add(m_depthDraws[i]);
            group = m_drawMerger.Join();
            DepthTableRead read = m_depthReads[i];
            NoteKindDraw(group, read.Slot, true);
            foreach (MergedInstance record in m_depthRecords)
            {
                m_drawMerger.Add(group,
                    new MeshDepthTableDrawOffsets(record, read.Cutoff, read.Row));
            }
        }
    }

    /// An item's record in the depth prepass and the shadows.
    private static MeshDrawOffsets DepthOffsetsOf(MeshRenderData md, bool skinned)
    {
        bool bones = skinned && md.BoneSlotted;
        return new MeshDrawOffsets(md.InstanceSlot, bones ? md.BoneBase : 0,
            bones ? md.PrevBoneBase : 0, 0.0f);
    }

    /// Places m_drawMerger's groups in the offsets ring and appends the joined draws; answers how
    /// many groups were placed.
    private unsafe uint EmitMerged(string label, List<ResolvedDraw> outDraws)
    {
        uint placed = 0;
        for (int g = 0; g < m_drawMerger.GroupCount; g++)
        {
            uint count = m_drawMerger.CountOf(g);
            DynamicUniformRange offsets = m_offsetsRing.AllocateRange(count, m_offsetsAlign);
            if (!offsets.Ok)
            {
                WarnInstanceRingFull(label, count);
                continue;
            }

            m_drawMerger.Place(g, offsets.Ptr, offsets.ByteOffset);
            placed++;
        }

        _ = m_drawMerger.Emit(outDraws);
        return placed;
    }

    /// Appends the forward draws merged until now and starts over: before a draw that joins none,
    /// where the order is seen (transparent).
    private void EmitMergedSoFar(List<ResolvedDraw> outDraws)
    {
        if (m_drawMerger.GroupCount > 0)
        {
            _ = EmitMerged("forward", outDraws);
            m_drawMerger.Clear();
        }
    }

    /// The depth like pass's draws of an instanced run or batch (depth prepass, shadows, pick),
    /// once its draw offsets are written at `offsetsByteOffset`. With `reads`, which takes an entry a
    /// draw, a draw reads its material from the material table where it can.
    private void EmitDepthInstanced(RenderRecordContext context, uint shadowViewOffset,
        MeshRenderData head, GpuMesh mesh, bool skinned, ulong offsetsByteOffset, uint count,
        BindGroupHandle instances, bool pick, List<ResolvedDraw> outDraws,
        List<DepthTableRead>? reads = null)
    {
        ResolvedDraw draw = new ResolvedDraw
        {
            ViewSet = m_shadowViewBindGroup,
            ViewOffset = shadowViewOffset,
            ViewDynamic = true,
            DrawSet = instances,

            // Set one: the instances (whole), and this run's draw (or pick) offsets
            // (DrawOffsets).
            DrawDynamic = true,
            DrawOffset = (uint)offsetsByteOffset,
            VertexBuffer0 = mesh.VertexBuffer,
            VertexOffset0 = mesh.VertexOffset,
            IndexBuffer = mesh.IndexBuffer,
            IndexOffset = mesh.IndexOffset,
            IndexFormat = mesh.IndexFormat,
            IndexCount = mesh.IndexCount,
            InstanceCount = count,
        };

        if (skinned)
        {
            draw.VertexBuffer1 = mesh.SkinBuffer;
            draw.VertexOffset1 = mesh.SkinOffset;
        }

        EmitDepthRanges(context, draw, head, mesh, pick, skinned, outDraws, reads);
    }

    /// The submeshes a depth like draw of `md` resolves per slot: the view's level of a detail
    /// chain, every submesh when it has per submesh materials, else none (its one material covers
    /// it).
    private ReadOnlySpan<SubMesh> DepthLikeSubMeshes(RenderRecordContext context,
        MeshRenderData md, bool chain)
    {
        if (md.Mesh == null)
        {
            return default;
        }

        if (chain)
        {
            return md.Mesh.SubMeshesForLod(SelectLod(context, md));
        }

        if (md.SubmeshMaterialCount == 0)
        {
            // One material covers the mesh.
            return default;
        }

        return CollectionsMarshal.AsSpan(md.Mesh.SubMeshes);
    }

    /// The depth like pipeline and material set (set two) of a draw of `material` onto `draw`;
    /// false when no pipeline is had. With `depthStream` (the mesh has one), a shadow or depth
    /// prepass draw of the built in program reads it, and `usesDepthStream` says so: the caller
    /// binds the stream. With `wantsTable`, a material in the material table is read there where its
    /// program does, and `read` says what the records carry.
    private bool DepthLikeDraw(RenderRecordContext context, Material? material, bool pick,
        bool skinned, bool depthStream, bool wantsTable, ref ResolvedDraw draw,
        out bool usesDepthStream, out DepthTableRead read)
    {
        read = default;
        draw.AlphaThreshold = -1.0f;
        DepthLikeChoice choice = DepthLikeFor(context, material, pick);
        PipelineConfig config = choice.Config;
        usesDepthStream = ChooseDepthLikeStream(ref config, skinned, depthStream, pick);
        PipelineLayoutHandle plain = m_shadowPipelineLayoutInstanced;
        PipelineLayoutHandle layout = plain;
        BindGroupHandle materialSet = BindGroupHandle.Invalid;
        if (choice.MaterialSet && (material != null))
        {
            bool builtIn = string.Equals(config.ShaderName, "shadow_depth",
                    StringComparison.Ordinal)
                || string.Equals(config.ShaderName, "pick_ids", StringComparison.Ordinal);
            bool cutOut = config.ShaderFlags.HasFlag(ShaderFlags.AlphaTest);
            MaterialInstance instance = InstanceFor(material);
            if (wantsTable && InTable(instance) && instance.Table.Depth)
            {
                // Its effects and constants are the table's, and a cut-out's threshold is in the
                // records: the set is its textures, which the built-in program samples for a
                // cut-out alone.
                read = new DepthTableRead
                {
                    Table = true,
                    Cutoff = instance.Table.Cutoff,
                    Row = instance.Table.ConstantsRow,
                };
                config.ShaderFlags |= ShaderFlags.MaterialTable;
                if (!builtIn || cutOut)
                {
                    layout = GetOrCreateShadowMaskedLayout(
                        m_materials.GetOrCreateLayout(material));
                    materialSet = instance.Table.Textures;
                }
            }
            else
            {
                BindGroupLayoutHandle set2 = m_materials.GetOrCreateLayout(material);
                layout = GetOrCreateShadowMaskedLayout(set2);
                materialSet = m_materials.PrepareInstance(instance, set2);

                // A built in program cuts out at the material's own threshold, as its forward draw
                // does; a material's own program reads its cutoff itself.
                if (cutOut && builtIn)
                {
                    draw.AlphaThreshold = CutoutThreshold(instance);
                }
            }

            if (!layout.IsValid)
            {
                read = default;
                draw.AlphaThreshold = -1.0f;

                // No layout over the material's set: the built-in program, without it.
                layout = plain;
                materialSet = BindGroupHandle.Invalid;
                config = pick ? PickConfigFor(context, false) : ShadowConfigFor(context, false);

                // Still the material's faces.
                config.CullMode = material.Pipeline.CullMode;
                usesDepthStream = ChooseDepthLikeStream(ref config, skinned, depthStream, pick);
            }
        }

        RenderPipelineHandle pipeline = m_psoCache.GetPipeline(config, layout,
            pick ? context.ColorFormat : TextureFormat.Undefined);
        if (!pipeline.IsValid)
        {
            return false;
        }

        draw.Pso = pipeline;

        // Set two: the material (a cut-out, wind, or its own program).
        draw.MaterialSet = materialSet;
        return true;
    }

    /// Appends `template` once per range, each with its range's pipeline, material set and
    /// indices.
    private void EmitDepthLike(RenderRecordContext context, ResolvedDraw template, GpuMesh mesh,
        List<DepthLikeRange> ranges, bool pick, bool skinned, List<ResolvedDraw> outDraws,
        List<DepthTableRead>? reads)
    {
        ulong stride = (mesh.IndexFormat == IndexFormat.UInt16) ? 2UL : 4UL;
        bool depthStream = mesh.DepthBuffer.IsValid;
        foreach (DepthLikeRange range in ranges)
        {
            ResolvedDraw draw = template;
            if (!DepthLikeDraw(context, range.Material, pick, skinned, depthStream,
                reads != null, ref draw, out bool usesDepthStream, out DepthTableRead read))
            {
                continue;
            }

            if (usesDepthStream)
            {
                draw.VertexBuffer0 = mesh.DepthBuffer;
                draw.VertexOffset0 = mesh.DepthOffset;
            }

            if (!range.Whole)
            {
                draw.IndexOffset = mesh.IndexOffset + ((ulong)range.StartIndex * stride);
                draw.IndexCount = range.IndexCount;
            }

            outDraws.Add(draw);
            read.Slot = range.Slot;
            reads?.Add(read);
        }
    }

    /// Each submesh of `md` with its own slot's material, as the forward draws it (a masked slot
    /// cuts its holes in the prepass and the shadows), in the view's level for a detail chain.
    private void EmitDepthRanges(RenderRecordContext context, ResolvedDraw template,
        MeshRenderData md, GpuMesh mesh, bool pick, bool skinned, List<ResolvedDraw> outDraws,
        List<DepthTableRead>? reads = null)
    {
        bool chain = (md.Mesh != null) && (md.Mesh.LodCount > 1);
        DepthLikeRanges(context, md.Material, md.SubmeshMaterials.Span,
            DepthLikeSubMeshes(context, md, chain), chain, pick, m_depthRanges, md);
        EmitDepthLike(context, template, mesh, m_depthRanges, pick, skinned, outDraws, reads);
    }

    /// The forward draw for an instanced set: this set's own persistent instances and the
    /// shared ramp, one instanced draw per submesh material. NO fill loop, the buffer already
    /// holding what it needs, and the shader path identical to the ordinary instanced one.
    private void ResolveMultiMesh(RenderRecordContext context, uint viewOffset,
        BindGroupHandle clusterBindGroup, MultiMeshRenderData multiMesh, GpuMesh mesh,
        List<ResolvedDraw> outDraws)
    {
        if (!m_multiMeshSets.TryGetValue(multiMesh.Key, out MultiMeshSet? set))
        {
            return;
        }

        if (!set.Group(0).IsValid || (set.Count == 0))
        {
            return;
        }

        // A skinned crowd takes its per instance bone bases from the set's own offsets buffer;
        // a static one takes the shared ramp. A skinned set whose skin data is missing falls
        // back to the static form rather than drawing nothing.
        bool skinned = set.Skinned && set.OffsetsBuffer.IsValid && mesh.SkinBuffer.IsValid;
        if (!skinned && !m_rampBuffer.IsValid)
        {
            return;
        }

        Material? material = multiMesh.Material ?? m_defaultMaterial;
        PipelineConfig config = ConfigFor(multiMesh, context);
        if (skinned)
        {
            config.VertexLayout = VertexLayoutType.SkinnedMesh;
            config.ShaderFlags |= ShaderFlags.Skinned;
        }

        // Set one (its group is the material slot's, EmitForwardSlot): this set's persistent
        // instances, and its draw offsets: its own this frame when skinned, the shared ramp's forward part when not. By what the groups bind, not by
        // `skinned`: a skinned set whose mesh lost its skin stream still binds its own offsets.
        bool ownOffsets = set.OffsetsBuffer.IsValid && (set.GroupsOffsets == set.OffsetsBuffer);
        ResolvedDraw template = new ResolvedDraw
        {
            ViewSet = m_viewBindGroup,
            ViewOffset = viewOffset,
            ViewDynamic = true,
            DrawDynamic = true,
            DrawOffset = ownOffsets ? set.OffsetsByteOffset : 0,
            ClusterSet = clusterBindGroup,
            VertexBuffer0 = mesh.VertexBuffer,
            VertexOffset0 = mesh.VertexOffset,
            IndexBuffer = mesh.IndexBuffer,
            IndexFormat = mesh.IndexFormat,
            InstanceCount = set.Count,
        };

        if (skinned)
        {
            template.VertexBuffer1 = mesh.SkinBuffer;
            template.VertexOffset1 = mesh.SkinOffset;
        }

        // The set's own records, where they are.
        ForwardRun run = new ForwardRun { Set = set, WrittenAt = template.DrawOffset };
        EmitForward(context, config, template, material, multiMesh, mesh, ref run, outDraws);
    }

    /// The depth only draw for an instanced caster, in the camera prepass and in every cascade:
    /// the same persistent buffer and ramp, under the shadow layout.
    private void ResolveMultiMeshDepth(RenderRecordContext context, uint shadowViewOffset,
        MultiMeshRenderData multiMesh, GpuMesh mesh, List<ResolvedDraw> outDraws, bool pick)
    {
        if (!m_multiMeshSets.TryGetValue(multiMesh.Key, out MultiMeshSet? set))
        {
            return;
        }

        if (!set.Group(0).IsValid || (set.Count == 0))
        {
            return;
        }

        bool skinned = set.Skinned && set.OffsetsBuffer.IsValid && mesh.SkinBuffer.IsValid;
        if (!skinned && !m_rampBuffer.IsValid)
        {
            return;
        }

        // Set one: this set's instances, and its draw offsets in the pass's layout: the pick part
        // follows the forward part, a part's entries on (its own this frame when skinned, the
        // shared ramp when not, by what the groups bind, as in the forward).
        bool ownOffsets = set.OffsetsBuffer.IsValid && (set.GroupsOffsets == set.OffsetsBuffer);
        uint part = (ownOffsets ? set.OffsetsCapacity : m_rampCapacity)
            * (uint)Unsafe.SizeOf<MeshDrawOffsets>();

        // The set's fade and its one pick id ride its InstanceSet (EnsureMultiMeshSet).
        ResolvedDraw draw = new ResolvedDraw
        {
            ViewSet = m_shadowViewBindGroup,
            ViewOffset = shadowViewOffset,
            ViewDynamic = true,
            DrawSet = set.Group(0),
            DrawDynamic = true,
            DrawOffset = (ownOffsets ? set.OffsetsByteOffset : 0) + (pick ? part : 0),
            VertexBuffer0 = mesh.VertexBuffer,
            VertexOffset0 = mesh.VertexOffset,
            IndexBuffer = mesh.IndexBuffer,
            IndexOffset = mesh.IndexOffset,
            IndexFormat = mesh.IndexFormat,
            IndexCount = mesh.IndexCount,
            InstanceCount = set.Count,
        };

        if (skinned)
        {
            draw.VertexBuffer1 = mesh.SkinBuffer;
            draw.VertexOffset1 = mesh.SkinOffset;
        }

        EmitDepthRanges(context, draw, multiMesh, mesh, pick, skinned, outDraws);
    }

    /// An instanced run or batch as its forward draws are emitted, its records in m_runRecords.
    private struct ForwardRun
    {
        /// Its draws may join any others' (m_drawMerger), else only the ones just before them.
        public bool AnyOrder;

        /// The instanced set whose records they are; null for a run or a batch.
        public MultiMeshSet? Set;

        /// Where its records are in the buffer its draws bind, once they are there: the prepass's
        /// range, a set's own, or written by the first draw that binds its material's own buffer.
        public uint? WrittenAt;
    }

    /// What a depth or shadow draw reads of its material from the material table (`Table` false: it
    /// binds the material's own set, or none): the lanes its instances' records carry.
    private struct DepthTableRead
    {
        public bool Table;
        public float Cutoff;
        public uint Row;

        /// The material's, in its mesh.
        public uint Slot;
    }

    /// One range of a mesh's depth like draw: its material and its indices (`Whole`: the mesh's
    /// whole index range).
    public struct DepthLikeRange
    {
        public Material? Material;
        public uint StartIndex;
        public uint IndexCount;
        public bool Whole;

        /// The slot the material is of.
        public uint Slot;

        public DepthLikeRange(Material? material, uint startIndex, uint indexCount, bool whole,
            uint slot = 0)
        {
            Material = material;
            StartIndex = startIndex;
            IndexCount = indexCount;
            Whole = whole;
            Slot = slot;
        }
    }
}
