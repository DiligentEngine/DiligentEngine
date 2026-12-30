using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.RHI;
using Diligent.Render;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Sprites;
using Diligent.Sprites.Resource;
using Diligent.Textures.Resource;
using static Diligent.Core.Hashing;
using static Diligent.Core.Math;

namespace Diligent.Engine.Render;

/// Reading a scene's render components into the snapshot the renderer consumes.
///
/// THE one way seam: this layer knows about both the scene and the renderer, and the renderer
/// knows about neither. Everything here runs AFTER the scene's transforms are current.
public static class RenderExtract
{
    /// Below this many meshes the parallel path costs more than it saves. The win is at
    /// thousands of renderables, so the threshold is set conservatively.
    public const uint ParallelExtractThreshold = 256;

    /// How far a ray looks for what stands between a point and a directional light (the sun or
    /// the moon): past any level, so only what is really overhead shades it.
    private const float DirectionalOcclusionReach = 1000.0f;

    /// A ray toward a local light stops this short of it, so the lamp's own glass or holder,
    /// when it has a collider, does not count as standing in its way.
    private const float LightClearance = 0.05f;

    /// The first unrenderable target is logged.
    private static bool s_unrenderableTargetLogged;

    /// Packs an entity into the opaque id the renderer carries for picking. Opaque to the
    /// renderer, which never takes it apart.
    ///
    /// The one layout the pick readback decodes.
    public static ulong PackEntity(EntityHandle entity) =>
        EntityTag.Pack(entity.Index, entity.Generation);

    /// The key of what the renderer keeps across frames for one entity (an instanced set's
    /// buffer, a reflection probe's cube): the scene's serial with the entity. Scenes drawn in
    /// one frame (two editor pages, a page and its play) reuse entity handles, and a key of the
    /// entity alone gave their entities one buffer or one cube.
    public static ulong PersistentKey(Scene scene, EntityHandle entity)
    {
        ArgumentNullException.ThrowIfNull(scene);

        Span<ulong> identity = [scene.Serial, PackEntity(entity)];
        return HashBytes(MemoryMarshal.AsBytes(identity));
    }

    /// A multi material mesh's items: `data` for its first slot's category and, when its other
    /// slots draw in other categories (a pane's glass beside its frame), a copy for each from
    /// `copy` (null: none made), each marked to draw only its own category's submeshes. Returns
    /// how many copies it made.
    public static uint SplitMeshByCategory(MeshRenderData data, Func<MeshRenderData?> copy)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(copy);

        ReadOnlySpan<Material?> submesh = data.SubmeshMaterials.Span;
        if (submesh.IsEmpty)
        {
            return 0;
        }

        Span<ushort> others = stackalloc ushort[4];
        uint count = 0;
        for (int i = 0; i < submesh.Length; i++)
        {
            ushort category = RenderCategories.MeshSlotCategory(submesh[i], data.Fade);
            bool seen = category == data.Category;
            for (uint k = 0; (k < count) && !seen; k++)
            {
                seen = others[(int)k] == category;
            }

            if (!seen && (count < 4))
            {
                others[(int)count++] = category;
            }
        }

        if (count == 0)
        {
            return 0;
        }

        data.CategorySlots = true;
        uint made = 0;
        for (uint k = 0; k < count; k++)
        {
            MeshRenderData? other = copy();
            if (other != null)
            {
                other.CopyFrom(data);
                other.Category = others[(int)k];
                made++;
            }
        }

