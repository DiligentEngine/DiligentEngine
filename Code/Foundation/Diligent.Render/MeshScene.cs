using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using static Diligent.Core.Math;

namespace Diligent.Render;

/// What a scene's meshes draw, kept between frames and changed by calls, not rebuilt from the
/// scene every frame.
///
/// It holds objects and batches. An object is one mesh at one transform, reached by a handle
/// (index and generation) its feeder keeps; its culling data sits in flat lists by index, apart
/// from the rest. A batch is every object drawing with the same mesh, the same materials, the same
/// category and the same skinned and faded flags, compared exactly. An object with material
/// overrides is a batch of one, and stays in it while it keeps overrides, whatever their values;
/// the scene keeps a copy of them. A batch keeps its mesh and materials by reference, BORROWED:
/// whoever feeds the scene keeps them alive while an object draws with them. A skinned object's
/// pose (SetPose) is its animator's palettes, BORROWED for the frame: its feeder gives it again
/// every frame the scene is drawn, before the frame's upload reads it.
///
/// Each batch owns a contiguous range of instance slots, its members packed at the front, so a
/// batch whose members are all visible draws its range directly. A batch that fills its range
/// moves to one twice the size, one that falls below a quarter moves to one half the size, and
/// freed ranges merge with their free neighbours; when free ranges pass half the slots in use,
/// Compact moves the batches down. Every record a call changes is listed once for the frame's
/// upload.
///
/// It knows nothing of the scene: its feeder turns scene changes into calls.
///
/// NOT DISPOSABLE, where the Beef had a destructor: the only thing that destructor freed was the
/// kept overrides' copied names, and a C# string carries its own lifetime, so the copy is the
/// array alone and nothing has to be given back.
public sealed class MeshScene
{
    /// No batch.
    public const uint NoBatch = 0xFFFFFFFF;

    /// The smallest range a batch is given.
    public const uint MinRange = 4;

    /// Below this many placements SetTransforms stays on the calling thread.
    public const uint ParallelPlacements = 256;

    private readonly List<ObjectState> m_objects = [];
    private readonly List<uint> m_freeObjects = [];
    private readonly List<Float4> m_spheres = [];
    private readonly List<BatchState> m_batches = [];
    private readonly List<uint> m_freeBatches = [];

    /// Shared batches by a hash of their key, each hash's batches compared exactly: finding an
    /// object's batch costs the few that share its hash, not every batch.
    private readonly Dictionary<ulong, List<uint>> m_batchesByKey = [];

    /// By first slot, none adjacent.
    private readonly List<SlotRange> m_freeRanges = [];

    private readonly List<MeshInstanceData> m_records = [];
    private readonly List<bool> m_slotChanged = [];
    private readonly List<uint> m_changed = [];

    /// Object indices whose previous world catches up next frame.
    private List<uint> m_movedThisFrame = [];
    private List<uint> m_movedLastFrame = [];

    /// By object index, the few that have them: copies of their overrides.
    private readonly Dictionary<uint, MaterialPropertyOverride[]> m_overrides = [];

    /// By object index.
    private readonly List<MeshPose> m_poses = [];

    /// The object indices with a pose.
    private readonly List<uint> m_posed = [];

    /// CasterChanges.
    private readonly List<Float4> m_casterChanges = [];

    /// WorldBoxes, by object index.
    private readonly List<AABB> m_boxes = [];

    /// Casters, by object index.
    private readonly List<byte> m_casters = [];

    /// SetTransforms' scratch.
    private readonly List<Placed> m_placed = [];

    private uint m_span;
    private uint m_liveObjects;
    private uint m_liveBatches;

    public uint ObjectCount => m_liveObjects;

    public uint BatchCount => m_liveBatches;

    /// Per object index: xyz the world centre, w the radius, negative for no object or a hidden
    /// one (never visible).
    public ReadOnlySpan<Float4> Spheres => CollectionsMarshal.AsSpan(m_spheres);

    /// Each object's world box by index, as extraction gives an item (empty when hidden or none):
    /// what shadows land on, which the cascades fit to.
    public ReadOnlySpan<AABB> WorldBoxes => CollectionsMarshal.AsSpan(m_boxes);

    /// Whether each object (by index) casts a shadow from the batches: shadows on, and a batch the
    /// batch path draws (a mesh all blended casts none). 1 or 0.
    public ReadOnlySpan<byte> Casters => CollectionsMarshal.AsSpan(m_casters);

    /// This frame's shadow casters that appeared, moved or went (since BeginFrame): each one's
    /// sphere before and after, whichever it had. Cached shadows redraw what these touch.
    public ReadOnlySpan<Float4> CasterChanges => CollectionsMarshal.AsSpan(m_casterChanges);

