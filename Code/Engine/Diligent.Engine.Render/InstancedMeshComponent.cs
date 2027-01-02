namespace Diligent.Engine.Render;

using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Render;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

/// ONE shared mesh and its materials drawn at N per instance transforms, which live on the GPU
/// in a buffer the renderer owns.
///
/// Its per frame CPU cost is constant in the instance count: the set extracts as one item,
/// culls as one merged bounds, and draws once per pass, with depth, forward and every shadow
/// cascade reading the same buffer. That is what makes it right for a static crowd or a
/// scatter, while the per entity mesh stays for genuinely dynamic objects.
///
/// The instance list is the source of truth, and every mutator bumps the version. The
/// renderer re uploads, and extraction recomputes the merged bounds, ONLY when that changes.
///
/// Every list here is BORROWED from the manager, which creates and clears them through the
/// pool's lifecycle hooks.
///
/// Data version 2 adds the materials list (version 1 saved one material, read as slot 0) and
/// the pose policy, indices and clips. Version 3 adds the shadow switch; an older record reads as
/// casting, as every set did.
[SerializableComponent("instanced_mesh", 3, 1)]
[Reflect]
[DisplayName("Instanced Mesh")]
[Category("Rendering")]
[Description("Draws one mesh with its materials at many instance transforms in a single draw, for scatter and crowds.")]
public struct InstancedMeshComponent : ISerializable, IComponentResources
{
    public Ref<StaticMesh> Mesh = new Ref<StaticMesh>(Guid.Empty);

    /// The material list, indexed by the submesh's material index, as a mesh's: slot 0 doubles
    /// as the whole mesh's material, so a single material mesh holds one entry and a mesh of
    /// several parts (a guest's body, gown and mask) one per slot.
    [Description("Material slots, indexed by the mesh's submesh material index. Slot 0 also covers single-material meshes and any submesh whose index has no slot.")]
    public List<Ref<Material>>? Materials;

    /// The raw view EXTRACTION refreshes from the refs every frame, so a late cook or a hot
    /// reload heals live. An ARRAY, as a mesh's is, for the render data to borrow.
    [Hidden]
    public Material?[]? MaterialCache;

    /// ENTITY RELATIVE: instance i draws at Instances[i] times the entity's world matrix, so
    /// moving the entity moves the whole set.
    public List<Float4x4>? Instances;

    /// The shared tint, used when the per instance list is empty.
    public Color Color = new Color(1.0f, 1.0f, 1.0f, 1.0f);

    /// Optional, parallel to the instances. Read at UPLOAD, so set it before the instances.
    public List<Color>? Tints;

    public bool Visible = true;

    /// As a mesh's: off, no instance of the set casts a shadow.
    [Description("Whether the set's instances cast shadows.")]
    public bool CastShadows = true;

    /// A shared pose pool for a skinned crowd, set per frame by the animation side: instance
    /// i uses pose i modulo the count, so N animated instances cost only PoseCount palette
    /// computes. BORROWED for the frame; empty draws the set static.
    ///
    /// The Beef held `Float4x4*`, a pointer into the animation component's own pool. This is the
    /// memory itself, which is what the renderer's item takes (MultiMeshRenderData.PosePool), so
    /// the hand off stays an assignment and nothing holds a raw address into a managed buffer.
    [Hidden]
    public ReadOnlyMemory<Float4x4> PosePool;

    /// Last frame's palettes, for per bone motion vectors. Empty reuses the current ones.
    [Hidden]
    public ReadOnlyMemory<Float4x4> PrevPosePool;

    /// The number of distinct phase buckets.
    [Hidden]
    public uint PoseCount;

    [Hidden]
    public uint BoneCount;

    /// How an animated instance picks its phase. Hashed scatters each one to an unrelated
    /// pose, which is what an independent agent crowd wants; Sequential goes by its order;
    /// Explicit reads the indices below, for a layout the renderer cannot derive from a flat
    /// index (columns, clusters, gameplay), and falls back to Hashed with a missing or
    /// mismatched list; Unison puts every instance on a clip in step.
    ///
    /// NOT a mutator: it is read each frame while filling the offsets rather than uploaded.
    [Description("How an animated instance picks its phase: Hashed (scattered), Sequential (by its order), Explicit (its pose index), Unison (all in step)")]
    public PoseAssignment PoseAssignment = PoseAssignment.Hashed;

