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

namespace Diligent.Engine.Render;

/// What to draw at an entity: a mesh, and the materials to draw it with.
///
/// A resource reference is a serialized Guid resolved through the manager's proxy handles, so
/// a hot reload swaps the product behind every holder at once. Code created meshes set the
/// object directly instead, and a direct object wins and is never serialized.
///
/// The material LIST is indexed by the submesh's material index, and slot zero doubles as the
/// whole mesh material: a single material mesh holds one entry, and a submesh whose index is
/// out of range, or whose slot has not resolved, falls back to slot zero.
///
/// The lists are BORROWED from the manager, which creates and clears them: a component is a
/// value in a packed pool, and the manager's lifecycle hooks are what tell of one arriving and
/// going. The Beef had to do it that way because a Beef struct could not own heap data; here a
/// list reference in a value is ordinary, and the hooks stay because the pool is still the one
/// place that knows when a component begins and ends.
/// Data version 5 adds the fade; a version 4 record reads as solid. Version 6 adds the shadow
/// switch; an older record reads as casting, as every mesh did.
[SerializableComponent("mesh", 6, 4)]
[Reflect]
[DisplayName("Mesh")]
[Category("Rendering")]
[Description("Draws a mesh with its materials at the entity's transform.")]
public struct MeshComponent : ISerializable, IComponentResources
{
    public Ref<StaticMesh> Mesh = new Ref<StaticMesh>(Guid.Empty);

    /// The serialized identities.
    [Description("Material slots, indexed by the mesh's submesh material index. Slot 0 also covers single-material meshes and any submesh whose index has no slot.")]
    public List<Ref<Material>>? Materials;

    /// The raw view EXTRACTION refreshes from the proxies EVERY frame, so a late cook or a
    /// hot reload heals live. Snapshotting it once at resolve would pin a pre cook null until
    /// the page was reopened.
    ///
    /// AN ARRAY, where the Beef held a list and handed the renderer its `Ptr`: the render data's
    /// borrowed arrays are `ReadOnlyMemory`, which a List cannot produce without copying, so the
    /// cache is the array itself, remade only when the slot count changes.
    [Hidden]
    public Material?[]? MaterialCache;

    /// A per instance tint, multiplied into the shaded colour. Distinct per entity even when
    /// many share one mesh and material, so it rides the per instance path.
    public Color Color = new Color(1.0f, 1.0f, 1.0f, 1.0f);

    public bool Visible = true;

    /// How far the mesh is faded out, nought (solid) to one (gone), drawn as a screen door
    /// dither: a cutaway wall between the camera and the player. Only its camera pixels thin
    /// out; it still casts its whole shadow, so the room behind a cut away wall stays as dark as
    /// it was. Hiding it by Visible would pop it and drop its shadow with it.
    [Range(0.0f, 1.0f, 0.01f)]
    [Description("Fades the mesh out with a dither, 0 = solid, 1 = gone (a cutaway). Its shadow stays whole.")]
    public float Fade;

    /// Whether it casts a shadow (the sun's cascades and the local lights'). Off for what should
    /// light up but darken nothing: a ghost, a glow card, a mesh under the floor of a cutaway.
    [Description("Whether the mesh casts a shadow.")]
    public bool CastShadows = true;

    /// Material properties set for this mesh alone (runtime, not saved): its material in a slot
    /// draws with an instance of its own carrying them (a glow, a tint, a flash), the shared
    /// material untouched. BORROWED from the manager like the material lists.
    [Hidden]
    public List<MaterialPropertyOverride>? MaterialOverrides;

    /// Changes with every set or clear, so the renderer applies them again.
    [Hidden]
    public uint MaterialOverrideVersion;

    /// The overrides as the array the render data borrows, rebuilt by extraction when the version
    /// above moves. The Beef handed the list's `Ptr` over; a `ReadOnlyMemory` needs an array, and
    /// the version is exactly the gate for when it has to be made again (every mutator bumps it).
    [Hidden]
    public MaterialPropertyOverride[]? OverrideView;

    /// The version OverrideView was built at. Nought means never.
    [Hidden]
    public uint OverrideViewVersion;

    // GPU skinning is not held here: extraction asks the system that poses the mesh for its
    // palette (Scene.FindSkinningPalette), so a mesh never points into an animator that went.