    /// One past the highest batch index (some below it may be free: IsBatch).
    public uint BatchIndexEnd => (uint)m_batches.Count;

    /// The objects with a pose, whose bones the frame uploads.
    public ReadOnlySpan<uint> Posed => CollectionsMarshal.AsSpan(m_posed);

    /// The instance records by slot.
    public ReadOnlySpan<MeshInstanceData> Records => CollectionsMarshal.AsSpan(m_records);

    /// The slots changed since BeginFrame, each once.
    public ReadOnlySpan<uint> ChangedSlots => CollectionsMarshal.AsSpan(m_changed);

    /// The slots the ranges span (in use and free).
    public uint SlotSpan => m_span;

    /// Free slots inside the span, in ranges no batch holds.
    public uint FreeSlots
    {
        get
        {
            uint free = 0;
            foreach (SlotRange range in m_freeRanges)
            {
                free += range.Count;
            }

            return free;
        }
    }

    /// Whether any of a batch's slots draws in `category` (an unset slot draws as slot 0), as
    /// extraction splits a mesh into an item per category its slots draw in.
    public static bool BatchDrawsIn(MeshBatchView batch, ushort category)
    {
        ReadOnlySpan<Material?> materials = batch.Materials.Span;
        Material? first = materials.IsEmpty ? null : materials[0];
        float fade = batch.Faded ? 1.0f : 0.0f;
        foreach (Material? slot in materials)
        {
            if (RenderCategories.MeshSlotCategory(slot ?? first, fade) == category)
            {
                return true;
            }
        }

        return materials.IsEmpty && (category == batch.Category);
    }

    /// Whether a batch's slots draw in more than one category (a pane's glass blended, its frame
    /// opaque): each category's draw then takes only its own slots' submeshes.
    public static bool BatchSplitsCategories(MeshBatchView batch)
    {
        ReadOnlySpan<Material?> materials = batch.Materials.Span;
        Material? first = materials.IsEmpty ? null : materials[0];
        float fade = batch.Faded ? 1.0f : 0.0f;
        foreach (Material? slot in materials)
        {
            if (RenderCategories.MeshSlotCategory(slot ?? first, fade) != batch.Category)
            {
                return true;
            }
        }

        return false;
    }

    /// Whether the batch path draws a batch's members (the camera views' opaque and masked plain
    /// meshes, faded or not, with overrides of their own or not, and the opaque and masked slots of
    /// a mesh split by category), skinned or not. The item path draws everything else (a split
    /// mesh's blended slots among it), and leaves out exactly the items DrawnFromMeshScene names, so
    /// nothing is drawn twice or missed.
    public static bool BatchPathDraws(MeshBatchView batch) =>
        BatchDrawsIn(batch, RenderCategories.Opaque)
        || BatchDrawsIn(batch, RenderCategories.Masked);

    /// The same, asked of an extracted item: a plain mesh's item (or one category's item of a split
    /// mesh) drawn opaque or masked.
    public static bool DrawnFromMeshScene(RenderData? item)
    {
        if ((item == null) || (item.Kind != RenderDataKind.Mesh))
        {
            return false;
        }

        MeshRenderData mesh = (MeshRenderData)item;
        return !mesh.MultiMesh
            && ((mesh.Category == RenderCategories.Opaque)
                || (mesh.Category == RenderCategories.Masked));
    }

    // ---- changes ----

    /// Adds an object; a null mesh or no material is refused (an unassigned handle).
    public MeshObjectHandle Add(MeshObjectDescription description, Float4x4 world, AABB localBounds)
    {
        if ((description.Mesh == null) || description.Materials.IsEmpty)
        {
            return new MeshObjectHandle();
        }

        uint index;
        if (m_freeObjects.Count != 0)
        {
            index = m_freeObjects[^1];
            m_freeObjects.RemoveAt(m_freeObjects.Count - 1);
        }
        else
        {
            index = (uint)m_objects.Count;
            m_objects.Add(new ObjectState());
            m_spheres.Add(new Float4(0.0f, 0.0f, 0.0f, -1.0f));
            m_poses.Add(new MeshPose());
            m_boxes.Add(AABB.Empty());
            m_casters.Add(0);
        }

        ref ObjectState state = ref ObjectAt(index);
        state.Alive = true;
        state.Visible = true;
        state.World = world;
        state.LocalBounds = localBounds;
        KeepDescription(index, description);
        state.Tint = description.Color;
        m_liveObjects++;
        Join(index, FindOrMakeBatch(description, index));
        UpdateSphere(index);
        return new MeshObjectHandle(index, ObjectAt(index).Generation);
    }