    /// AN ARRAY, where the Beef held a list and handed its `Ptr` to the renderer: the render
    /// data's borrowed arrays are `ReadOnlyMemory`. It is authored data all the same, and its
    /// serializer reads and writes it through a scratch list.
    [Hidden]
    public uint[]? PoseIndices;

    /// A clip per instance, parallel to the instances, when the pose pool holds several clips
    /// (an instanced skinning with a clip list): the clip picks its block of poses, the policy
    /// the phase in it. Empty or mismatched puts every instance on clip nought. Read each
    /// frame, like the pose indices: not a mutator.
    /// An array, for the reason PoseIndices is one.
    [Hidden]
    public uint[]? InstanceClips;

    /// Palettes per clip in the pose pool, set with the pool. Runtime only.
    [Hidden]
    public uint PosesPerClip;

    /// Its instance members this frame (their world transforms and clips), gathered by
    /// extraction and drawn after the authored instances; never saved. The draw lists are the
    /// authored and member lists together, when there are members. Runtime only.
    [Hidden]
    public List<Float4x4>? MemberWorld;

    [Hidden]
    public List<uint>? MemberClips;

    /// Their own tints, linear, beside the clips.
    [Hidden]
    public List<Color>? MemberTints;

    /// The lists the renderer draws from, authored and member together: ARRAYS of exactly the
    /// drawn count, since the render data borrows them.
    [Hidden]
    public Float4x4[]? DrawTransforms;

    [Hidden]
    public uint[]? DrawClips;

    [Hidden]
    public Color[]? DrawTints;

    /// Bumped by every mutator. Starts at one so the first extract, which has uploaded
    /// version zero, always uploads.
    [Hidden]
    public uint Version = 1;

    /// The composed world transforms, rebuilt by extraction when the authored set OR the
    /// entity's world matrix changed. ComposedVersion is what the renderer keys its upload
    /// on, so moving the entity re uploads like any other mutation. Runtime only.
    /// An array of exactly the instance count, rebuilt under the version gate below: the renderer
    /// borrows it.
    [Hidden]
    public Float4x4[]? WorldTransforms;

    /// Tints decoded to linear for the renderer (authored colours are sRGB), rebuilt with
    /// WorldTransforms since the renderer reads tints at the same upload. Runtime only.
    [Hidden]
    public Color[]? LinearTints;

    public Float4x4 ComposedEntityWorld = Float4x4.Identity();

    /// The authored version the cache was built from. Zero means never.
    [Hidden]
    public uint ComposedFromVersion;

    [Hidden]
    public uint ComposedVersion;

    /// The merged world bounds, recomputed at extraction when they fall behind the composed
    /// version. This is what lets a static set skip the per frame bounds pass.
    [Hidden]
    public Float3 CachedCenter = Float3.Zero;

    [Hidden]
    public float CachedRadius;

    [Hidden]
    public uint BoundsVersion;

    public InstancedMeshComponent()
    {
    }

    public readonly uint Count => (uint)(Instances?.Count ?? 0);

    public void ResolveResources(ResourceManager manager)
    {
        Mesh.Bind(manager);
        if (Materials == null)
        {
            return;
        }

        for (int i = 0; i < Materials.Count; i++)
        {
            Ref<Material> reference = Materials[i];
            reference.Bind(manager);
            Materials[i] = reference;
        }
    }

    /// One material for the whole mesh, for runtime code that has the object rather than an id.
    public void SetMaterial(Material material)
    {
        if (Materials == null)
        {
            return;
        }

        Materials.Clear();
        Ref<Material> reference = new Ref<Material>(Guid.Empty);
        reference.SetDirect(material);
        Materials.Add(reference);
    }

    /// A material per submesh slot, in slot order.
    public void SetMaterials(ReadOnlySpan<Material> list)
    {
        if (Materials == null)
        {
            return;
        }

        Materials.Clear();
        foreach (Material material in list)
        {
            Ref<Material> reference = new Ref<Material>(Guid.Empty);
            reference.SetDirect(material);
            Materials.Add(reference);
        }
    }

