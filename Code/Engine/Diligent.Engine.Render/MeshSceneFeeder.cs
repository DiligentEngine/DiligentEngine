using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Render;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Math;
using static Diligent.Profiling.GlobalProfiler;

namespace Diligent.Engine.Render;

/// Keeps a MeshScene in step with a scene's mesh components.
///
/// Once a frame, where extraction runs, it turns what changed into calls: the mesh manager's
/// marks (a component added, written, read in or set by a script) and removals, the scene's
/// moved list and its activity list, the palette sources' posed meshes, and the few meshes that
/// change every frame (a skinned mesh's posed bounds and its pose, its animator's palettes for the
/// frame). A mesh at rest costs it nothing. What it gives an object is what
/// extraction gives the mesh's item (RenderExtract.FillMeshRenderData): the same world sphere,
/// mesh, materials, category, colour, fade and material properties of its own.
///
/// The mesh scene borrows each object's mesh and materials; they are the components' own, kept
/// alive by whoever keeps the components'. Its overrides it copies.
///
/// DISPOSE IT: the Beef's destructor gave the scene's change lists back and turned the manager's
/// marking off, and a C# finalizer may not touch other managed objects.
public sealed class MeshSceneFeeder : IDisposable
{
    private readonly Scene m_scene;
    private readonly MeshScene m_meshes;
    private readonly ChangeListId m_moved;
    private readonly ChangeListId m_activity;

    /// By entity index.
    private readonly List<Held> m_held = [];

    /// Their posed bounds change every frame.
    private readonly List<EntityHandle> m_skinned = [];

    /// By entity index, the entity m_pending lists there: each is listed once.
    private readonly List<EntityHandle> m_pendingOf = [];

    /// ItemMeshes.
    private readonly List<EntityHandle> m_itemMeshes = [];

    /// Scratch: a description's materials, as the ARRAY the description borrows (the Beef handed
    /// a span over its scratch list). Reused across calls, since the mesh scene copies what it
    /// keeps; m_slotCount is how much of it the current description names.
    private Material?[] m_slots = [];
    private int m_slotCount;

    /// Scratch: this sync's placements, and their new places and poses, by placement.
    private readonly List<Placing> m_toPlace = [];
    private readonly List<MeshPlacement> m_placements = [];
    private readonly List<MeshPose> m_poses = [];

    /// A mesh not resolved yet (a late cook, an async load): tried again each frame. Swapped with
    /// the retry list each sync, so neither is readonly.
    private List<EntityHandle> m_pending = [];

    /// The pending list a sync walks while the next one fills.
    private List<EntityHandle> m_retrying = [];

    /// What the scene's references resolve through (optional). BORROWED.
    private ResourceManager? m_resources;

    /// The resources' product generation the meshes were last described at.
    private ulong m_productGeneration;

    /// The manager it last started on; its marking is on while it is fed.
    private MeshComponentManager? m_manager;

    private ulong m_syncSerial;

    /// The scene's SkinningPaletteVersion when last asked.
    private ulong m_posedVersion;

    private bool m_disposed;

    /// All are BORROWED and must outlive the feeder. `resources` (optional) is what the scene's
    /// references resolve through: when its product generation moves (a reload, a late load, an
    /// eviction), the next Sync describes every mesh again, since a product swapped behind a
    /// reference marks no component.
    public MeshSceneFeeder(Scene scene, MeshScene meshes, ResourceManager? resources = null)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(meshes);