    /// Moves an object: its culling data and its record. The record's previous world is the world
    /// it had, and catches up at the next BeginFrame.
    public void SetTransform(MeshObjectHandle handle, Float4x4 world, AABB localBounds)
    {
        if (!Live(handle))
        {
            return;
        }

        ref ObjectState state = ref ObjectAt(handle.Index);
        Float4x4 previous = state.World;
        state.World = world;
        state.LocalBounds = localBounds;
        UpdateSphere(handle.Index);
        WriteRecord(handle.Index, previous);

        // Its previous world catches up next frame.
        m_movedThisFrame.Add(handle.Index);
    }

    /// The same for many objects at once (a frame's moved and skinned meshes), each object at most
    /// once: the per-object work runs across the job system when there is enough of it. Each job
    /// writes only its own object's state, sphere, box, caster flag, record and changed mark (an
    /// object's slot is its own); the lists every object shares (the changed slots, the caster
    /// changes, the moved) are appended afterwards on the calling thread, in placement order.
    ///
    /// The placements span cannot be handed to a job, a ref struct not being allowed in a closure,
    /// so the pointer and length travel instead, as GpuInstanceBuffer's staging does.
    public unsafe void SetTransforms(ReadOnlySpan<MeshPlacement> placements)
    {
        int count = placements.Length;
        CollectionsMarshal.SetCount(m_placed, count);
        if ((count >= (int)ParallelPlacements) && GlobalJobSystem.Has)
        {
            MeshPlacement* source = (MeshPlacement*)Unsafe.AsPointer(
                ref MemoryMarshal.GetReference(placements));
            GlobalJobSystem.Current!.ParallelFor(count,
                k => PlaceOne(source[k], ref CollectionsMarshal.AsSpan(m_placed)[k]));
        }
        else
        {
            Span<Placed> placed = CollectionsMarshal.AsSpan(m_placed);
            for (int k = 0; k < count; k++)
            {
                PlaceOne(placements[k], ref placed[k]);
            }
        }

        foreach (Placed placed in m_placed)
        {
            if (!placed.Live)
            {
                continue;
            }

            if (!placed.WasMarked)
            {
                m_changed.Add(placed.Slot);
            }

            NoteCasterChange(placed.Caster, placed.Before, m_spheres[(int)placed.Index]);
            m_movedThisFrame.Add(placed.Index);
        }
    }

    /// Anything but the transform; may move the object to another batch. A description that
    /// changes nothing does nothing.
    public void Set(MeshObjectHandle handle, MeshObjectDescription description)
    {
        if (!Live(handle) || (description.Mesh == null) || description.Materials.IsEmpty)
        {
            return;
        }

        ref ObjectState state = ref ObjectAt(handle.Index);
        BatchState current = m_batches[(int)state.Batch];

        // An object with overrides stays in its own batch while it keeps them; one without stays in
        // its shared one.
        bool alone = !description.Overrides.IsEmpty;
        bool sameBatch = (alone
            ? (current.Alone == handle.Index)
            : (current.Alone == MeshObjectHandle.None)) && SameKey(current, description);
        bool sameRecord = state.Tint.Equals(description.Color);
        bool wasCaster = CastsFromBatches(handle.Index);
        KeepDescription(handle.Index, description);
        state.Tint = description.Color;
        if (!sameBatch)
        {
            Leave(handle.Index);

            // Writes its record in its new slot.
            Join(handle.Index, FindOrMakeBatch(description, handle.Index));
        }
        else if (!sameRecord)
        {
            WriteRecord(handle.Index,
                m_records[(int)(current.FirstSlot + state.Member)].PrevWorld);
        }

        // A caster no longer (a material gone to glass, shadows turned off), or newly one: its
        // shadow leaves or comes.
        bool isCaster = CastsFromBatches(handle.Index);
        m_casters[(int)handle.Index] = (byte)(isCaster ? 1 : 0);
        if (wasCaster != isCaster)
        {
            Float4 none = new Float4(0.0f, 0.0f, 0.0f, -1.0f);
            Float4 sphere = m_spheres[(int)handle.Index];
            NoteCasterChange(true, wasCaster ? sphere : none, isCaster ? sphere : none);
        }
    }

    /// Its entity's effective activity: a hidden object keeps its batch and its slot, and is
    /// culled always.
    public void SetVisible(MeshObjectHandle handle, bool visible)
    {
        if (!Live(handle) || (ObjectAt(handle.Index).Visible == visible))
        {
            return;
        }

        ObjectAt(handle.Index).Visible = visible;
        UpdateSphere(handle.Index);
    }