    /// Replaces the whole set in one go, which is the fast path for static content: one
    /// version bump rather than one per instance.
    public void SetInstances(ReadOnlySpan<Float4x4> transforms)
    {
        if (Instances == null)
        {
            return;
        }

        Instances.Clear();
        foreach (Float4x4 transform in transforms)
        {
            Instances.Add(transform);
        }

        Version++;
    }

    public void Add(Float4x4 transform)
    {
        if (Instances == null)
        {
            return;
        }

        Instances.Add(transform);
        Version++;
    }

    public void SetInstance(uint index, Float4x4 transform)
    {
        if ((Instances != null) && (index < (uint)Instances.Count))
        {
            Instances[(int)index] = transform;
            Version++;
        }
    }

    public void Reserve(uint count) => Instances?.EnsureCapacity((int)count);

    public void Clear()
    {
        if (Instances == null)
        {
            return;
        }

        Instances.Clear();
        Version++;
    }

    /// The refs and the AUTHORED placement persist. The pose pool and every cache are runtime
    /// only, so a loaded set starts at version one with no bounds, and the first extract
    /// uploads and measures it.
    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        Materials ??= [];
        Instances ??= [];
        Tints ??= [];

        SerializeValue(ar, "mesh", ref Mesh.Id);

        // Version 1 saved one material, which is slot 0.
        if ((ar.Mode == SerializeMode.Read) && (ar.Version == 1))
        {
            Ref<Material> reference = new Ref<Material>(Guid.Empty);
            SerializeValue(ar, "material", ref reference.Id);
            Materials.Clear();
            Materials.Add(reference);
        }
        else
        {
            ar.Key("materials");
            uint count = (uint)Materials.Count;
            ar.BeginArray(ref count);
            if (ar.Mode == SerializeMode.Read)
            {
                Materials.Clear();
                Materials.EnsureCapacity((int)count);
                for (uint i = 0; i < count; i++)
                {
                    Ref<Material> reference = new Ref<Material>(Guid.Empty);
                    SerializeValue(ar, ref reference.Id);
                    Materials.Add(reference);
                }
            }
            else
            {
                for (int i = 0; i < Materials.Count; i++)
                {
                    Guid id = Materials[i].Id;
                    SerializeValue(ar, ref id);
                }
            }

            ar.EndArray();
        }

        ar.Key("instances");
        SerializeList(ar, Instances);

        ar.Key("color");
        Serializing.Serialize(ar, ref Color);

        ar.Key("tints");
        SerializeList(ar, Tints);

        SerializeValue(ar, "visible", ref Visible);

        // Read over a live set (an undo, a reload in place), its instances changed as
        // SetInstances changes them: the version says so, or the set would draw what it
        // composed before.
        if (ar.Mode == SerializeMode.Read)
        {
            Version++;
        }

        // Version 1 had no pose policy: an animated set hashed its phases, as a fresh one does.
        if ((ar.Mode == SerializeMode.Read) && (ar.Version == 1))
        {
            return;
        }

        byte policy = (byte)PoseAssignment;
        SerializeValue(ar, "poseAssignment", ref policy);
        PoseAssignment = (PoseAssignment)policy;

        // The two authored arrays move through a scratch list, which is what the list serializer
        // takes; the stored shape is the Beef's, a count and its run of values.
        List<uint> scratch = (ar.Mode == SerializeMode.Read)
            ? []
            : [.. PoseIndices ?? []];
        ar.Key("poseIndices");
        SerializeList(ar, scratch);
        if (ar.Mode == SerializeMode.Read)
        {
            PoseIndices = [.. scratch];
            scratch.Clear();
        }
        else
        {
            scratch.Clear();
            scratch.AddRange(InstanceClips ?? []);
        }

        ar.Key("instanceClips");
        SerializeList(ar, scratch);
        if (ar.Mode == SerializeMode.Read)
        {
            InstanceClips = [.. scratch];
        }

        if ((ar.Mode == SerializeMode.Write) || (ar.Version >= 3))
        {
            SerializeValue(ar, "castShadows", ref CastShadows);
        }
    }
}