        m_scene = scene;
        m_meshes = meshes;
        m_resources = resources;
        m_moved = scene.AddMovedList();
        m_activity = scene.AddActivityList();
    }

    /// The meshes with a slot the mesh scene does not draw (a blended one): their items are still
    /// extracted each frame (RenderExtract.ExtractMeshItemsInto), for depth order against sprites
    /// and particles.
    public ReadOnlySpan<EntityHandle> ItemMeshes => CollectionsMarshal.AsSpan(m_itemMeshes);

    /// The meshes waiting for their mesh to resolve, each listed once.
    public int PendingCount => m_pending.Count;

    /// Brings the mesh scene up to date, once a frame after the scene's transforms are current.
    /// The first call, or the first after the scene gains a mesh manager, adds every mesh.
    public void Sync()
    {
        MeshComponentManager? manager = m_scene.GetSystem<MeshComponentManager>();
        if (manager == null)
        {
            return;
        }

        if (!ReferenceEquals(manager, m_manager))
        {
            Start(manager);
            return;
        }

        // Each mesh is placed once a sync: one placed when described is not placed again below (a
        // second placement would take its new world as the previous one, and lose its motion).
        m_syncSerial++;

        // Removals first: a component removed and added again is in both lists, dropped then added;
        // and an entity whose index was taken by another is dropped before the other is described.
        foreach (EntityHandle entity in manager.Removed())
        {
            Drop(entity);
        }

        // A product swapped behind a reference (a reload, a late load) marks no component: when
        // the resources say any product changed, every mesh is described again, on that frame
        // alone.
        if ((m_resources != null) && (m_resources.ProductGeneration != m_productGeneration))
        {
            m_productGeneration = m_resources.ProductGeneration;
            manager.ForEachUnmarked((ref MeshComponent component, EntityHandle entity) =>
                AddOrSet(entity, ref component));
        }

        using (ProfileScope("MeshFeed.Marked"))
        {
            foreach (EntityHandle entity in manager.Marked())
            {
                ref MeshComponent component = ref manager.EditUnmarked(entity);
                if (!Unsafe.IsNullRef(ref component))
                {
                    AddOrSet(entity, ref component);
                }
            }
        }

        // An animator that starts or stops posing a mesh writes nothing of the mesh's: when any
        // palette source says the meshes it poses changed, each mesh whose being posed differs from
        // its description is described again.
        ulong posedVersion = m_scene.SkinningPaletteVersion();
        if (posedVersion != m_posedVersion)
        {
            m_posedVersion = posedVersion;
            for (int i = 0; i < m_held.Count; i++)
            {
                EntityHandle entity = m_held[i].Entity;
                if (!entity.IsAssigned || !m_scene.IsValid(entity))
                {
                    continue;
                }

                ref MeshComponent component = ref manager.EditUnmarked(entity);
                if (!Unsafe.IsNullRef(ref component) && (IsSkinned(entity) != m_held[i].Skinned))
                {
                    AddOrSet(entity, ref component);
                }
            }
        }

        // The frame's moved meshes and every skinned one (its posed bounds follow its pose, which
        // changes every frame), each once, placed together.
        using (ProfileScope("MeshFeed.Place"))
        {
            m_toPlace.Clear();
            foreach (EntityHandle entity in m_scene.Moved(m_moved))
            {
                if (!m_scene.IsValid(entity))
                {
                    continue;
                }

                ref MeshComponent component = ref manager.EditUnmarked(entity);
                if (!Unsafe.IsNullRef(ref component))
                {
                    ToPlace(entity, ref component);
                }
            }

            int kept = 0;
            for (int i = 0; i < m_skinned.Count; i++)
            {
                EntityHandle entity = m_skinned[i];
                if (!m_scene.IsValid(entity))
                {
                    continue;
                }

                ref MeshComponent component = ref manager.EditUnmarked(entity);
                if (Unsafe.IsNullRef(ref component))
                {
                    continue;
                }

                ref Held held = ref Find(entity);

                // No longer skinned, or gone: off the list.
                if (Unsafe.IsNullRef(ref held) || !held.Skinned)
                {
                    continue;
                }

                ToPlace(entity, ref component);
                m_skinned[kept++] = entity;
            }

            if (kept < m_skinned.Count)
            {
                m_skinned.RemoveRange(kept, m_skinned.Count - kept);
            }

            PlaceAll();
        }

        foreach (EntityHandle entity in m_scene.ActivityChanged(m_activity))
        {
            if (!m_scene.IsValid(entity))
            {
                continue;
            }

            ref MeshComponent component = ref manager.EditUnmarked(entity);
            if (Unsafe.IsNullRef(ref component))
            {
                continue;
            }

            ref Held held = ref Find(entity);
            if (!Unsafe.IsNullRef(ref held))
            {
                m_meshes.SetVisible(held.Object, Visible(entity, ref component));
            }
        }

        // Meshes not resolved yet are tried again until they are; one still not resolved goes
        // back on the pending list.
        (m_pending, m_retrying) = (m_retrying, m_pending);
        m_pending.Clear();
        foreach (EntityHandle entity in m_retrying)
        {
            // Listed again if still unresolved.
            m_pendingOf[(int)entity.Index] = EntityHandle.Invalid;
            if (!m_scene.IsValid(entity))
            {
                continue;
            }

            ref MeshComponent component = ref manager.EditUnmarked(entity);
            if (!Unsafe.IsNullRef(ref component))
            {
                AddOrSet(entity, ref component);
            }
        }

        m_retrying.Clear();
        manager.ClearMarked();
        m_scene.ClearMoved(m_moved);
        m_scene.ClearActivityChanged(m_activity);
    }

    /// Another resource manager (the editor replaces its own): every mesh is described again at
    /// the next Sync, through the new one. BORROWED.
    public void SetResources(ResourceManager resources)
    {
        m_resources = resources;
        m_productGeneration = ulong.MaxValue;
    }

    /// Compares the mesh scene with `extracted`, a fresh extraction of the same scene
    /// (RenderExtract.ExtractSceneInto) after Sync: every item the mesh scene draws
    /// (MeshScene.DrawnFromMeshScene) has its entity's object, at the same sphere, with the same
    /// mesh, first material, colour and fade, in a batch that draws its category; and no more
    /// objects are visible than those items' meshes. Returns how many differ. A missed change is a
    /// stale mesh, which extraction cannot have: this finds one.
    public uint Compare(ExtractedScene extracted) => Compare(extracted, out _);

    /// As Compare, with the first difference described in `first` (empty when none differ).
    public uint Compare(ExtractedScene extracted, out string first)
    {
        ArgumentNullException.ThrowIfNull(extracted);

        uint differing = 0;
        string firstDiffer = string.Empty;
        void Differ(EntityHandle entity, string what)
        {
            if (differing++ == 0)
            {
                firstDiffer = $"entity {entity.Index}:{entity.Generation}: {what}";
            }
        }

        uint drawn = 0;

        // A split mesh's items sit together: its object is checked once.
        ulong lastEntity = ulong.MaxValue;
        foreach (RenderData? data in extracted.Items)
        {
            if ((data == null) || !MeshScene.DrawnFromMeshScene(data))
            {
                continue;
            }

            MeshRenderData item = (MeshRenderData)data;
            EntityHandle entity = new EntityHandle(EntityTag.Index(item.EntityId),
                EntityTag.Generation(item.EntityId));
            MeshObjectHandle handle = ObjectOf(entity);
            if (!m_meshes.IsValid(handle))
            {
                Differ(entity, "drawn by extraction, missing from the mesh scene");
                continue;
            }

            if (item.EntityId == lastEntity)
            {
                // Another item of the same split mesh.
                continue;
            }

            lastEntity = item.EntityId;
            drawn++;
            Float4 sphere = m_meshes.Spheres[(int)handle.Index];
            MeshBatchView batch = m_meshes.Batch(m_meshes.BatchOf(handle));
            MeshInstanceData record = m_meshes.Records[(int)m_meshes.SlotOf(handle)];
            MeshObjectDescription description = m_meshes.Description(handle.Index);
            if (sphere.W < 0.0f)
            {
                Differ(entity, "drawn by extraction, hidden in the mesh scene");
            }
            else if (!Close(sphere.X, item.WorldCenter.X) || !Close(sphere.Y, item.WorldCenter.Y)
                || !Close(sphere.Z, item.WorldCenter.Z) || !Close(sphere.W, item.WorldRadius))
            {
                Differ(entity, "bounds differ");
            }
            else if (!ReferenceEquals(batch.Mesh, item.Mesh) || batch.Materials.IsEmpty
                || ((batch.Materials.Span[0] != null)
                    && !ReferenceEquals(batch.Materials.Span[0], item.Material)))
            {
                Differ(entity, "mesh or material differs");
            }
            else if (!MeshScene.BatchDrawsIn(batch, item.Category))
            {
                Differ(entity, "category differs");
            }
            else if (!Close(record.Tint.R, item.Color.R) || !Close(record.Tint.G, item.Color.G)
                || !Close(record.Tint.B, item.Color.B) || !Close(record.Tint.A, item.Color.A)
                || !Close(description.Fade, item.Fade))
            {
                Differ(entity, "colour or fade differs");
            }
            else if (description.CastShadows != item.CastShadows)
            {
                Differ(entity, "shadow casting differs");
            }
        }

        // Nothing drawn that extraction does not draw.
        uint visible = 0;
        for (uint batchIndex = 0; batchIndex < m_meshes.BatchIndexEnd; batchIndex++)
        {
            if (!m_meshes.IsBatch(batchIndex)
                || !MeshScene.BatchPathDraws(m_meshes.Batch(batchIndex)))
            {
                continue;
            }

            foreach (uint member in m_meshes.BatchMembers(batchIndex))
            {
                if (m_meshes.Spheres[(int)member].W >= 0.0f)
                {
                    visible++;
                }
            }
        }

        if (visible > drawn)
        {
            Differ(EntityHandle.Invalid, "the mesh scene shows meshes extraction does not");
        }

        first = firstDiffer;
        return differing;
    }

    /// The object the mesh scene holds for `entity`'s mesh, or an unassigned handle.
    public MeshObjectHandle ObjectOf(EntityHandle entity)
    {
        if ((entity.Index >= (uint)m_held.Count) || (m_held[(int)entity.Index].Entity != entity))
        {
            return new MeshObjectHandle();
        }

        return m_held[(int)entity.Index].Object;
    }

    /// Gives the scene's change lists back and turns the manager's marking off.
    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;
        m_scene.RemoveMovedList(m_moved);
        m_scene.RemoveActivityList(m_activity);
        if ((m_manager != null)
            && ReferenceEquals(m_scene.GetSystem<MeshComponentManager>(), m_manager))
        {
            m_manager.SetMarking(false);
        }
    }

    /// Equal within a thousandth, relative past one.
    private static bool Close(float a, float b) => Abs(a - b) <= 1e-3f * Max(1.0f, Abs(a));

    /// A manager met for the first time (or a new one): what was held for an old one goes, and
    /// every mesh it has is added; from then on only what changes is sent.
    private void Start(MeshComponentManager manager)
    {
        foreach (Held held in m_held)
        {
            if (held.Object.IsAssigned)
            {
                m_meshes.Remove(held.Object);
            }
        }

        m_held.Clear();
        m_skinned.Clear();
        m_pending.Clear();
        m_pendingOf.Clear();
        m_itemMeshes.Clear();
        m_manager = manager;
        m_productGeneration = (m_resources != null) ? m_resources.ProductGeneration : 0;

        // Each mesh is asked when described.
        m_posedVersion = m_scene.SkinningPaletteVersion();
        manager.SetMarking(true);
        manager.ForEachUnmarked((ref MeshComponent component, EntityHandle entity) =>
            AddOrSet(entity, ref component));
        manager.ClearMarked();
        m_scene.ClearMoved(m_moved);
        m_scene.ClearActivityChanged(m_activity);
    }

    private void AddOrSet(EntityHandle entity, ref MeshComponent component)
    {
        StaticMesh? mesh = component.Mesh.Get;
        if (mesh == null)
        {
            // Not resolved yet (a late cook, an async load): tried again next frame, listed once
            // however often it is described meanwhile.
            Drop(entity);
            while (entity.Index >= (uint)m_pendingOf.Count)
            {
                m_pendingOf.Add(EntityHandle.Invalid);
            }

            if (m_pendingOf[(int)entity.Index] != entity)
            {
                m_pendingOf[(int)entity.Index] = entity;
                m_pending.Add(entity);
            }

            return;
        }

        // The description extraction gives the mesh's item. At least one slot: no material means
        // the renderer's default draws it.
        int slots = System.Math.Max(component.Materials?.Count ?? 0, 1);
        if (m_slots.Length < slots)
        {
            m_slots = new Material?[slots];
        }

        for (int i = 0; i < slots; i++)
        {
            m_slots[i] = ((component.Materials != null) && (i < component.Materials.Count))
                ? component.Materials[i].Get
                : null;
        }

        m_slotCount = slots;
        bool skinned = IsSkinned(entity);
        MeshObjectDescription description = new MeshObjectDescription
        {
            Mesh = mesh,
            Materials = new ReadOnlyMemory<Material?>(m_slots, 0, m_slotCount),
            Fade = Clamp(component.Fade, 0.0f, 1.0f),
            CastShadows = component.CastShadows,
        };

        // A faded opaque mesh leaves the depth prepass, as extraction sorts it.
        description.Category = RenderCategories.MeshSlotCategory(m_slots[0], description.Fade);
        description.Skinned = skinned;

        // Its own material properties, borrowed for the call: the mesh scene keeps a copy. The
        // same version gated array extraction borrows.
        description.Overrides = RenderExtract.RefreshOverrideView(ref component);
        description.OverrideVersion = component.MaterialOverrideVersion;
        description.Scene = m_scene.Serial;

        // Authored sRGB to linear, as extracted.
        description.Color = ToLinear(component.Color);
        description.LodBias = component.LodBias;
        description.ForceLod = component.ForceLod;
        description.EntityId = RenderExtract.PackEntity(entity);

        while (entity.Index >= (uint)m_held.Count)
        {
            m_held.Add(new Held());
        }

        ref Held slot = ref CollectionsMarshal.AsSpan(m_held)[(int)entity.Index];
        if ((slot.Entity != entity) || !m_meshes.IsValid(slot.Object))
        {
            // A stale holder of the index (its entity gone, never dropped) takes its object with
            // it: left in the mesh scene, nothing would ever remove it, and it would be drawn for
            // good. Nothing when there is none.
            m_meshes.Remove(slot.Object);

            // And leaves the list.
            ListItems(ref slot, false);
            slot = new Held
            {
                Entity = entity,
                Object = m_meshes.Add(description, m_scene.GetWorldMatrix(entity), mesh.Bounds),

                // Placed with this mesh's bounds.
                MeshUid = mesh.Uid,
            };
        }
        else
        {
            m_meshes.Set(slot.Object, description);
        }

        if (skinned && !slot.Skinned && !m_skinned.Contains(entity))
        {
            m_skinned.Add(entity);
        }

        slot.Skinned = skinned;
        bool otherMesh = slot.MeshUid != mesh.Uid;
        slot.MeshUid = mesh.Uid;
        if (skinned || otherMesh)
        {
            // Its posed bounds, or a new mesh's, not those it was given.
            Place(entity, ref component);
        }

        // A slot drawn in neither opaque nor masked (blended) stays an extracted item.
        bool items = false;
        for (int i = 0; i < m_slotCount; i++)
        {
            ushort category = RenderCategories.MeshSlotCategory(m_slots[i] ?? m_slots[0],
                description.Fade);
            items = items || ((category != RenderCategories.Opaque)
                && (category != RenderCategories.Masked));
        }

        // The list may have been resized by Place, so the slot is found again.
        ref Held listed = ref Find(entity);
        ListItems(ref listed, items);
        if (!skinned)
        {
            // No longer skinned: no bones to upload.
            m_meshes.SetPose(listed.Object, new MeshPose());
        }

        m_meshes.SetVisible(listed.Object, Visible(entity, ref component));
    }

    private void Drop(EntityHandle entity)
    {
        ref Held held = ref Find(entity);
        if (Unsafe.IsNullRef(ref held))
        {
            return;
        }

        m_meshes.Remove(held.Object);
        ListItems(ref held, false);
        held = new Held();
    }

    /// Puts a held mesh on the item list, or takes it off.
    private void ListItems(ref Held held, bool items)
    {
        if (held.Items == items)
        {
            return;
        }

        held.Items = items;
        if (items)
        {
            m_itemMeshes.Add(held.Entity);
            return;
        }

        int at = m_itemMeshes.IndexOf(held.Entity);
        if (at >= 0)
        {
            // The last one into the hole, which is what RemoveAtFast did.
            m_itemMeshes[at] = m_itemMeshes[m_itemMeshes.Count - 1];
            m_itemMeshes.RemoveAt(m_itemMeshes.Count - 1);
        }
    }

    /// Lists a held mesh for this sync's PlaceAll, once.
    private void ToPlace(EntityHandle entity, ref MeshComponent component)
    {
        ref Held held = ref Find(entity);
        StaticMesh? mesh = component.Mesh.Get;
        if (Unsafe.IsNullRef(ref held) || (held.Placed == m_syncSerial) || (mesh == null))
        {
            return;
        }

        held.Placed = m_syncSerial;
        m_toPlace.Add(new Placing(entity, mesh, held.Object, held.Skinned));
    }

    /// Places this sync's listed meshes: each one's world, posed bounds and palettes are worked
    /// out apart from every other's (across the job system when there are enough, as extraction
    /// asks the same of the scene), each job writing its own entries alone; then the mesh scene
    /// takes them in one call, and the skinned their poses.
    private void PlaceAll()
    {
        int count = m_toPlace.Count;
        Resize(m_placements, count, new MeshPlacement());
        Resize(m_poses, count, new MeshPose());
        bool simulating = m_scene.SimulationEnabled;
        if ((count >= (int)MeshScene.ParallelPlacements) && GlobalJobSystem.Has)
        {
            GlobalJobSystem.Current!.ParallelFor(count, k => Measure(k, simulating));
        }
        else
        {
            for (int k = 0; k < count; k++)
            {
                Measure(k, simulating);
            }
        }

        m_meshes.SetTransforms(CollectionsMarshal.AsSpan(m_placements));
        for (int k = 0; k < count; k++)
        {
            if (m_toPlace[k].Skinned)
            {
                // Its palettes are this frame's.
                m_meshes.SetPose(m_toPlace[k].Object, m_poses[k]);
            }
        }
    }

    /// One placement's world, bounds and pose, into its own entries of m_placements and m_poses.
    private void Measure(int k, bool simulating)
    {
        Placing placing = m_toPlace[k];

        // The bounds extraction culls by: the bind pose's, or a pose reaching past it (an arm
        // raised).
        AABB bounds = placing.Mesh.Bounds;
        MeshPose pose = new MeshPose();
        if (placing.Skinned
            && m_scene.FindSkinningPalette(placing.Entity, out SkinningPalette palette))
        {
            if (placing.Mesh.PosedBounds(palette.Current.Span, out AABB posed))
            {
                bounds = posed;
            }

            // A scene not simulating (a paused Game tab) keeps no previous pose, as extraction
            // does: the animator's last two poses stay a step apart, and drawn as motion they
            // would shimmer under TAA.
            pose = new MeshPose(palette.Current, simulating ? palette.Previous : default,
                (uint)palette.BoneCount);
        }

        m_placements[k] = new MeshPlacement(placing.Object,
            m_scene.GetWorldMatrix(placing.Entity), bounds);
        m_poses[k] = pose;
    }

    private void Place(EntityHandle entity, ref MeshComponent component)
    {
        ref Held held = ref Find(entity);
        StaticMesh? mesh = component.Mesh.Get;
        if (Unsafe.IsNullRef(ref held) || (mesh == null))
        {
            return;
        }

        // Not placed again this sync.
        held.Placed = m_syncSerial;

        // The bounds extraction culls by: the bind pose's, or a pose reaching past it (an arm
        // raised).
        AABB bounds = mesh.Bounds;

        // Declared apart from the test, which the Beef could leave to its `out`: a C# `out` of a
        // short circuited call counts as unassigned.
        SkinningPalette palette = default;
        bool posedNow = held.Skinned && m_scene.FindSkinningPalette(entity, out palette);
        if (posedNow && mesh.PosedBounds(palette.Current.Span, out AABB posed))
        {
            bounds = posed;
        }

        // Its palettes are this frame's: the frame's bone upload reads them. A scene not
        // simulating (a paused Game tab) keeps no previous pose, as extraction does: the
        // animator's last two poses stay a step apart, and drawn as motion they would shimmer
        // under TAA.
        ReadOnlyMemory<Float4x4> previous = m_scene.SimulationEnabled ? palette.Previous : default;
        m_meshes.SetPose(held.Object, posedNow
            ? new MeshPose(palette.Current, previous, (uint)palette.BoneCount)
            : new MeshPose());
        m_meshes.SetTransform(held.Object, m_scene.GetWorldMatrix(entity), bounds);
    }

    /// Whether something poses the mesh now: a mesh whose animator went draws static.
    private bool IsSkinned(EntityHandle entity) =>
        m_scene.FindSkinningPalette(entity, out SkinningPalette palette)
            && !palette.Current.IsEmpty;

    private bool Visible(EntityHandle entity, ref MeshComponent component) =>
        component.Visible && m_scene.IsEffectivelyActive(entity);

    /// The holder for entity, or a NULL REF where the Beef returned a null pointer into its list.
    private ref Held Find(EntityHandle entity)
    {
        if ((entity.Index >= (uint)m_held.Count) || (m_held[(int)entity.Index].Entity != entity))
        {
            return ref Unsafe.NullRef<Held>();
        }

        return ref CollectionsMarshal.AsSpan(m_held)[(int)entity.Index];
    }

    /// A list to exactly `count` entries, filling with `fill`: the Beef set List.Count.
    private static void Resize<T>(List<T> list, int count, T fill)
    {
        while (list.Count > count)
        {
            list.RemoveAt(list.Count - 1);
        }

        while (list.Count < count)
        {
            list.Add(fill);
        }
    }

    private struct Held
    {
        public EntityHandle Entity = EntityHandle.Invalid;
        public MeshObjectHandle Object = new MeshObjectHandle();

        /// The Uid of the mesh it was placed with: another mesh's bounds differ. A Uid, not the
        /// mesh: a freed mesh's address can be handed to the next one made.
        public ulong MeshUid = 0;

        public bool Skinned = false;

        /// Listed in m_itemMeshes.
        public bool Items = false;

        /// The sync that last placed it (each is placed once a sync).
        public ulong Placed = 0;

        public Held()
        {
        }
    }

    /// A mesh this sync places (moved, or skinned), and where its new place is worked out.
    private readonly struct Placing
    {
        public Placing(EntityHandle entity, StaticMesh mesh, MeshObjectHandle objectHandle,
            bool skinned)
        {
            Entity = entity;
            Mesh = mesh;
            Object = objectHandle;
            Skinned = skinned;
        }

        public EntityHandle Entity { get; }

        public StaticMesh Mesh { get; }

        public MeshObjectHandle Object { get; }

        public bool Skinned { get; }
    }
}