    /// Above zero switches to a coarser level sooner, each unit halving the effective screen
    /// coverage; below zero holds detail longer.
    [DisplayName("LOD Bias")]
    [Description("Positive selects coarser LODs sooner (each unit halves the effective screen coverage); negative holds detail longer.")]
    public float LodBias;

    /// Pins one level for a debug view or a cinematic. Minus one is automatic, and anything
    /// else is clamped to the chain.
    [DisplayName("Force LOD")]
    [Description("Pin one LOD level (0 = finest). -1 = automatic selection.")]
    public int ForceLod = -1;

    public MeshComponent()
    {
    }

    /// Slot zero, for runtime code that has the object rather than an id.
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

    /// NULLABLE elements, as the Beef's span of materials was: a model whose mesh names a material
    /// slot nothing resolves passes a null there, and that slot binds an EMPTY reference rather
    /// than shifting the ones after it (Diligent.Engine.Models does exactly this).
    public void SetMaterials(ReadOnlySpan<Material?> list)
    {
        if (Materials == null)
        {
            return;
        }

        Materials.Clear();
        foreach (Material? material in list)
        {
            Ref<Material> reference = new Ref<Material>(Guid.Empty);
            reference.SetDirect(material);
            Materials.Add(reference);
        }
    }

    /// Sets (or replaces) a property's value in `slot` for this mesh alone; `size` is the
    /// property's: 4 for a float, 8 for a Float2, 12 for a Float3, 16 for a Float4.
    public void SetMaterialProperty(uint slot, string name, Float4 value, uint size)
    {
        if (MaterialOverrides == null)
        {
            return;
        }

        MaterialOverrideVersion++;

        // Read, modify, WRITE BACK: the Beef walked the list by reference and edited an entry in
        // place, which a C# List does not hand out.
        for (int i = 0; i < MaterialOverrides.Count; i++)
        {
            MaterialPropertyOverride held = MaterialOverrides[i];
            if ((held.Slot == slot) && (held.Name == name))
            {
                held.Value = value;
                held.Size = size;
                MaterialOverrides[i] = held;
                return;
            }
        }

        MaterialOverrides.Add(new MaterialPropertyOverride
        {
            Slot = slot,
            Size = size,
            Value = value,

            // The Beef owned a copy of the name and freed it with the entry; a string is shared.
            Name = name,
        });
    }

    /// The value set for a property in `slot` for this mesh alone; false when none is.
    public readonly bool FindMaterialProperty(uint slot, string name, out Float4 value)
    {
        if (MaterialOverrides != null)
        {
            foreach (MaterialPropertyOverride held in MaterialOverrides)
            {
                if ((held.Slot == slot) && (held.Name == name))
                {
                    value = held.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    /// Puts a property back to the material's own value; false if it was not set.
    public bool ClearMaterialProperty(uint slot, string name)
    {
        if (MaterialOverrides == null)
        {
            return false;
        }

        for (int i = 0; i < MaterialOverrides.Count; i++)
        {
            MaterialPropertyOverride entry = MaterialOverrides[i];
            if ((entry.Slot == slot) && (entry.Name == name))
            {
                MaterialOverrides.RemoveAt(i);
                MaterialOverrideVersion++;
                return true;
            }
        }

        return false;
    }

    /// Attaches every reference to the manager's proxies. The material CACHE is deliberately
    /// left alone: extraction refreshes it from the refs once a frame, so a late cook heals
    /// without a second resolve.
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

    /// The refs serialize their identities. The direct objects and the per frame skinning
    /// state never touch disk.
    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "mesh", ref Mesh.Id);

        Materials ??= [];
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

        ar.Key("color");
        Serializing.Serialize(ar, ref Color);
        SerializeValue(ar, "visible", ref Visible);
        if ((ar.Mode == SerializeMode.Write) || (ar.Version >= 5))
        {
            SerializeValue(ar, "fade", ref Fade);
        }

        SerializeValue(ar, "lodBias", ref LodBias);
        SerializeValue(ar, "forceLod", ref ForceLod);
        if ((ar.Mode == SerializeMode.Write) || (ar.Version >= 6))
        {
            SerializeValue(ar, "castShadows", ref CastShadows);
        }
    }
}