    /// A skinned object's pose, given every frame it is drawn (its palettes are the frame's); an
    /// empty pose takes it off the posed list. A stale handle poses nothing.
    public void SetPose(MeshObjectHandle handle, MeshPose pose)
    {
        if (!Live(handle))
        {
            return;
        }

        ref MeshPose kept = ref CollectionsMarshal.AsSpan(m_poses)[(int)handle.Index];
        bool was = !kept.Current.IsEmpty;
        bool posed = !pose.Current.IsEmpty && (pose.BoneCount > 0);
        kept = posed ? pose : new MeshPose();
        if (posed && !was)
        {
            m_posed.Add(handle.Index);
        }
        else if (!posed && was)
        {
            int at = m_posed.IndexOf(handle.Index);
            if (at >= 0)
            {
                // The last takes its place, as Beef's RemoveAtFast does.
                m_posed[at] = m_posed[^1];
                m_posed.RemoveAt(m_posed.Count - 1);
            }
        }
    }

    public void Remove(MeshObjectHandle handle)
    {
        if (!Live(handle))
        {
            return;
        }

        bool caster = CastsFromBatches(handle.Index);
        Float4 before = m_spheres[(int)handle.Index];
        Leave(handle.Index);

        // Off the posed list, while the handle still names it.
        SetPose(handle, new MeshPose());
        ref ObjectState state = ref ObjectAt(handle.Index);
        state.Alive = false;
        state.Generation++;
        state.Description = new MeshObjectDescription();
        _ = m_overrides.Remove(handle.Index);
        m_spheres[(int)handle.Index] = new Float4(0.0f, 0.0f, 0.0f, -1.0f);
        m_boxes[(int)handle.Index] = AABB.Empty();
        m_casters[(int)handle.Index] = 0;

        // Its shadow leaves.
        NoteCasterChange(caster, before, m_spheres[(int)handle.Index]);
        m_freeObjects.Add(handle.Index);
        m_liveObjects--;
    }

    /// A frame begins: the objects moved in the last one have their previous world caught up
    /// (their records are listed once more), and the changed list starts empty.
    public void BeginFrame()
    {
        // Last frame's, read by last frame's shadows.
        m_casterChanges.Clear();
        foreach (uint slot in m_changed)
        {
            if (slot < (uint)m_slotChanged.Count)
            {
                m_slotChanged[(int)slot] = false;
            }
        }

        m_changed.Clear();
        (m_movedThisFrame, m_movedLastFrame) = (m_movedLastFrame, m_movedThisFrame);
        m_movedThisFrame.Clear();

        // Last frame's moves: the record's previous world catches up to its world, so the motion
        // vector is nought again once the object rests.
        foreach (uint index in m_movedLastFrame)
        {
            if ((index < (uint)m_objects.Count) && ObjectAt(index).Alive)
            {
                WriteRecord(index, ObjectAt(index).World);
            }
        }
    }

    // ---- reads ----

    public bool IsValid(MeshObjectHandle handle) => Live(handle);

    public uint BatchOf(MeshObjectHandle handle) =>
        Live(handle) ? ObjectAt(handle.Index).Batch : NoBatch;

    public uint SlotOf(MeshObjectHandle handle)
    {
        if (!Live(handle))
        {
            return InstanceTable.NoSlot;
        }

        ref readonly ObjectState state = ref ObjectAt(handle.Index);
        return m_batches[(int)state.Batch].FirstSlot + state.Member;
    }

    public bool IsBatch(uint batch) =>
        (batch < (uint)m_batches.Count) && m_batches[(int)batch].Alive;

    /// An object's pose this frame (SetPose): empty when it has none.
    public MeshPose Pose(uint objectIndex) => m_poses[(int)objectIndex];

    /// What an object was described with (its materials are not kept: see the batch; its overrides
    /// read the scene's own copy, valid until the object is next set or removed).
    public MeshObjectDescription Description(uint objectIndex) =>
        m_objects[(int)objectIndex].Description;

    /// The same without the copy, for the per member loops: good until an object is added.
    internal ref readonly MeshObjectDescription DescriptionAt(uint objectIndex) =>
        ref ObjectAt(objectIndex).Description;

    public MeshBatchView Batch(uint batch)
    {
        if (!IsBatch(batch))
        {
            return new MeshBatchView();
        }

        BatchState state = m_batches[(int)batch];
        return new MeshBatchView(state.Mesh, state.Materials, state.Category, state.Skinned,
            state.Faded, state.Alone != MeshObjectHandle.None, state.FirstSlot,
            (uint)state.Members.Count, state.Capacity);
    }