        return made;
    }

    /// The world space bounding sphere radius of a local box under a transform.
    ///
    /// The diagonal half extent scaled by the LARGEST axis scale, read off the basis rows
    /// under the row vector convention. Conservative, and cheap enough to do per renderable.
    public static float WorldBoundsRadius(AABB local, Float4x4 world)
    {
        float sx = Length(new Float3(world.M[0][0], world.M[0][1], world.M[0][2]));
        float sy = Length(new Float3(world.M[1][0], world.M[1][1], world.M[1][2]));
        float sz = Length(new Float3(world.M[2][0], world.M[2][1], world.M[2][2]));
        return Length(local.Extents()) * Max(sx, Max(sy, sz));
    }

    /// Fills one mesh record from a component.
    ///
    /// A pure read of transforms already computed and of borrowed arrays, which is what
    /// makes it safe to run across components at once once the transforms are current.
    public static void FillMeshRenderData(Scene scene, ref MeshComponent component,
        EntityHandle entity, MeshRenderData data)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(data);

        // The raw cache is refreshed from the proxies EVERY frame: a few reference loads, and a
        // late cook or a hot reload heals live rather than pinning whatever was null at
        // resolve time.
        //
        // BORROWED. Material is not held here, and the render data beside it already borrows the
        // primary material the same way, so this follows the same rule rather than introducing a
        // second. It IS a weaker guarantee than a strong reference per entry, which would keep
        // each material alive from extract until the snapshot is recorded; this relies on the
        // material system outliving the frame. Whoever makes materials individually releasable
        // has to revisit it.
        Material?[] cache = RefreshMaterialCache(ref component);
        Material? primary = (cache.Length == 0) ? null : cache[0];

        data.World = scene.GetWorldMatrix(entity);

        // GPU skinning: the palette of whatever poses the mesh now, borrowed for the frame; none
        // (an animator that went, or never was) draws the mesh static.
        bool skinned = scene.FindSkinningPalette(entity, out SkinningPalette palette);
        StaticMesh? mesh = component.Mesh.Get;
        AABB localBounds = (mesh != null)
            ? mesh.Bounds
            : new AABB(new Float3(0, 0, 0), new Float3(0, 0, 0));

        // A pose reaching past the bind pose (an arm raised, a walk off the root) culls as posed.
        if (skinned && (mesh != null) && !palette.Current.IsEmpty
            && mesh.PosedBounds(palette.Current.Span, out AABB posed))
        {
            localBounds = posed;
        }

        data.WorldCenter = TransformPoint(localBounds.Center(), data.World);
        data.WorldRadius = WorldBoundsRadius(localBounds, data.World);
        data.WorldBounds = TransformAABB(localBounds, data.World);

        // Authored sRGB to linear render data.
        data.Color = ToLinear(component.Color);
        data.Mesh = mesh;
        data.Material = primary;
        data.EntityId = PackEntity(entity);
        data.Scene = scene.Serial;
        data.Fade = Clamp(component.Fade, 0.0f, 1.0f);
        data.CastShadows = component.CastShadows;

        // A faded opaque mesh leaves the depth prepass, whose depth would hide what the dither
        // lets through.
        data.Category = RenderCategories.MeshSlotCategory(primary, data.Fade);
        data.BoneMatrices = skinned ? palette.Current : default;

        // Empty reuses the current pose: no motion. A scene that is not simulating (the editor's
        // pause, a debugger break) runs no animation, so the pose holds still, but the animator's
        // last two poses stay a step apart: drawn as motion, TAA dropped its history on every
        // skinned character every frame and they shimmered.
        data.PreviousBoneMatrices = (skinned && scene.SimulationEnabled)
            ? palette.Previous
            : default;

        // Per view level selection happens in the renderer: ONE snapshot, many views.
        data.LodBias = component.LodBias;
        data.ForceLod = component.ForceLod;

        // Submesh routing ONLY when the mesh is genuinely multi material. A single entry is
        // the whole mesh path, where slot zero is the material above, and taking it keeps the
        // batching intact.
        data.SubmeshMaterials = (cache.Length > 1) ? cache : default;

        // The batch key keeps opaque draws contiguous by mesh and materials, every slot's, and
        // skinned ones beside each other. The renderer id keeps its default, because the mesh
        // renderer registers first.
        data.SortBatchKey = SortKeys.BatchKey(mesh, primary, data.SubmeshMaterials)
            ^ (!data.BoneMatrices.IsEmpty ? 1u : 0u);
        data.CategorySlots = false;

        // Borrowed for the frame, like the material cache.
        data.Overrides = RefreshOverrideView(ref component);
        data.OverrideVersion = component.MaterialOverrideVersion;
    }

    /// The component's material cache, refreshed from its references and handed back as the array
    /// the render data borrows. Remade only when the slot count changes, so a frame costs the
    /// reference loads alone.
    ///
    /// The Beef kept the cache as a list and handed the renderer its `Ptr`; a `ReadOnlyMemory`
    /// needs an array, so the cache IS the array.
    public static Material?[] RefreshMaterialCache(ref MeshComponent component)
    {
        int count = component.Materials?.Count ?? 0;
        if ((component.MaterialCache == null) || (component.MaterialCache.Length != count))
        {
            component.MaterialCache = new Material?[count];
        }

        for (int i = 0; i < count; i++)
        {
            component.MaterialCache[i] = component.Materials![i].Get;
        }

        return component.MaterialCache;
    }

    /// The same for an instanced set's cache.
    public static Material?[] RefreshMaterialCache(ref InstancedMeshComponent component)
    {
        int count = component.Materials?.Count ?? 0;
        if ((component.MaterialCache == null) || (component.MaterialCache.Length != count))
        {
            component.MaterialCache = new Material?[count];
        }

        for (int i = 0; i < count; i++)
        {
            component.MaterialCache[i] = component.Materials![i].Get;
        }

        return component.MaterialCache;
    }

    /// The component's material property overrides as the array the render data and the mesh
    /// scene borrow, rebuilt only when the override version moves (every mutator bumps it).
    public static ReadOnlyMemory<MaterialPropertyOverride> RefreshOverrideView(
        ref MeshComponent component)
    {
        List<MaterialPropertyOverride>? overrides = component.MaterialOverrides;
        if ((overrides == null) || (overrides.Count == 0))
        {
            return default;
        }

        if ((component.OverrideView == null)
            || (component.OverrideViewVersion != component.MaterialOverrideVersion)
            || (component.OverrideView.Length != overrides.Count))
        {
            component.OverrideView = [.. overrides];
            component.OverrideViewVersion = component.MaterialOverrideVersion;
        }

        return component.OverrideView;
    }

    // ---- scene extractors ------------------------------------------------------------------

    /// Fills the snapshot with one record per VISIBLE mesh, serially.
    ///
    /// Assumes the transforms are current, and that the snapshot was reset beforehand.
    public static void ExtractSceneInto(Scene scene, ExtractedScene outScene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outScene);

        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        if (meshes == null)
        {
            return;
        }

        meshes.ForEachUnmarked((ref MeshComponent component, EntityHandle entity) =>
        {
            // An entity that is not effectively active renders nothing.
            if (!scene.IsEffectivelyActive(entity) || !component.Visible
                || (component.Mesh.Get == null))
            {
                return;
            }

            MeshRenderData data = outScene.Add<MeshRenderData>();
            FillMeshRenderData(scene, ref component, entity, data);
            _ = SplitMeshByCategory(data, () => outScene.Add<MeshRenderData>());
        });
    }

    /// The same, spread across the job system when there is one and the scene is big enough.
    ///
    /// Each worker fills its OWN item list, so nothing contends, and a single threaded merge
    /// gathers them afterwards. Falls back to the serial path through slot zero when there is no
    /// job system or too little to gain.
    ///
    /// The snapshot is reset here; the context's slots accumulate across the frame, which
    /// is why the caller begins it once per frame rather than per extract.
    ///
    /// The Beef made each item IN the worker's arena (`new:arena MeshRenderData()`). The port's
    /// arena has no typed half, because C# cannot place an object anywhere but the managed heap,
    /// so an item is an ordinary object and the slot's list is what holds it until the merge.
    public static void ExtractSceneInto(Scene scene, ExtractedScene outScene,
        RenderContext context)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outScene);
        ArgumentNullException.ThrowIfNull(context);

        outScene.Reset();

        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        if (meshes == null)
        {
            return;
        }

        uint count = meshes.Count;
        if (count == 0)
        {
            return;
        }

        context.ResetItems();

        if (GlobalJobSystem.Has && (count >= ParallelExtractThreshold))
        {
            JobSystem jobs = GlobalJobSystem.Current!;
            jobs.ParallelFor((int)count, i =>
            {
                // The fill REFRESHES the component's per frame material cache, so this writes.
                // Safe here because each component is touched by exactly one job.
                Span<MeshComponent> components = meshes.DenseUnmarked;
                ReadOnlySpan<EntityHandle> owners = meshes.Owners;
                ref MeshComponent component = ref components[i];
                if (!scene.IsEffectivelyActive(owners[i]) || !component.Visible
                    || (component.Mesh.Get == null))
                {
                    return;
                }

                uint slot = (uint)jobs.CurrentSlot;
                List<RenderData?> items = context.Items(slot);
                MeshRenderData data = new MeshRenderData();
                FillMeshRenderData(scene, ref component, owners[i], data);
                items.Add(data);
                _ = SplitMeshByCategory(data, () =>
                {
                    MeshRenderData other = new MeshRenderData();
                    items.Add(other);
                    return other;
                });
            });
        }
        else
        {
            List<RenderData?> items = context.Items(0);
            for (int i = 0; i < (int)count; i++)
            {
                Span<MeshComponent> components = meshes.DenseUnmarked;
                ReadOnlySpan<EntityHandle> owners = meshes.Owners;
                ref MeshComponent component = ref components[i];
                if (!scene.IsEffectivelyActive(owners[i]) || !component.Visible
                    || (component.Mesh.Get == null))
                {
                    continue;
                }

                MeshRenderData data = new MeshRenderData();
                FillMeshRenderData(scene, ref component, owners[i], data);
                items.Add(data);
                _ = SplitMeshByCategory(data, () =>
                {
                    MeshRenderData other = new MeshRenderData();
                    items.Add(other);
                    return other;
                });
            }
        }

        context.MergeInto(outScene);
    }

    /// For a scene whose plain meshes a retained mesh scene draws (MeshSceneFeeder): fills the
    /// snapshot with the items of `entities`' meshes that the mesh scene does not draw
    /// (MeshScene.DrawnFromMeshScene: a mesh's blended slots), made as ExtractSceneInto makes
    /// them, the hidden and inactive skipped. Does not reset the snapshot.
    public static void ExtractMeshItemsInto(Scene scene, ReadOnlySpan<EntityHandle> entities,
        ExtractedScene outScene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outScene);

        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        if (meshes == null)
        {
            return;
        }

        // Scratch items: a mesh and its copies per category, at most one per category.
        MeshRenderData fresh = new MeshRenderData();
        List<MeshRenderData> made = [];
        for (int i = 0; i < 5; i++)
        {
            made.Add(new MeshRenderData());
        }

        foreach (EntityHandle entity in entities)
        {
            if (!scene.IsValid(entity))
            {
                continue;
            }

            ref MeshComponent component = ref meshes.EditUnmarked(entity);
            if (Unsafe.IsNullRef(ref component) || !scene.IsEffectivelyActive(entity)
                || !component.Visible || (component.Mesh.Get == null))
            {
                continue;
            }

            // The mesh's items as extraction splits them, kept only where the mesh scene does
            // not draw. What a new item starts with, for the fields the fill leaves.
            made[0].CopyFrom(fresh);
            FillMeshRenderData(scene, ref component, entity, made[0]);
            int count = 1;
            _ = SplitMeshByCategory(made[0], () => (count < made.Count) ? made[count++] : null);
            for (int i = 0; i < count; i++)
            {
                if (MeshScene.DrawnFromMeshScene(made[i]))
                {
                    continue;
                }

                outScene.Add<MeshRenderData>().CopyFrom(made[i]);
            }
        }
    }

    /// Fills the snapshot with ONE record per visible instanced set: the set, not its
    /// instances.
    ///
    /// Per frame cost is constant in the instance count, because the renderer holds the
    /// transforms in a persistent buffer keyed by the entity and the whole set culls against
    /// one merged bounds.
    public static void ExtractInstancedMeshesInto(Scene scene, ExtractedScene outScene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outScene);

        InstancedMeshComponentManager? sets = scene.GetSystem<InstancedMeshComponentManager>();
        if (sets == null)
        {
            return;
        }

        // This frame's members: each active instance member's world transform and clip, on the
        // instanced mesh it names (drawn after that mesh's authored instances).
        sets.ForEachUnmarked((ref InstancedMeshComponent component, EntityHandle entity) =>
        {
            component.MemberWorld?.Clear();
            component.MemberClips?.Clear();
            component.MemberTints?.Clear();
        });

        InstanceMemberComponentManager? members =
            scene.GetSystem<InstanceMemberComponentManager>();
        if (members != null)
        {
            members.ForEach((in InstanceMemberComponent member, EntityHandle entity) =>
            {
                if (!scene.IsEffectivelyActive(entity)
                    || (member.InstancedMesh.Id == Guid.Empty))
                {
                    return;
                }

                EntityHandle target = scene.FindEntity(member.InstancedMesh.Id);
                if (!scene.IsValid(target))
                {
                    return;
                }

                ref readonly InstancedMeshComponent set = ref sets.Get(target);
                if (Unsafe.IsNullRef(in set) || (set.MemberWorld == null)
                    || (set.MemberClips == null) || (set.MemberTints == null))
                {
                    return;
                }

                set.MemberWorld.Add(scene.GetWorldMatrix(entity));
                set.MemberClips.Add(member.Clip);
                set.MemberTints.Add(ToLinear(member.Tint));
            });
        }

        // The compose rebuilds each set's runtime caches every frame, from what it holds: no
        // consumer needs to hear of it.
        sets.ForEachUnmarked((ref InstancedMeshComponent component, EntityHandle entity) =>
            ExtractInstancedMesh(scene, outScene, ref component, entity));
    }

    /// Fills the snapshot with one record per visible sprite. Serial, because sprites are few.
    ///
    /// Stamps the sprite renderer's id so emission routes them there, and files them as
    /// transparent so they sort back to front alongside transparent meshes.
    public static void ExtractSpritesInto(Scene scene, ExtractedScene outScene,
        ushort spriteRendererId)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outScene);

        SpriteComponentManager? sprites = scene.GetSystem<SpriteComponentManager>();
        if (sprites == null)
        {
            return;
        }

        sprites.ForEach((in SpriteComponent component, EntityHandle entity) =>
        {
            if (!scene.IsEffectivelyActive(entity) || !component.Visible)
            {
                return;
            }

            // An atlas frame when one is named, else the texture.
            SpriteFrameQuad quad = new SpriteFrameQuad
            {
                Size = component.Size,
                Offset = SpriteFrameQuad.PivotOffset(component.Size, component.Pivot),
                UvRect = component.UvRect,
            };
            TextureViewHandle view;
            SpriteAtlas? atlas = (component.Frame.Length != 0) ? component.Atlas.Get : null;
            SpriteFrame? frame = atlas?.FindFrame(component.Frame);
            SamplerHandle sampler = SamplerHandle.Invalid;
            if (frame != null)
            {
                view = atlas!.Texture?.View ?? TextureViewHandle.Invalid;
                sampler = atlas.Texture?.Sampler ?? SamplerHandle.Invalid;
                quad = SpriteFrameQuad.Of(frame, atlas.SheetWidth, atlas.SheetHeight,
                    atlas.PixelsPerUnit, component.Pivot, component.Size);
            }
            else
            {
                view = ResolveView(component.Texture, component.TextureAsset);

                // A raw view override has no asset to say how it samples.
                if (!component.Texture.IsValid)
                {
                    sampler = component.TextureAsset.Get?.Sampler ?? SamplerHandle.Invalid;
                }
            }

            // A ring or a swirl needs no picture: the renderer gives it white to sample.
            bool distorts = component.Blend == SpriteBlend.Distortion;
            bool needsPicture = !distorts
                || (component.DistortionShape == DistortionShape.Texture);
            if (!view.IsValid && needsPicture)
            {
                return;
            }

            SpriteRenderData data = outScene.Add<SpriteRenderData>();

            // A distortion draws offsets, not colour, in a category of its own. Otherwise drawn
            // after tonemap means world UI, which keeps the colours as authored.
            data.Category = distorts
                ? RenderCategories.Distortion
                : component.PostTonemap
                ? RenderCategories.WorldUI
                : RenderCategories.Transparent;
            data.RendererId = spriteRendererId;
            data.WorldCenter = TransformPoint(new Float3(0, 0, 0), scene.GetWorldMatrix(entity));

            // Half the billboard's diagonal and its offset from the entity, for frustum culling.
            // The size is already in world units, since the sprite renderer sizes the quad
            // directly, so the entity's scale is deliberately not folded in.
            data.WorldRadius = (0.5f * Length(quad.Size)) + Length(quad.Offset);
            data.Size = quad.Size;
            data.Offset = quad.Offset;
            data.UvRect = quad.UvRect;
            data.UvRotated = quad.Rotated;
            data.Tint = ToLinear(component.Tint);
            data.Orientation = (uint)component.Orientation;
            data.Roll = component.Roll;
            data.Additive = component.Blend == SpriteBlend.Additive;
            data.Distortion = new Distortion
            {
                Shape = component.DistortionShape,
                Strength = component.DistortionStrength,
                Scroll = component.DistortionScroll,
                Radius = component.DistortionRadius,
                Width = component.DistortionWidth,
            };
            data.PostTonemap = component.PostTonemap;

            if (component.Orientation == SpriteOrientation.EntityOriented)
            {
                // The entity's own right and up span the quad. NORMALISED, so the size
                // alone sets the extent, which is the contract every other orientation
                // keeps.
                Float4x4 world = scene.GetWorldMatrix(entity);
                data.AxisRight = Normalized(new Float3(world.M[0][0], world.M[0][1], world.M[0][2]));
                data.AxisUp = Normalized(new Float3(world.M[1][0], world.M[1][1], world.M[1][2]));
            }

            data.Texture = view;
            data.Sampler = sampler;
        });
    }

    /// Fills the snapshot's decal list. Serial, because decals are few.
    public static void ExtractDecalsInto(Scene scene, ExtractedScene outScene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outScene);

        DecalComponentManager? decals = scene.GetSystem<DecalComponentManager>();
        if (decals == null)
        {
            return;
        }

        decals.ForEach((in DecalComponent component, EntityHandle entity) =>
        {
            if (!scene.IsEffectivelyActive(entity) || !component.Visible)
            {
                return;
            }

            TextureViewHandle view = ResolveView(component.Texture, component.TextureAsset);
            if (!view.IsValid)
            {
                return;
            }

            DecalInstance instance = new DecalInstance
            {
                // The size is baked in as an EXTRA scale under the entity transform, in row
                // vector order, so the entity's rotation aims the projection axis while the
                // size sets the box extents.
                World = Float4x4.Scale(component.Size) * scene.GetWorldMatrix(entity),
                Color = ToLinear(component.Color),
                FadeStart = component.FadeStart,
                FadeEnd = component.FadeEnd,
                Texture = view,
            };
            outScene.AddDecal(instance);
        });
    }

    /// Whether a camera can draw into `texture`, which it does as a colour attachment: an
    /// imported image (sampled only) or a depth texture is refused, as every backend would refuse
    /// the pass.
    public static bool CanRenderInto(IDevice? device, TextureHandle texture)
    {
        // A nullable VALUE, where the Beef read a descriptor pointer: the pattern unwraps it.
        return (device?.Describe(texture) is TextureDesc desc)
            && desc.Usage.HasFlag(TextureUsage.RenderTarget)
            && !TextureFormats.IsDepthFormat(desc.Format);
    }

    /// The scene's target cameras due on frame `frameNumber`: effectively active, with a live
    /// target texture, and on their TargetInterval. Manager order, so a fixed set of target
    /// cameras keeps its view order (and so its per view history) from frame to frame.
    public static void CollectTargetCameras(Scene scene, ulong frameNumber,
        List<TargetCameraView> outViews)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outViews);

        outViews.Clear();
        CameraComponentManager? cameras = scene.GetSystem<CameraComponentManager>();
        if (cameras == null)
        {
            return;
        }

        cameras.ForEach((in CameraComponent component, EntityHandle entity) =>
        {
            Texture? target = component.Target.Get;
            if ((target == null) || !target.GpuTexture.IsValid
                || !scene.IsEffectivelyActive(entity))
            {
                return;
            }

            if (!CanRenderInto(target.Device, target.GpuTexture))
            {
                if (!s_unrenderableTargetLogged)
                {
                    GlobalLogger.Log(LogLevel.Warning,
                        $"Render: camera '{scene.GetEntityName(entity)}': its target is not a render texture, not drawn");
                    s_unrenderableTargetLogged = true;
                }

                return;
            }

            if ((frameNumber % System.Math.Max(component.TargetInterval, 1u)) != 0)
            {
                // The texture keeps the image it last drew.
                return;
            }

            Float4x4 world = scene.GetWorldMatrix(entity);
            TargetCameraView view = new TargetCameraView
            {
                Target = target,
            };
            view.Camera.Camera.View = Inverse(world);
            view.Camera.Camera.Projection = component.MakeProjection(
                target.Width / (float)System.Math.Max(target.Height, 1u));
            view.Camera.Camera.Position = TransformPoint(new Float3(0, 0, 0), world);
            view.Camera.Camera.FarZ = component.ClipPlanes.FarZ;
            view.Camera.ClearColor = ToLinear(component.ClearColor);
            outViews.Add(view);
        });
    }

    /// Reads the scene's view camera: the one a claim on the view names (a sequence's camera cut),
    /// else the primary camera. False when there is none.
    ///
    /// The view is the INVERSE of the entity's world matrix, and the projection comes from the
    /// component's own fields, with `aspect`, when given, for the shape the view draws into.
    public static bool ExtractPrimaryCamera(Scene scene, ref ViewCamera outCamera,
        float aspect = 0.0f) =>
        ExtractPrimaryCamera(scene, ref outCamera, out _, out _, aspect);

    /// The same, with the camera's clear colour and its entity. Both are left as they were when
    /// there is no camera, which is what the Beef's optional out pointers did.
    public static bool ExtractPrimaryCamera(Scene scene, ref ViewCamera outCamera,
        out Color outClear, out EntityHandle outEntity, float aspect = 0.0f)
    {
        ArgumentNullException.ThrowIfNull(scene);

        outClear = default;
        outEntity = EntityHandle.Invalid;
        CameraComponentManager? cameras = scene.GetSystem<CameraComponentManager>();
        if (cameras == null)
        {
            return false;
        }

        bool found = false;
        EntityHandle picked = EntityHandle.Invalid;

        // A claim on the view (a sequence's camera cut) comes before the primary camera, when it
        // names a camera that can be the view.
        EntityHandle claimed = cameras.ClaimedView;
        if (claimed.IsAssigned && scene.IsValid(claimed) && scene.IsEffectivelyActive(claimed))
        {
            ref readonly CameraComponent component = ref cameras.Get(claimed);
            if (!Unsafe.IsNullRef(in component) && !component.HasTarget)
            {
                found = true;
                picked = claimed;
            }
        }

        if (!found)
        {
            cameras.ForEach((in CameraComponent component, EntityHandle entity) =>
            {
                // An INACTIVE primary is skipped, so the choice falls through to the next one
                // rather than the scene losing its camera. So is one with a target, which draws
                // into its texture.
                if (found || !component.Primary || component.HasTarget
                    || !scene.IsEffectivelyActive(entity))
                {
                    return;
                }

                found = true;
                picked = entity;
            });
        }

        if (!found)
        {
            return false;
        }

        // The component again, by the entity: the Beef kept the pointer it chose, which a C# pool
        // does not hand out beyond the walk.
        ref readonly CameraComponent chosen = ref cameras.Get(picked);
        if (Unsafe.IsNullRef(in chosen))
        {
            return false;
        }

        Float4x4 world = scene.GetWorldMatrix(picked);
        outCamera = new ViewCamera
        {
            View = Inverse(world),

            // The shape of what the view draws into, when the caller knows it; the authored
            // aspect only stands in when it does not.
            Projection = chosen.MakeProjection((aspect > 0.0f) ? aspect : chosen.Aspect),
            Position = TransformPoint(new Float3(0, 0, 0), world),
            FarZ = chosen.ClipPlanes.FarZ,
        };
        outClear = ToLinear(chosen.ClearColor);
        outEntity = picked;
        return true;
    }

    /// Whether the view's camera blends what it draws after the tone map on encoded values. A
    /// host's own camera (an editor page's) takes the scene's primary camera's choice, so the page
    /// shows the blending the game does.
    public static bool BlendsEncoded(Scene scene, EntityHandle camera, bool hostCamera)
    {
        ArgumentNullException.ThrowIfNull(scene);
        CameraComponentManager? cameras = scene.GetSystem<CameraComponentManager>();
        if (cameras == null)
        {
            return false;
        }

        if (!camera.IsAssigned && hostCamera)
        {
            ViewCamera ignored = new ViewCamera();
            _ = RenderExtract.ExtractPrimaryCamera(scene, ref ignored, out _, out camera);
        }

        if (!camera.IsAssigned)
        {
            return false;
        }

        ref readonly CameraComponent component = ref cameras.Get(camera);
        return !Unsafe.IsNullRef(in component)
            && (component.PostTonemapBlending == PostTonemapBlending.Encoded);
    }

    /// A light component at `world` as the renderer lights with it: position, forward, linear
    /// colour, cone cosines. The shadow fields stay unset; extraction assigns those. LightAt
    /// builds its lights the same way, so the two cannot drift.
    public static GpuLight MakeGpuLight(in LightComponent component, Float4x4 world)
    {
        GpuLight light = new GpuLight
        {
            PositionWS = TransformPoint(new Float3(0, 0, 0), world),

            // Forward is -Z, which is the third basis row negated under the row vector
            // convention.
            DirectionWS = Normalized(new Float3(-world.M[2][0], -world.M[2][1], -world.M[2][2])),

            // Authored values are not trusted: a negative range, a negative intensity or an inner
            // cone wider than the outer one shade nonsense (the spot falloff divides by inner
            // minus outer).
            Range = Max(component.Range, 0.0f),
            Intensity = Max(component.Intensity, 0.0f),
            Type = (uint)component.Type,
            ShadowStrength = component.ShadowStrength,
        };
        Color lightColor = ToLinear(component.Color);
        light.Color = new Float3(lightColor.R, lightColor.G, lightColor.B);
        float outer = Clamp(component.OuterAngle, 0.0f, Pi * 0.5f);
        light.InnerCos = Cos(Clamp(component.InnerAngle, 0.0f, outer));
        light.OuterCos = Cos(outer);
        return light;
    }

    /// How much light reaches `position` (linear RGB, the units lights are authored in): every
    /// enabled light with the renderer's own range falloff and spot cone, plus the ambient. A
    /// light that casts shadows is stopped by what stands between, by its shadow strength (a ray
    /// through the scene's solid surfaces among the collision groups in `groupMask`, so render
    /// does not depend on physics); one without shadows shines through walls, as it does on
    /// screen. The light a surface facing each light would get, before its colour and angle: a
    /// CPU estimate of the shading for a light meter or a guard's eye, not a read of the frame
    /// (the sky's image based light is not in it). Ask from a point off any surface: a ray that
    /// starts inside a wall is stopped by it.
    public static Float3 LightAt(Scene scene, Float3 position, uint groupMask = 0xFFFFFFFF)
    {
        Float3 total = new Float3(0.0f, 0.0f, 0.0f);
        if (scene == null)
        {
            return total;
        }

        EnvironmentSystem? environment = scene.GetSystem<EnvironmentSystem>();
        if (environment != null)
        {
            // As ExtractEnvironmentInto reads it.
            EnvironmentSettings settings = environment.Effective;
            total = Linear3(settings.AmbientColor) * settings.AmbientIntensity;
        }

        LightComponentManager? lights = scene.GetSystem<LightComponentManager>();
        if (lights == null)
        {
            return total;
        }

        // The scene's solid surfaces (physics), if any.
        ISceneRayQuery? rays = null;
        foreach (SceneSystem system in scene.Systems)
        {
            rays ??= system.AsRayQuery;
        }

        Float3 sum = total;
        lights.ForEach((in LightComponent component, EntityHandle entity) =>
        {
            if (!scene.IsEffectivelyActive(entity) || !component.Enabled)
            {
                return;
            }

            GpuLight light = MakeGpuLight(component, scene.GetWorldMatrix(entity));
            float falloff = light.FalloffAt(position);
            if (falloff <= 0.0f)
            {
                return;
            }

            float lit = 1.0f;

            // Only a light that casts shadows is stopped by a wall: one that does not
            // lights through it on screen too, and the answer follows what the player sees.
            if (component.CastsShadows && (rays != null))
            {
                Float3 direction = -light.DirectionWS;
                float reach = DirectionalOcclusionReach;
                if (component.Type != LightType.Directional)
                {
                    Float3 toLight = light.PositionWS - position;
                    float distance = Length(toLight);
                    direction = toLight / Max(distance, 1e-4f);
                    reach = distance - LightClearance;
                }

                // The shader lerps toward lit by the shadow's strength.
                if ((reach > 0.0f)
                    && rays.CastRay(position, direction, reach, groupMask, out _))
                {
                    lit = 1.0f - component.ShadowStrength;
                }
            }

            sum += light.Color * (light.Intensity * falloff * lit);
        });
        return sum;
    }

    /// Packs every enabled light into the snapshot as a shading input.
    ///
    /// The FIRST enabled directional light that casts becomes the scene's shadow caster; its
    /// cascades are fitted to the camera later, when the frame is built.
    public static void ExtractLightsInto(Scene scene, ExtractedScene outScene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outScene);

        LightComponentManager? lights = scene.GetSystem<LightComponentManager>();
        if (lights == null)
        {
            return;
        }

        List<GpuLight> found = [];
        List<ShadowCandidate> candidates = [];
        bool haveShadow = false;

        lights.ForEach((in LightComponent component, EntityHandle entity) =>
        {
            if (!scene.IsEffectivelyActive(entity) || !component.Enabled)
            {
                return;
            }

            GpuLight light = MakeGpuLight(component, scene.GetWorldMatrix(entity));
            if (!IsLightFinite(light))
            {
                // Draws nothing rather than NaN-ing the frame.
                return;
            }

            if (!haveShadow && component.CastsShadows
                && (component.Type == LightType.Directional))
            {
                haveShadow = true;

                // Marks this light as shadowed for the forward shader.
                light.ShadowIndex = 0.0f;
                DirectionalShadow directional = new DirectionalShadow
                {
                    Direction = light.DirectionWS,
                    Valid = true,

                    // The light's own shadow controls ride with it to the cascades.
                    NormalBias = component.ShadowNormalBias,
                    DepthBias = ShadowBiasDefaults.DepthBias * component.ShadowDepthBiasScale,
                    Strength = component.ShadowStrength,
                };
                outScene.SetDirectionalShadow(directional);
            }

            if (component.CastsShadows
                && ((component.Type == LightType.Spot) || (component.Type == LightType.Point)))
            {
                ShadowCandidate candidate = new ShadowCandidate
                {
                    Light = found.Count,
                    Tiles = (component.Type == LightType.Point) ? 6u : 1u,
                };
                candidate.Caster.Type = (uint)component.Type;
                candidate.Caster.PositionWS = light.PositionWS;
                candidate.Caster.DirectionWS = light.DirectionWS;
                candidate.Caster.Range = component.Range;
                candidate.Caster.OuterAngle = component.OuterAngle;
                candidate.Caster.IsStatic = component.ShadowUpdate == ShadowUpdateMode.Static;
                candidate.Caster.NormalBias = component.ShadowNormalBias;
                candidate.Caster.DepthBias =
                    ShadowBiasDefaults.LocalDepthBias * component.ShadowDepthBiasScale;
                if (outScene.HasViewOrigin)
                {
                    candidate.Distance = Length(light.PositionWS - outScene.ViewOrigin);
                    candidate.Nearness = Max(0.0f, candidate.Distance - component.Range);
                }

                candidates.Add(candidate);
            }

            found.Add(light);
        });

        // Local (spot and point) shadows share an atlas of MaxLocalShadowTiles a layer, the
        // realtime and the static layer each their own. More lights may ask than fit, so they
        // are chosen by how near the view is to each one's reach, nearest first (the order they
        // came in breaks ties, and is all there is without a view): a light far off gives its
        // tiles to one beside the camera. A light that does not fit is unshadowed, and a smaller
        // one later in the ranking may still fit.
        List<int> ranked = [];
        for (int i = 0; i < candidates.Count; i++)
        {
            ranked.Add(i);
        }

        ranked.Sort((a, b) =>
        {
            ShadowCandidate x = candidates[a];
            ShadowCandidate y = candidates[b];
            if (x.Nearness != y.Nearness)
            {
                return x.Nearness.CompareTo(y.Nearness);
            }

            if (x.Distance != y.Distance)
            {
                return x.Distance.CompareTo(y.Distance);
            }

            // A stable ranking: the order they came in.
            return a.CompareTo(b);
        });

        uint realtimeTiles = 0;
        uint staticTiles = 0;
        foreach (int i in ranked)
        {
            // Read, modify, WRITE BACK: the Beef edited the candidate in place.
            ShadowCandidate candidate = candidates[i];
            uint layerTiles = candidate.Caster.IsStatic ? staticTiles : realtimeTiles;
            if ((layerTiles + candidate.Tiles) <= RenderLimits.MaxLocalShadowTiles)
            {
                candidate.Chosen = true;
                if (candidate.Caster.IsStatic)
                {
                    staticTiles += candidate.Tiles;
                }
                else
                {
                    realtimeTiles += candidate.Tiles;
                }

                candidates[i] = candidate;
            }
        }

        // The chosen register in the order they came in, not the ranking's: tiles follow that
        // order, so moving the camera reshuffles nothing (the static layer's cached tiles stay
        // valid) until the chosen set itself changes. Each one's shadow index is its BASE entry
        // into the local shadow buffer; the shadow system builds the matrices at frame time.
        uint flatEntries = 0;
        foreach (ShadowCandidate candidate in candidates)
        {
            if (!candidate.Chosen)
            {
                continue;
            }

            GpuLight light = found[candidate.Light];
            light.ShadowIndex = flatEntries;
            found[candidate.Light] = light;
            outScene.AddLocalShadowCaster(candidate.Caster);
            flatEntries += candidate.Tiles;
        }

        foreach (GpuLight light in found)
        {
            outScene.AddLight(light);
        }
    }

    /// Reads the scene's environment into the snapshot.
    ///
    /// A scene with no environment system keeps the snapshot's own dim default, which is what
    /// makes a bare scene still visible rather than black.
    public static void ExtractEnvironmentInto(Scene scene, ExtractedScene outScene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outScene);

        EnvironmentSystem? system = scene.GetSystem<EnvironmentSystem>();
        if (system == null)
        {
            return;
        }

        // The scene's own clock, which is what the WIND sway reads.
        outScene.SetTime(system.TimeSeconds, system.PrevTimeSeconds);

        // The scene's values, or its profile's.
        EnvironmentSettings settings = system.Effective;

        // The environment's colours are authored sRGB, like every colour; the sky and ambient
        // snapshots carry them decoded. The flat fill is premultiplied here, so the snapshot
        // carries one colour rather than a colour and a scale that every reader has to remember
        // to combine.
        outScene.SetAmbient(Linear3(settings.AmbientColor) * settings.AmbientIntensity);

        SkySnapshot sky = new SkySnapshot
        {
            Mode = settings.SkyMode,
            Intensity = settings.SkyIntensity,
            BackgroundIntensity = settings.SkyBackgroundIntensity,
            Rotation = settings.SkyRotation,
            Horizon = Linear3(settings.SkyHorizon),
            Zenith = Linear3(settings.SkyZenith),
            Ground = Linear3(settings.SkyGround),
            SunIntensity = settings.SunIntensity,
            SunAngularSize = settings.SunAngularSize,
            Turbidity = settings.Turbidity,
            IblDiffuseIntensity = settings.IblDiffuseIntensity,
            IblSpecularIntensity = settings.IblSpecularIntensity,
        };

        // The sun's shadow reach rides the snapshot to the view's cascades.
        outScene.SetShadowSettings(new SceneShadowSettings(settings.ShadowDistance,
            settings.ShadowCascadeSplit, settings.ShadowFadeDistance));

        // The resolved product, for the textured modes. The uid is what the lighting watches:
        // it rebuilds its environment products when the texture swaps, whether that was a pick
        // or a hot reload.
        Texture? skyTexture = settings.SkyTexture.Get;
        if (skyTexture != null)
        {
            sky.Texture = skyTexture.View;
            sky.TextureUid = skyTexture.Uid;
            sky.TextureIsCube = skyTexture.IsCube;
        }

        outScene.SetSky(sky);
    }

    /// Reads the scene's reflection probes into the snapshot, capped at what the renderer can
    /// bind. The probe system captures and prefilters them at frame time.
    public static void ExtractReflectionProbesInto(Scene scene, ExtractedScene outScene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outScene);

        ReflectionProbeComponentManager? probes =
            scene.GetSystem<ReflectionProbeComponentManager>();
        if (probes == null)
        {
            return;
        }

        uint count = 0;
        probes.ForEach((in ReflectionProbeComponent component, EntityHandle entity) =>
        {
            if (!scene.IsEffectivelyActive(entity) || !component.Enabled
                || (count >= RenderLimits.MaxReflectionProbes))
            {
                return;
            }

            Float4x4 world = scene.GetWorldMatrix(entity);
            ReflectionProbe probe = new ReflectionProbe
            {
                Key = PersistentKey(scene, entity),
                Center = TransformPoint(new Float3(0, 0, 0), world),
                HalfExtents = component.HalfExtents,
                BlendDistance = component.BlendDistance,
                Intensity = component.Intensity,
                Priority = component.Priority,
                Update = component.Update,
                Parallax = component.Parallax,
                CaptureRequest = component.CaptureRequests,
            };
            outScene.AddReflectionProbe(probe);
            count++;
        });
    }

    /// An authored (sRGB) colour's RGB, decoded to linear.
    private static Float3 Linear3(Color c)
    {
        Color l = ToLinear(c);
        return new Float3(l.R, l.G, l.B);
    }

    /// The view a sprite or decal draws with: the runtime override WINS, and otherwise the
    /// cooked product behind the reference. An invalid handle means there is nothing to draw yet.
    private static TextureViewHandle ResolveView(TextureViewHandle over, Ref<Texture> asset)
    {
        if (over.IsValid)
        {
            return over;
        }

        Texture? product = asset.Get;
        return (product != null) ? product.View : TextureViewHandle.Invalid;
    }

    /// Whether every field a shader reads of `light` is a number: one NaN (an intensity typed in,
    /// a position from a NaN transform) reaches every pixel the light touches, and through the
    /// clustered and shadow passes the whole frame.
    private static bool IsLightFinite(GpuLight light)
    {
        static bool Finite3(Float3 v) =>
            float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

        return Finite3(light.PositionWS) && float.IsFinite(light.Range) && Finite3(light.Color)
            && float.IsFinite(light.Intensity) && Finite3(light.DirectionWS)
            && float.IsFinite(light.InnerCos) && float.IsFinite(light.OuterCos);
    }

    /// One instanced set into the snapshot: its composed transforms, tints, clips and merged
    /// bounds, each cached and rebuilt only when what it is built from changed.
    private static void ExtractInstancedMesh(Scene scene, ExtractedScene outScene,
        ref InstancedMeshComponent component, EntityHandle entity)
    {
        // Gated BEFORE the caches below: an inactive set is simply absent from the
        // snapshot. The renderer draws from the snapshot, and its buffer is only a
        // cache that revalidates by version when the set comes back.
        StaticMesh? mesh = component.Mesh.Get;
        List<Float4x4> instances = component.Instances ??= [];
        List<Color> tints = component.Tints ??= [];
        List<Float4x4> memberWorld = component.MemberWorld ??= [];
        List<uint> memberClips = component.MemberClips ??= [];
        List<Color> memberTints = component.MemberTints ??= [];
        if (!scene.IsEffectivelyActive(entity) || !component.Visible || (mesh == null)
            || ((component.Count == 0) && (memberWorld.Count == 0)))
        {
            return;
        }

        // The entity relative instances are composed into world space and CACHED,
        // rebuilt only when the authored set changed or the entity moved. The
        // renderer keys its upload on the composed version, so either kind of change
        // re uploads.
        Float4x4 entityWorld = scene.GetWorldMatrix(entity);

        // A cache of another size than the instances is stale whatever the version says:
        // the draw is told the instances' count, and would read past the cache's end.
        if ((component.ComposedFromVersion != component.Version)
            || !(component.ComposedEntityWorld == entityWorld)
            || ((component.WorldTransforms?.Length ?? -1) != instances.Count)
            || ((component.LinearTints?.Length ?? -1) != tints.Count))
        {
            component.WorldTransforms = new Float4x4[instances.Count];
            for (int i = 0; i < instances.Count; i++)
            {
                component.WorldTransforms[i] = instances[i] * entityWorld;
            }

            component.LinearTints = new Color[tints.Count];
            for (int i = 0; i < tints.Count; i++)
            {
                component.LinearTints[i] = ToLinear(tints[i]);
            }

            component.ComposedEntityWorld = entityWorld;
            component.ComposedFromVersion = component.Version;
            component.ComposedVersion++;
        }

        // Members join after the authored instances, every frame (they move): the drawn
        // list is both, re-uploaded each frame they exist.
        bool hasMembers = memberWorld.Count != 0;
        uint drawnCount = component.Count + (uint)memberWorld.Count;
        if (hasMembers)
        {
            component.DrawTransforms = Fit(component.DrawTransforms, (int)drawnCount);
            component.WorldTransforms!.CopyTo(component.DrawTransforms, 0);
            memberWorld.CopyTo(component.DrawTransforms, component.WorldTransforms.Length);
            component.ComposedVersion++;
        }

        ReadOnlyMemory<Float4x4> drawn = hasMembers
            ? new ReadOnlyMemory<Float4x4>(component.DrawTransforms, 0, (int)drawnCount)
            : component.WorldTransforms;

        // The merged bounds are the union of the mesh's local box under every composed
        // instance, cached the same way and rebuilt only when that set changed.
        if (component.BoundsVersion != component.ComposedVersion)
        {
            AABB localBounds = mesh.Bounds;
            AABB merged = AABB.Empty();
            ReadOnlySpan<Float4x4> transforms = drawn.Span;
            for (int i = 0; i < transforms.Length; i++)
            {
                Float3 center = TransformPoint(localBounds.Center(), transforms[i]);
                float radius = WorldBoundsRadius(localBounds, transforms[i]);
                merged.Expand(center - new Float3(radius, radius, radius));
                merged.Expand(center + new Float3(radius, radius, radius));
            }

            component.CachedCenter = merged.Center();
            component.CachedRadius = Length(merged.Extents());
            component.BoundsVersion = component.ComposedVersion;
        }

        MultiMeshRenderData data = outScene.Add<MultiMeshRenderData>();
        data.MultiMesh = true;
        data.Key = PersistentKey(scene, entity);

        // BORROWED for the frame, which the snapshot being immutable is what makes safe.
        data.Transforms = drawn;
        bool tintsMatch = (component.LinearTints != null) && (component.LinearTints.Length != 0)
            && (component.LinearTints.Length == instances.Count);
        bool memberTinted = false;
        foreach (Color tint in memberTints)
        {
            memberTinted |= (tint.R != 1.0f) || (tint.G != 1.0f) || (tint.B != 1.0f)
                || (tint.A != 1.0f);
        }

        bool perInstance = tintsMatch || memberTinted;
        if (perInstance && hasMembers)
        {
            // The authored tints (or the set's colour for each), then each member's tint,
            // times the set's colour where the set authors none.
            Color shared = ToLinear(component.Color);
            component.DrawTints = Fit(component.DrawTints, (int)drawnCount);
            for (int i = 0; i < instances.Count; i++)
            {
                component.DrawTints[i] = tintsMatch ? component.LinearTints![i] : shared;
            }

            Color under = tintsMatch ? new Color(1.0f, 1.0f, 1.0f, 1.0f) : shared;
            for (int i = 0; i < memberTints.Count; i++)
            {
                Color tint = memberTints[i];
                component.DrawTints[instances.Count + i] = new Color(tint.R * under.R,
                    tint.G * under.G, tint.B * under.B, tint.A * under.A);
            }
        }

        data.Tints = perInstance
            ? (hasMembers
                ? new ReadOnlyMemory<Color>(component.DrawTints, 0, (int)drawnCount)
                : component.LinearTints)
            : default;
        data.InstanceCount = drawnCount;
        data.Version = component.ComposedVersion;
        data.Mesh = mesh;

        // The raw material view, refreshed from the refs every frame (as a mesh's), so a
        // late cook or a hot reload heals live; routed per submesh only with several.
        Material?[] cache = RefreshMaterialCache(ref component);
        Material? primary = (cache.Length == 0) ? null : cache[0];
        data.Material = primary;
        data.SubmeshMaterials = (cache.Length > 1) ? cache : default;
        data.Color = ToLinear(component.Color);

        // The merged bounds are what let the whole set cull and depth sort as one.
        data.WorldCenter = component.CachedCenter;
        data.WorldRadius = component.CachedRadius;
        data.EntityId = PackEntity(entity);
        data.Scene = scene.Serial;
        data.Category = RenderCategories.CategoryForMaterial(primary);
        data.CastShadows = component.CastShadows;
        data.SortBatchKey = SortKeys.BatchKey(mesh, primary);

        data.PosePool = component.PosePool;
        data.PreviousPosePool = component.PrevPosePool;
        data.PoseCount = component.PoseCount;
        data.PoseBoneCount = component.BoneCount;
        data.PoseAssignment = component.PoseAssignment;

        // The explicit indices are borrowed ONLY when the policy asks for them and the
        // list is the right length; otherwise none leaves the renderer on its hashed
        // default rather than reading a mismatched array.
        bool explicitPoses = (component.PoseAssignment == PoseAssignment.Explicit) && !hasMembers
            && ((component.PoseIndices?.Length ?? -1) == instances.Count);
        data.PoseIndices = explicitPoses ? component.PoseIndices : default;

        // A clip per instance: the authored list when it matches the instances (else clip
        // nought), then each member's own.
        bool authoredClips = (component.InstanceClips?.Length ?? -1) == instances.Count;
        if (hasMembers)
        {
            component.DrawClips = Fit(component.DrawClips, (int)drawnCount);
            for (int i = 0; i < instances.Count; i++)
            {
                component.DrawClips[i] = authoredClips ? component.InstanceClips![i] : 0;
            }

            for (int i = 0; i < memberClips.Count; i++)
            {
                component.DrawClips[instances.Count + i] = memberClips[i];
            }

            data.InstanceClips = new ReadOnlyMemory<uint>(component.DrawClips, 0, (int)drawnCount);
        }
        else
        {
            data.InstanceClips = authoredClips ? component.InstanceClips : default;
        }

        data.PosesPerClip = component.PosesPerClip;

        // The renderer id stays nought, since the mesh renderer draws these too, and
        // the world matrix stays identity: the per instance transforms ride above.
    }

    /// An array of at least `count` entries, the one given where it already is: the draw lists
    /// are rebuilt every frame a set has members, and reallocating each time would churn.
    private static T[] Fit<T>(T[]? array, int count) =>
        ((array != null) && (array.Length >= count)) ? array : new T[count];

    /// A spot or point light asking for a shadow while the atlas tiles are shared out.
    private struct ShadowCandidate
    {
        /// Its index among the scene's extracted lights.
        public int Light = 0;

        public LocalShadowCaster Caster = new LocalShadowCaster();

        /// A spot takes one tile, a point six (its cube faces).
        public uint Tiles = 1;

        /// The view's distance to the light's reach, nought inside it.
        public float Nearness = 0.0f;

        /// The view's distance to the light itself, which breaks ties.
        public float Distance = 0.0f;

        public bool Chosen = false;

        public ShadowCandidate()
        {
        }
    }
}