    /// The object index at each of a batch's member slots, in slot order.
    public ReadOnlySpan<uint> BatchMembers(uint batch) =>
        IsBatch(batch) ? CollectionsMarshal.AsSpan(m_batches[(int)batch].Members) : default;

    /// Moves every batch down to close the free ranges, in slot order, when the free slots pass
    /// half the slots in use. True when it moved any.
    public bool Compact()
    {
        uint free = FreeSlots;
        if ((free == 0) || ((free * 2) <= (m_span - free)))
        {
            return false;
        }

        // The live batches in slot order, each moved down to the end of the one before it: a move
        // goes only down, so the records are copied front to back without overwriting one not yet
        // read.
        List<uint> order = [];
        for (uint b = 0; b < (uint)m_batches.Count; b++)
        {
            if (m_batches[(int)b].Alive)
            {
                order.Add(b);
            }
        }

        order.Sort((lhs, rhs) =>
            m_batches[(int)lhs].FirstSlot.CompareTo(m_batches[(int)rhs].FirstSlot));
        uint cursor = 0;
        foreach (uint b in order)
        {
            BatchState batch = m_batches[(int)b];
            if (batch.FirstSlot != cursor)
            {
                for (uint k = 0; k < (uint)batch.Members.Count; k++)
                {
                    m_records[(int)(cursor + k)] = m_records[(int)(batch.FirstSlot + k)];
                    MarkSlot(cursor + k);
                }

                batch.FirstSlot = cursor;
            }

            cursor += batch.Capacity;
        }

        m_freeRanges.Clear();
        m_span = cursor;
        CollectionsMarshal.SetCount(m_records, (int)m_span);
        CollectionsMarshal.SetCount(m_slotChanged, (int)m_span);

        // A slot listed as changed past the new span names nothing now.
        int kept = 0;
        for (int i = 0; i < m_changed.Count; i++)
        {
            if (m_changed[i] < m_span)
            {
                m_changed[kept++] = m_changed[i];
            }
        }

        CollectionsMarshal.SetCount(m_changed, kept);
        return true;
    }

    // ---- inside ----

    private ref ObjectState ObjectAt(uint index) =>
        ref CollectionsMarshal.AsSpan(m_objects)[(int)index];

    private bool Live(MeshObjectHandle handle)
    {
        if (handle.Index >= (uint)m_objects.Count)
        {
            return false;
        }

        ref readonly ObjectState state = ref ObjectAt(handle.Index);
        return state.Alive && (state.Generation == handle.Generation);
    }

    /// Whether `description` draws in `batch`: the same mesh, the same material in every slot, the
    /// same category and the same skinned and faded flags, compared exactly.
    private static bool SameKey(BatchState batch, MeshObjectDescription description)
    {
        ReadOnlySpan<Material?> materials = description.Materials.Span;
        if (!ReferenceEquals(batch.Mesh, description.Mesh)
            || (batch.Category != description.Category)
            || (batch.Skinned != description.Skinned)
            || (batch.Faded != (description.Fade > 0.0f))
            || (batch.Materials.Length != materials.Length))
        {
            return false;
        }

        for (int i = 0; i < batch.Materials.Length; i++)
        {
            if (!ReferenceEquals(batch.Materials[i], materials[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// A hash of what a batch is chosen by, over the mesh's and the materials' Uids: a reference
    /// can be handed to another mesh once its own is collected.
    private static ulong HashKey(MeshObjectDescription description)
    {
        Span<ulong> words = stackalloc ulong[3];
        words[0] = description.Mesh!.Uid;
        ulong hash = Hashing.HashBytes(MemoryMarshal.AsBytes(words[..1]));
        words[0] = description.Category;
        words[1] = description.Skinned ? 1UL : 0UL;
        words[2] = (description.Fade > 0.0f) ? 1UL : 0UL;
        hash = Hashing.HashBytes(MemoryMarshal.AsBytes(words), hash);
        foreach (Material? material in description.Materials.Span)
        {
            words[0] = (material != null) ? material.Uid : 0UL;
            hash = Hashing.HashBytes(MemoryMarshal.AsBytes(words[..1]), hash);
        }

        return hash;
    }

    private uint FindOrMakeBatch(MeshObjectDescription description, uint objectIndex)
    {
        ulong hash = HashKey(description);
        if (description.Overrides.IsEmpty
            && m_batchesByKey.TryGetValue(hash, out List<uint>? candidates))
        {
            foreach (uint candidate in candidates)
            {
                if (SameKey(m_batches[(int)candidate], description))
                {
                    return candidate;
                }
            }
        }

        uint b;
        BatchState batch;
        if (m_freeBatches.Count != 0)
        {
            b = m_freeBatches[^1];
            m_freeBatches.RemoveAt(m_freeBatches.Count - 1);
            batch = m_batches[(int)b];
        }
        else
        {
            b = (uint)m_batches.Count;
            batch = new BatchState();
            m_batches.Add(batch);
        }

        batch.Alive = true;
        batch.Mesh = description.Mesh;

        // The Beef reused the batch's own list. A C# struct cannot hold a span, so a batch view
        // carries ReadOnlyMemory and the batch keeps an array of its own, made when it is.
        batch.Materials = description.Materials.ToArray();
        batch.Category = description.Category;
        batch.Skinned = description.Skinned;
        batch.Faded = description.Fade > 0.0f;
        batch.Alone = !description.Overrides.IsEmpty ? objectIndex : MeshObjectHandle.None;
        batch.Key = hash;
        batch.FirstSlot = 0;
        batch.Capacity = 0;
        batch.Members.Clear();
        m_liveBatches++;
        if (batch.Alone == MeshObjectHandle.None)
        {
            if (m_batchesByKey.TryGetValue(hash, out List<uint>? listed))
            {
                listed.Add(b);
            }
            else
            {
                m_batchesByKey[hash] = [b];
            }
        }

        return b;
    }

    /// Keeps an object's description: not its materials (the batch holds them), and its overrides
    /// as a copy of its own, since the caller's array is borrowed (a component's list can move).
    ///
    /// The Beef copied each override's name as well, the owner freeing its own. A C# string needs
    /// no copy, so the array copy is the whole of it.
    private void KeepDescription(uint objectIndex, MeshObjectDescription description)
    {
        ref ObjectState state = ref ObjectAt(objectIndex);
        state.Description = description;
        state.Description.Materials = default;
        state.Description.Overrides = default;

        // The copy is made before the old one is dropped: the array may be the scene's own.
        MaterialPropertyOverride[]? copy =
            description.Overrides.IsEmpty ? null : description.Overrides.ToArray();
        _ = m_overrides.Remove(objectIndex);
        if (copy != null)
        {
            m_overrides[objectIndex] = copy;
            state.Description.Overrides = copy;
        }
    }

    private void Join(uint objectIndex, uint b)
    {
        BatchState batch = m_batches[(int)b];
        if ((uint)batch.Members.Count == batch.Capacity)
        {
            Resize(b, System.Math.Max(MinRange, batch.Capacity * 2));
        }

        ref ObjectState state = ref ObjectAt(objectIndex);
        state.Batch = b;
        state.Member = (uint)batch.Members.Count;
        batch.Members.Add(objectIndex);

        // A new place: no motion on its first frame.
        WriteRecord(objectIndex, state.World);
    }

    private void Leave(uint objectIndex)
    {
        ref ObjectState state = ref ObjectAt(objectIndex);
        uint b = state.Batch;
        if (b == NoBatch)
        {
            return;
        }

        BatchState batch = m_batches[(int)b];
        uint member = state.Member;
        uint last = (uint)batch.Members.Count - 1;
        if (member != last)
        {
            // The last member fills the hole, its record with it: the members stay packed.
            uint moved = batch.Members[(int)last];
            batch.Members[(int)member] = moved;
            ObjectAt(moved).Member = member;
            m_records[(int)(batch.FirstSlot + member)] =
                m_records[(int)(batch.FirstSlot + last)];
            MarkSlot(batch.FirstSlot + member);
        }

        batch.Members.RemoveAt(batch.Members.Count - 1);
        state.Batch = NoBatch;
        if (batch.Members.Count == 0)
        {
            GiveRange(batch.FirstSlot, batch.Capacity);
            if ((batch.Alone == MeshObjectHandle.None)
                && m_batchesByKey.TryGetValue(batch.Key, out List<uint>? candidates))
            {
                _ = candidates.Remove(b);
                if (candidates.Count == 0)
                {
                    _ = m_batchesByKey.Remove(batch.Key);
                }
            }

            batch.Reset();
            m_freeBatches.Add(b);
            m_liveBatches--;
            return;
        }

        if ((batch.Capacity > MinRange) && ((uint)batch.Members.Count < (batch.Capacity / 4)))
        {
            Resize(b, System.Math.Max(MinRange, batch.Capacity / 2));
        }
    }

    private void Resize(uint b, uint capacity)
    {
        // Before the old range is given back: they never overlap.
        uint first = TakeRange(capacity);
        BatchState batch = m_batches[(int)b];
        for (uint k = 0; k < (uint)batch.Members.Count; k++)
        {
            m_records[(int)(first + k)] = m_records[(int)(batch.FirstSlot + k)];
            MarkSlot(first + k);
        }

        if (batch.Capacity > 0)
        {
            GiveRange(batch.FirstSlot, batch.Capacity);
        }

        batch.FirstSlot = first;
        batch.Capacity = capacity;
    }

    private uint TakeRange(uint count)
    {
        Span<SlotRange> ranges = CollectionsMarshal.AsSpan(m_freeRanges);
        for (int i = 0; i < ranges.Length; i++)
        {
            if (ranges[i].Count >= count)
            {
                uint taken = ranges[i].First;
                ranges[i].First += count;
                ranges[i].Count -= count;
                if (ranges[i].Count == 0)
                {
                    m_freeRanges.RemoveAt(i);
                }

                return taken;
            }
        }

        uint first = m_span;
        m_span += count;

        // SetCount leaves the new elements holding whatever the array did, where Beef's Resize
        // takes the value to fill with, so the tail is written.
        int wasRecords = m_records.Count;
        CollectionsMarshal.SetCount(m_records, (int)m_span);
        CollectionsMarshal.AsSpan(m_records)[wasRecords..].Fill(new MeshInstanceData());
        int wasChanged = m_slotChanged.Count;
        CollectionsMarshal.SetCount(m_slotChanged, (int)m_span);
        CollectionsMarshal.AsSpan(m_slotChanged)[wasChanged..].Clear();
        return first;
    }

    private void GiveRange(uint first, uint count)
    {
        if (count == 0)
        {
            return;
        }

        // Kept in slot order, merged with a free neighbour on either side.
        int at = 0;
        while ((at < m_freeRanges.Count) && (m_freeRanges[at].First < first))
        {
            at++;
        }

        m_freeRanges.Insert(at, new SlotRange(first, count));
        Span<SlotRange> ranges = CollectionsMarshal.AsSpan(m_freeRanges);
        if (((at + 1) < ranges.Length)
            && ((ranges[at].First + ranges[at].Count) == ranges[at + 1].First))
        {
            ranges[at].Count += ranges[at + 1].Count;
            m_freeRanges.RemoveAt(at + 1);
            ranges = CollectionsMarshal.AsSpan(m_freeRanges);
        }

        if ((at > 0) && ((ranges[at - 1].First + ranges[at - 1].Count) == ranges[at].First))
        {
            ranges[at - 1].Count += ranges[at].Count;
            m_freeRanges.RemoveAt(at);
        }
    }

    private void WriteRecord(uint objectIndex, Float4x4 previousWorld)
    {
        ref readonly ObjectState state = ref ObjectAt(objectIndex);
        uint slot = m_batches[(int)state.Batch].FirstSlot + state.Member;
        m_records[(int)slot] = new MeshInstanceData(state.World, previousWorld, state.Tint);
        MarkSlot(slot);
    }

    /// SetTransforms' work for one placement: the object's world, bounds and record, and what the
    /// shared lists need of it after.
    private void PlaceOne(MeshPlacement placement, ref Placed placed)
    {
        placed.Live = Live(placement.Object);
        if (!placed.Live)
        {
            return;
        }

        uint index = placement.Object.Index;
        ref ObjectState state = ref ObjectAt(index);
        Float4x4 previous = state.World;
        state.World = placement.World;
        state.LocalBounds = placement.LocalBounds;
        placed.Index = index;
        placed.Before = m_spheres[(int)index];
        placed.Caster = ComputeBounds(index);
        placed.Slot = m_batches[(int)state.Batch].FirstSlot + state.Member;

        // Through spans, not the list indexer: its setter also bumps a version counter the whole
        // list shares, which the Beef's List had nothing of. Each job still writes its own slot
        // alone.
        CollectionsMarshal.AsSpan(m_records)[(int)placed.Slot] =
            new MeshInstanceData(state.World, previous, state.Tint);
        Span<bool> marks = CollectionsMarshal.AsSpan(m_slotChanged);
        placed.WasMarked = marks[(int)placed.Slot];
        marks[(int)placed.Slot] = true;
    }

    private void MarkSlot(uint slot)
    {
        if (!m_slotChanged[(int)slot])
        {
            m_slotChanged[(int)slot] = true;
            m_changed.Add(slot);
        }
    }

    /// The world sphere's radius, as extraction measures it: the local box's half diagonal by the
    /// world's largest axis scale.
    private static float SphereRadius(AABB local, Float4x4 world)
    {
        float sx = Length(new Float3(world.M[0][0], world.M[0][1], world.M[0][2]));
        float sy = Length(new Float3(world.M[1][0], world.M[1][1], world.M[1][2]));
        float sz = Length(new Float3(world.M[2][0], world.M[2][1], world.M[2][2]));
        return Length(local.Extents()) * Max(sx, Max(sy, sz));
    }

    private void UpdateSphere(uint objectIndex)
    {
        Float4 before = m_spheres[(int)objectIndex];
        bool caster = ComputeBounds(objectIndex);
        NoteCasterChange(caster, before, m_spheres[(int)objectIndex]);
    }

    /// An object's sphere, box and caster flag from its world and bounds; whether it casts. It
    /// writes the object's own entries alone, so objects apart may be computed at once.
    private bool ComputeBounds(uint objectIndex)
    {
        // Through spans, as PlaceOne's writes are and for the same reason.
        int at = (int)objectIndex;
        Span<Float4> spheres = CollectionsMarshal.AsSpan(m_spheres);
        Span<AABB> boxes = CollectionsMarshal.AsSpan(m_boxes);
        ref readonly ObjectState state = ref ObjectAt(objectIndex);
        if (!state.Alive || !state.Visible)
        {
            spheres[at] = new Float4(0.0f, 0.0f, 0.0f, -1.0f);
            boxes[at] = AABB.Empty();
        }
        else
        {
            Float3 center = TransformPoint(state.LocalBounds.Center(), state.World);
            spheres[at] = new Float4(center, SphereRadius(state.LocalBounds, state.World));
            boxes[at] = TransformAABB(state.LocalBounds, state.World);
        }

        bool caster = CastsFromBatches(objectIndex);
        CollectionsMarshal.AsSpan(m_casters)[at] = (byte)(caster ? 1 : 0);
        return caster;
    }

    /// Whether an object casts a shadow from the batches: alive, in a batch the batch path draws,
    /// and described as a caster.
    private bool CastsFromBatches(uint objectIndex)
    {
        ref readonly ObjectState state = ref ObjectAt(objectIndex);
        return state.Alive && (state.Batch != NoBatch) && state.Description.CastShadows
            && BatchPathDraws(Batch(state.Batch));
    }

    /// Lists a caster's sphere before and after a change, whichever it had, when they differ.
    private void NoteCasterChange(bool caster, Float4 before, Float4 after)
    {
        if (!caster || ((before.X == after.X) && (before.Y == after.Y) && (before.Z == after.Z)
            && (before.W == after.W)))
        {
            return;
        }

        if (before.W >= 0.0f)
        {
            // Where it was: its old shadow leaves the cache.
            m_casterChanges.Add(before);
        }

        if (after.W >= 0.0f)
        {
            m_casterChanges.Add(after);
        }
    }

    private struct ObjectState
    {
        public uint Generation = 0;
        public bool Alive = false;
        public bool Visible = true;
        public uint Batch = NoBatch;

        /// Its place in the batch's members.
        public uint Member = 0;

        public Float4x4 World = Float4x4.Identity();
        public AABB LocalBounds = new AABB();
        public Color Tint = new Color(1.0f, 1.0f, 1.0f, 1.0f);

        /// Its materials are not kept (the batch holds them); its overrides read the scene's own
        /// copy (m_overrides).
        public MeshObjectDescription Description = new MeshObjectDescription();

        public ObjectState()
        {
        }
    }

    /// SetTransforms' per-object state between its parallel and serial halves.
    private struct Placed
    {
        public Float4 Before;
        public uint Index;
        public uint Slot;
        public bool Live;
        public bool Caster;
        public bool WasMarked;
    }

    private struct SlotRange
    {
        public uint First;
        public uint Count;

        public SlotRange(uint first, uint count)
        {
            First = first;
            Count = count;
        }
    }

    /// Kept when its batch empties and handed to the next batch made, its lists with it.
    private sealed class BatchState
    {
        public bool Alive;
        public StaticMesh? Mesh;
        public Material?[] Materials = [];
        public ushort Category = RenderCategories.Opaque;
        public bool Skinned;
        public bool Faded;

        /// An object with overrides: its batch alone.
        public uint Alone = MeshObjectHandle.None;

        /// The hash of its key, which it is listed under while shared.
        public ulong Key;

        public uint FirstSlot;
        public uint Capacity;

        /// Object indices, in slot order.
        public List<uint> Members { get; } = [];

        public void Reset()
        {
            Alive = false;
            Mesh = null;
            Materials = [];
            Category = RenderCategories.Opaque;
            Skinned = false;
            Faded = false;
            Alone = MeshObjectHandle.None;
            Key = 0;
            FirstSlot = 0;
            Capacity = 0;
            Members.Clear();
        }
    }
}
