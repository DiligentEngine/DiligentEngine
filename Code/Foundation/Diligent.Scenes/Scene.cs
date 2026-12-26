using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using Diligent.Core;
using Diligent.Messaging;
using Diligent.Profiling;
using Diligent.Resource;
using Diligent.Run;

namespace Diligent.Scenes;

/// An isolated world of entities with a transform hierarchy and its own systems.
///
/// Two parallel pools indexed by the same entity slot:
///
///   the entity table       generation guarded, reusing slots through a free list, with a
///                          persistent id to handle map and the active and name state.
///   the transform tree     a local TRS and cached world matrix per entity, in a doubly linked
///                          parent, child and sibling tree spliced in O(1), with a dirty cascade
///                          and a two pass update that snapshots the previous world matrix and
///                          recomputes only dirty subtrees.
///
/// Destruction is recursive, children first. A destroy asked for while the scene steps, or while
/// its run defers, waits for the end of that step or the run's flush, so iteration stays stable.
///
/// DISPOSE IT. The Beef tore down in a destructor: it left the live scene list and cancelled its
/// queued run mutations there. A C# finalizer runs on another thread and may not touch other
/// managed objects, and both of those do, so the teardown is Dispose and whoever made the scene
/// calls it. The live list holds WEAK references as a backstop, so a scene nobody disposed stops
/// holding resources once it is collected rather than holding them for the life of the process.
///
/// The Beef base carried a ScriptWeakSlot so scripts could hold a scene weakly; the no-scripting
/// decision takes it, along with every [Scriptable] on this type.
public sealed class Scene : IDisposable
{
    /// Every scene alive in the process, whichever manager owns it: what the resource holder asks
    /// before a resource manager releases anything. Under the lock: nothing stops a scene being
    /// made or destroyed off the main thread, though the engine's are not.
    private static readonly List<WeakReference<Scene>> Live = [];
    private static readonly Lock LiveLock = new Lock();

    private static long s_nextSerial;

    /// The entity pool, indexed by slot, and the transform pool parallel to it.
    private readonly List<EntitySlot> m_entities = [];
    private readonly List<TransformData> m_transforms = [];

    /// Slots free for reuse.
    private readonly List<uint> m_freeList = [];
    private readonly Dictionary<Guid, EntityHandle> m_idMap = [];
    private readonly List<uint> m_transformsUpdatedThisFrame = [];

    /// The consumers' moved lists and activity lists.
    private readonly EntityChangeLists m_movedLists = new EntityChangeLists();
    private readonly EntityChangeLists m_activityLists = new EntityChangeLists();

    /// In the order instances were added, which is the order a scene saves them in.
    private readonly List<PrefabInstanceState> m_prefabInstances = [];

    /// Root guid -> its state, so a lookup per instance while a scene loads is not a scan per
    /// instance. When two states share a root, it names the first, as a scan would. Borrowed.
    private readonly Dictionary<Guid, PrefabInstanceState> m_prefabInstanceByRoot = [];

    private readonly List<PendingPrefabInstance> m_pendingPrefabs = [];

    /// Child guid -> the parent guid a load could not link yet: a member of a parked instance,
    /// there once the instance respawns.
    private readonly Dictionary<Guid, Guid> m_pendingParents = [];

    /// The entity event sinks, BORROWED, in the order added.
    private readonly List<IEntityEventSink> m_entityEventSinks = [];

    private readonly List<SceneSystem> m_systems = [];
    private readonly Dictionary<Type, SceneSystem> m_systemsByType = [];

    /// Non owning, sorted by UpdateOrder.
    private readonly List<SceneSystem> m_sortedSystems = [];

    private readonly List<UnresolvedComponent> m_unresolvedComponents = [];
    private readonly List<UnresolvedSettings> m_unresolvedSettings = [];
    private readonly List<EntityHandle> m_pendingDestroys = [];

    /// Managers with components marked leaving (RemoveComponent during a step). BORROWED.
    private readonly List<ComponentManagerBase> m_leavingManagers = [];

    private EntityHandle m_firstRoot = EntityHandle.Invalid;
    private EntityHandle m_lastRoot = EntityHandle.Invalid;

    /// Per scene and DETERMINISTIC, so the same seed reproduces the same ids. Where new entity ids
    /// come from: a generator no other scene shares, so two people adding entities to one scene on
    /// two branches do not mint the same id. SeedIds makes it repeat.
    private Core.Random m_rng = Core.Random.FromSystemEntropy();

    private uint m_aliveCount;
    private ulong m_revision;

    /// BORROWED: the owning run, whose bus is the scene's; null is outside every run.
    private IRun? m_run;

    /// A post is calling the sinks.
    private bool m_postingEntityEvent;

    /// Stepping: Update, the fixed steps, a destroy's hooks.
    private bool m_isUpdating;

    /// ProcessPendingDestroys waits in the run's mutations.
    private bool m_runFlushQueued;

    private bool m_started;
    private bool m_simulationEnabled = true;
    private float m_timeScale = 1.0f;
    private FixedStepper m_stepper = new FixedStepper();

    /// AdvanceTime calls since the last that stepped.
    private ulong m_framesSinceFixedStep;

    private float m_fixedAlpha;
    private bool m_disposed;

    public Scene(string name = "")
    {
        Name = name;
        lock (LiveLock)
        {
            Live.Add(new WeakReference<Scene>(this));
        }
    }

    /// This scene instance, unique for the process and never reused, unlike its address: what
    /// tells the renderer a view now shows another scene, so a pass that eases from last frame
    /// (auto exposure) starts over instead of carrying the old scene's state in.
    public ulong Serial { get; } = (ulong)Interlocked.Increment(ref s_nextSerial);

    public string Name { get; private set; }

    /// This scene's identity as a value, for what tells scenes apart without holding one (a
    /// renderer's view, an input binding). No other scene in the process has had it.
    public SceneKey Key { get; } = SceneKey.Next();

    /// How many entities are alive.
    public uint EntityCount => m_aliveCount;

    /// Bumped by every structural change, so a consumer can tell "nothing moved" from "something
    /// did" without diffing anything.
    public ulong Revision => m_revision;

    /// The first entity in the ROOT sibling list. Walk it with GetNextSibling for list order,
    /// which is the order the hierarchy shows and serialization preserves.
    public EntityHandle FirstRoot => m_firstRoot;

    /// The entity indices whose world matrix was recomputed most recently.
    ///
    /// LIFETIME HAZARD: an index here may belong to an entity destroyed since, so gate a read on
    /// IsValid. Rewritten every UpdateTransforms.
    public ReadOnlySpan<uint> TransformsUpdatedThisFrame =>
        CollectionsMarshal.AsSpan(m_transformsUpdatedThisFrame);

    /// Every instance's state, BORROWED under the same discipline as FindPrefabInstanceByRoot.
    public IReadOnlyList<PrefabInstanceState> PrefabInstances => m_prefabInstances;

    public int PrefabInstanceCount => m_prefabInstances.Count;

    public int PendingPrefabInstanceCount => m_pendingPrefabs.Count;

    /// Every system, managers and plain alike, in UpdateOrder. What a settings inspector and a
    /// scene save both walk.
    public ReadOnlySpan<SceneSystem> Systems => CollectionsMarshal.AsSpan(m_sortedSystems);

    public ReadOnlySpan<UnresolvedComponent> UnresolvedComponents =>
        CollectionsMarshal.AsSpan(m_unresolvedComponents);

    public ReadOnlySpan<UnresolvedSettings> UnresolvedSettingsRecords =>
        CollectionsMarshal.AsSpan(m_unresolvedSettings);

    /// This scene's bus: its run's (IRun.Events), so a scene's emit and the run's bus are one
    /// object and there is no relay to cross. A scene has no bus of its own and never drains it;
    /// its run does. The run is set before assembly, so a system binding in OnSceneCreate sees the
    /// very bus its emits land on. Null on a scene outside every run (a tool's scratch scene),
    /// which never emits.
    public EventBus? Events => m_run?.Events;

    /// The run that owns this scene: its bus is the scene's, and run scoped systems group the
    /// scene by it. Null is outside every run (a tool's scratch scene, a test's).
    public IRun? Run => m_run;

    /// Whether anything listens: a poster with nothing to tell builds no event.
    public bool WantsEntityEvents => m_entityEventSinks.Count != 0;

    public bool IsStarted => m_started;

    public bool SimulationEnabled => m_simulationEnabled;

    /// Each scene owns its time scale and its accumulator, so pausing or slowing one scene never
    /// touches another beside it.
    public float TimeScale
    {
        get => m_timeScale;
        set => m_timeScale = (value < 0.0f) ? 0.0f : value;
    }

    public float FixedTimeStep => m_stepper.Step;

    public uint MaxFixedSteps => m_stepper.MaxSteps;

    /// The interpolation weight for a fixed rate consumer, such as physics pose smoothing.
    /// Published by AdvanceTime after its steps.
    public float FixedAlpha => m_fixedAlpha;

    /// Adds the resource ids every live scene references to outIds: a resource manager's holder,
    /// so what a loaded scene uses is not released. Main thread: a scene's systems are walked.
    ///
    /// A collected scene is pruned from the list here, which is the one place the weak references
    /// are walked.
    public static void CollectLiveResourceIds(HashSet<Guid> outIds)
    {
        List<Scene> scenes = [];
        lock (LiveLock)
        {
            for (int i = Live.Count - 1; i >= 0; i--)
            {
                if (Live[i].TryGetTarget(out Scene? scene))
                {
                    scenes.Add(scene);
                }
                else
                {
                    Live.RemoveAt(i);
                }
            }
        }

        foreach (Scene scene in scenes)
        {
            scene.CollectResourceIds(outIds);
        }
    }

    /// Makes the live scenes a holder of manager's resources (CollectLiveResourceIds), so what a
    /// loaded scene references is never released from under it. The id removes it.
    public static ulong HoldResources(ResourceManager manager)
    {
        ArgumentNullException.ThrowIfNull(manager);

        return manager.AddHolder(CollectLiveResourceIds);
    }

    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;

        lock (LiveLock)
        {
            for (int i = Live.Count - 1; i >= 0; i--)
            {
                if (!Live[i].TryGetTarget(out Scene? scene) || ReferenceEquals(scene, this))
                {
                    Live.RemoveAt(i);
                }
            }
        }

        // Its queued destroys go with it. Only then is the run asked: a scene may outlive the run
        // it was given (a test's, a tool's), and has nothing queued on it by then.
        if (m_runFlushQueued && (m_run != null))
        {
            m_run.Mutations.Cancel(this);
        }

        foreach (SceneSystem system in m_systems)
        {
            (system as IDisposable)?.Dispose();
        }
    }

    /// Adds the resource ids this scene's systems reference (their components, their settings) to
    /// outIds.
    public void CollectResourceIds(HashSet<Guid> outIds)
    {
        foreach (SceneSystem system in m_sortedSystems)
        {
            system.CollectResourceIds(outIds);
        }
    }

    public void SetName(string name) => Name = name;

    // ---- entity lifecycle ----

    /// A new entity with a fresh id: a root, active, at the identity transform.
    public EntityHandle CreateEntity(string name = "") => CreateEntityInternal(NewEntityId(), name);

    /// A fresh entity id no entity of the scene has, from the scene's generator: for what will be
    /// an entity when the scene next loads (a prefab instance's root a writer gave no id).
    public Guid NewEntityId()
    {
        // LOADING does not advance the generator past the entities it loaded, so a fresh id can
        // land on one already in the scene (a generator seeded alike, by SeedIds). Re-roll until
        // it is free: two entities sharing an id corrupts a save.
        Guid id = GuidGeneration.Generate(ref m_rng);
        while (FindEntity(id).IsAssigned)
        {
            id = GuidGeneration.Generate(ref m_rng);
        }

        return id;
    }

    /// Makes the ids CreateEntity mints from here on repeat for a given seed: for a test that pins
    /// ids, or a replay or a seeded procedural level. A scene not seeded draws its own.
    public void SeedIds(ulong seed) => m_rng = new Core.Random(seed);

    /// A new entity with a SPECIFIC id, which is what loading a scene from disk needs.
    public EntityHandle CreateEntity(Guid id, string name = "") => CreateEntityInternal(id, name);

    /// Destroys an entity and its whole subtree. A no op for a stale handle.
    ///
    /// Asked for while the scene steps (Update, the fixed step, a destroy hook) or while its run
    /// defers (RunMutations), it waits for the end of that step or the run's flush, so whatever is
    /// walking the scene stays on solid ground; IsValid stays true until then.
    public void DestroyEntity(EntityHandle entity)
    {
        if (!IsValid(entity))
        {
            return;
        }

        if (m_isUpdating)
        {
            m_pendingDestroys.Add(entity);
            return;
        }

        if ((m_run != null) && m_run.Mutations.IsDeferring)
        {
            m_pendingDestroys.Add(entity);
            QueueRunFlush();
            return;
        }

        // Now, through the queue, so the hooks of what goes destroy after it, not inside it.
        m_pendingDestroys.Add(entity);
        ProcessPendingDestroys();
    }

    /// Takes entity's component out of manager; whether it had one. Asked while the scene steps,
    /// or while its run defers, the component is gone at once to every lookup (Has, Get, ForEach)
    /// and leaves the pool, its hook told, at the end of that step or at the run's flush, so
    /// nothing walking the pool sees it move; otherwise it leaves now.
    public bool RemoveComponent(ComponentManagerBase? manager, EntityHandle entity)
    {
        if ((manager == null) || !manager.HasComponent(entity))
        {
            return false;
        }

        bool runDefers = (m_run != null) && m_run.Mutations.IsDeferring;
        if (!m_isUpdating && !runDefers)
        {
            manager.RemoveComponent(entity);
            return true;
        }

        _ = manager.MarkLeaving(entity);
        if (!m_leavingManagers.Contains(manager))
        {
            m_leavingManagers.Add(manager);
        }

        if (!m_isUpdating)
        {
            QueueRunFlush();
        }

        return true;
    }

    public bool IsValid(EntityHandle entity)
    {
        if (!entity.IsAssigned || (entity.Index >= (uint)m_entities.Count))
        {
            return false;
        }

        EntitySlot slot = m_entities[(int)entity.Index];
        return slot.Alive && (slot.Generation == entity.Generation);
    }

    public Guid GetEntityId(EntityHandle entity) =>
        IsValid(entity) ? m_entities[(int)entity.Index].PersistentId : default;

    public EntityHandle FindEntity(Guid id)
    {
        if (!m_idMap.TryGetValue(id, out EntityHandle found))
        {
            return EntityHandle.Invalid;
        }

        if (IsValid(found))
        {
            return found;
        }

        // The map outlived the entity: drop the entry rather than answer with it.
        _ = m_idMap.Remove(id);
        return EntityHandle.Invalid;
    }

    public string GetEntityName(EntityHandle entity) =>
        IsValid(entity) ? m_entities[(int)entity.Index].Name : string.Empty;

    public void SetEntityName(EntityHandle entity, string name)
    {
        if (!IsValid(entity))
        {
            return;
        }

        m_entities[(int)entity.Index].Name = name;
        m_revision++;
    }

    public bool IsActive(EntityHandle entity) =>
        IsValid(entity) && m_entities[(int)entity.Index].Active;

    /// The EFFECTIVE state: this entity's own flag AND every ancestor's.
    ///
    /// O(1), because the bit is cached and recomputed only where it can change. ALL runtime gating
    /// reads this and never IsActive: deactivating a parent must dark the whole subtree without
    /// touching any child's own flag.
    public bool IsEffectivelyActive(EntityHandle entity) =>
        IsValid(entity) && m_entities[(int)entity.Index].EffectiveActive;

    public void SetActive(EntityHandle entity, bool active)
    {
        if (!IsValid(entity) || (m_entities[(int)entity.Index].Active == active))
        {
            return;
        }

        m_entities[(int)entity.Index].Active = active;

        // Settle the cache BEFORE notifying, so a listener asking IsEffectivelyActive from the
        // hook sees the new truth. The hook itself only reports an own flag change: it is not the
        // gating mechanism, which is the poll above.
        RefreshEffectiveActive(entity);
        m_revision++;

        foreach (SceneSystem system in m_sortedSystems)
        {
            system.OnEntityActiveChanged(entity, active);
        }
    }

    /// Visits every live entity, in slot order.
    public void ForEachEntity(Action<EntityHandle> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);

        for (uint i = 0; i < (uint)m_entities.Count; i++)
        {
            if (m_entities[(int)i].Alive)
            {
                fn(new EntityHandle(i, m_entities[(int)i].Generation));
            }
        }
    }

    // ---- naming and lookup ----

    /// The first live entity with this exact name, in slot order. Names are NOT unique, so this is
    /// a convenience: prefer FindEntity by id for identity.
    public EntityHandle FindEntityByName(string name)
    {
        for (uint i = 0; i < (uint)m_entities.Count; i++)
        {
            if (m_entities[(int)i].Alive
                && string.Equals(m_entities[(int)i].Name, name, StringComparison.Ordinal))
            {
                return new EntityHandle(i, m_entities[(int)i].Generation);
            }
        }

        return EntityHandle.Invalid;
    }

    /// The direct child of parent with this name, in sibling order. An invalid parent means the
    /// scene's roots.
    public EntityHandle FindChildByName(EntityHandle parent, string name)
    {
        EntityHandle child = parent.IsAssigned ? GetFirstChild(parent) : m_firstRoot;
        while (child.IsAssigned && IsValid(child))
        {
            if (string.Equals(GetEntityName(child), name, StringComparison.Ordinal))
            {
                return child;
            }

            child = GetNextSibling(child);
        }

        return EntityHandle.Invalid;
    }

    /// Resolves a slash separated path from the roots, such as "Player/Weapon/Muzzle".
    ///
    /// Empty, leading, trailing and doubled separators are tolerated, because a path assembled by
    /// concatenation grows them and refusing would be pedantry. Each segment matches a child at
    /// that depth; a miss anywhere gives an invalid handle.
    public EntityHandle FindEntityByPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        EntityHandle current = EntityHandle.Invalid;
        bool matchedAny = false;
        int begin = 0;

        for (int i = 0; i <= path.Length; i++)
        {
            if ((i != path.Length) && (path[i] != '/'))
            {
                continue;
            }

            string segment = path[begin..i];
            begin = i + 1;
            if (segment.Length == 0)
            {
                continue;
            }

            current = FindChildByName(current, segment);
            if (!current.IsAssigned)
            {
                return EntityHandle.Invalid;
            }

            matchedAny = true;
        }

        return matchedAny ? current : EntityHandle.Invalid;
    }

    // ---- prefab instances ----
    //
    // Runtime bookkeeping only. Scene.Resource drives it; the scene just holds it, because the
    // scene is what owns the entities the records point at.

    public void AddPrefabInstance(PrefabInstanceState? state)
    {
        if (state != null)
        {
            _ = m_prefabInstanceByRoot.TryAdd(state.RootEntityId, state);
            m_prefabInstances.Add(state);
        }
    }

    /// The instance whose root is rootEntityId, or null.
    ///
    /// BORROWED, and only until the instance is torn down. A rebuild, a revert or a snapshot
    /// restore destroys and recreates these, so hold the root GUID across one of those and ask
    /// again. Same discipline as an entity: keep the id, not the reference.
    public PrefabInstanceState? FindPrefabInstanceByRoot(Guid rootEntityId) =>
        m_prefabInstanceByRoot.TryGetValue(rootEntityId, out PrefabInstanceState? state) ? state : null;

    /// Drops the state whose root is rootEntityId. The ENTITIES are the caller's business: this is
    /// bookkeeping, not a destroy.
    public void RemovePrefabInstance(Guid rootEntityId)
    {
        if (!m_prefabInstanceByRoot.TryGetValue(rootEntityId, out PrefabInstanceState? state))
        {
            return;
        }

        // The list keeps its order (the scene saves in it), so the removal is a scan.
        int index = m_prefabInstances.IndexOf(state);
        if (index < 0)
        {
            return;
        }

        UnindexPrefabInstance(state);
        m_prefabInstances.RemoveAt(index);
    }

    /// Drops `state` from the root index, pointing the root at the next state that shares it, if
    /// any. `state` is still in the list when this is called.
    private void UnindexPrefabInstance(PrefabInstanceState state)
    {
        if (!m_prefabInstanceByRoot.TryGetValue(state.RootEntityId,
            out PrefabInstanceState? indexed))
        {
            return;
        }

        if (!ReferenceEquals(indexed, state))
        {
            return;
        }

        foreach (PrefabInstanceState other in m_prefabInstances)
        {
            if (!ReferenceEquals(other, state) && (other.RootEntityId == state.RootEntityId))
            {
                m_prefabInstanceByRoot[state.RootEntityId] = other;
                return;
            }
        }

        _ = m_prefabInstanceByRoot.Remove(state.RootEntityId);
    }

    /// Visits every instance whose ROOT still resolves, PRUNING as it goes: a state whose root
    /// entity was destroyed is dropped here rather than through a destroy hook, so nothing has to
    /// be kept in step.
    public void ForEachPrefabInstance(Action<PrefabInstanceState> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);

        int write = 0;
        for (int i = 0; i < m_prefabInstances.Count; i++)
        {
            if (!FindEntity(m_prefabInstances[i].RootEntityId).IsAssigned)
            {
                // Every state on this root is pruned too, so the root leaves the index.
                _ = m_prefabInstanceByRoot.Remove(m_prefabInstances[i].RootEntityId);
                continue;
            }

            if (write != i)
            {
                m_prefabInstances[write] = m_prefabInstances[i];
            }

            fn(m_prefabInstances[write]);
            write++;
        }

        if (write < m_prefabInstances.Count)
        {
            m_prefabInstances.RemoveRange(write, m_prefabInstances.Count - write);
        }
    }

    /// Drops ALL instance bookkeeping. Restoring a snapshot repopulates it from the stream.
    public void ClearPrefabInstances()
    {
        m_prefabInstanceByRoot.Clear();
        m_prefabInstances.Clear();
    }

    public void AddPendingPrefabInstance(PendingPrefabInstance? pending)
    {
        if (pending != null)
        {
            m_pendingPrefabs.Add(pending);
        }
    }

    /// Moves out every parked descriptor; the caller owns what it gets.
    public void TakePendingPrefabInstances(List<PendingPrefabInstance> outPending)
    {
        ArgumentNullException.ThrowIfNull(outPending);

        outPending.AddRange(m_pendingPrefabs);
        m_pendingPrefabs.Clear();
    }

    /// Parks a parent link a load could not make: `parent` is not in the scene yet.
    public void AddPendingParent(Guid child, Guid parent) => m_pendingParents[child] = parent;

    /// The parent a load parked for `child`, or the empty guid.
    public Guid PendingParent(Guid child) =>
        m_pendingParents.TryGetValue(child, out Guid parent) ? parent : Guid.Empty;

    /// Makes every parked parent link whose two ends are now in the scene, and drops it. A
    /// link to a parent that never came back is dropped too: the child stays a root.
    public void LinkPendingParents()
    {
        foreach ((Guid childId, Guid parentId) in m_pendingParents)
        {
            EntityHandle child = FindEntity(childId);
            EntityHandle parent = FindEntity(parentId);
            if (child.IsAssigned && parent.IsAssigned && !GetParent(child).IsAssigned)
            {
                SetParent(child, parent);
            }
        }

        m_pendingParents.Clear();
    }

    /// A NON consuming walk of the parked descriptors, so a load then save with no resolve in
    /// between re-emits them verbatim and stays lossless.
    public void ForEachPendingPrefabInstance(Action<PendingPrefabInstance> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);

        foreach (PendingPrefabInstance pending in m_pendingPrefabs)
        {
            fn(pending);
        }
    }

    // ---- transform hierarchy ----

    public void SetLocalTransform(EntityHandle entity, Transform transform)
    {
        if (!IsValid(entity))
        {
            return;
        }

        Tx(entity.Index).Local = transform;
        MarkDirty(entity);
    }

    public Transform GetLocalTransform(EntityHandle entity) =>
        IsValid(entity) ? Tx(entity.Index).Local : new Transform();

    public void SetLocalPosition(EntityHandle entity, Float3 position)
    {
        if (!IsValid(entity))
        {
            return;
        }

        Tx(entity.Index).Local.Position = position;
        MarkDirty(entity);
    }

    public void SetLocalRotation(EntityHandle entity, Quaternion rotation)
    {
        if (!IsValid(entity))
        {
            return;
        }

        Tx(entity.Index).Local.Rotation = rotation;
        MarkDirty(entity);
    }

    public void SetLocalScale(EntityHandle entity, Float3 scale)
    {
        if (!IsValid(entity))
        {
            return;
        }

        Tx(entity.Index).Local.Scale = scale;
        MarkDirty(entity);
    }

    /// The world matrix, this frame's even when read mid-update: an entity moved since the last
    /// UpdateTransforms (or under a moved ancestor, the dirt reaching down to it) is composed
    /// fresh up its parent chain, and the rest answer from the cache. A script in onUpdate after
    /// physics wrote this frame's pose read last frame's from the cache. The cache itself and the
    /// previous matrix move only in UpdateTransforms.
    public Float4x4 GetWorldMatrix(EntityHandle entity)
    {
        if (!IsValid(entity))
        {
            return Float4x4.Identity();
        }

        return Tx(entity.Index).Dirty ? ComposeWorldMatrix(entity) : Tx(entity.Index).WorldMatrix;
    }

    public Float4x4 GetPrevWorldMatrix(EntityHandle entity) =>
        IsValid(entity) ? Tx(entity.Index).PrevWorldMatrix : Float4x4.Identity();

    /// The translation ROW of the world matrix, this being a row vector convention.
    public Float3 GetWorldPosition(EntityHandle entity)
    {
        Float4x4 world = GetWorldMatrix(entity);
        return new Float3(world.M[3][0], world.M[3][1], world.M[3][2]);
    }

    /// The rotation in the world: the entity's own turn and every ancestor's, scale aside, as
    /// GetWorldPosition is its place. Identity for a dead entity or a degenerate (zero scale) one.
    public Quaternion GetWorldRotation(EntityHandle entity)
    {
        _ = Core.Math.Decompose(GetWorldMatrix(entity), out _, out Quaternion rotation, out _);
        return rotation;
    }

    /// The scale in the world: the entity's own and every ancestor's, per axis (a basis axis's
    /// length). One for a dead entity or a degenerate (zero scale) one. Under a rotated parent
    /// with an uneven scale the world shears, and an axis's length is all a scale can say of it.
    public Float3 GetWorldScale(EntityHandle entity)
    {
        _ = Core.Math.Decompose(GetWorldMatrix(entity), out _, out _, out Float3 scale);
        return scale;
    }

    /// Whether the world matrix was recomputed in the most recent UpdateTransforms: it moved, was
    /// reparented, or a dirty ancestor cascaded through it. Read in PostTransform.
    public bool IsTransformUpdatedThisFrame(EntityHandle entity) =>
        IsValid(entity) && Tx(entity.Index).UpdatedThisFrame;

    public EntityHandle GetParent(EntityHandle entity) =>
        IsValid(entity) ? Tx(entity.Index).Parent : EntityHandle.Invalid;

    public EntityHandle GetFirstChild(EntityHandle entity) =>
        IsValid(entity) ? Tx(entity.Index).FirstChild : EntityHandle.Invalid;

    public EntityHandle GetNextSibling(EntityHandle entity) =>
        IsValid(entity) ? Tx(entity.Index).NextSibling : EntityHandle.Invalid;

    public uint GetChildCount(EntityHandle entity)
    {
        if (!IsValid(entity))
        {
            return 0;
        }

        uint count = 0;
        EntityHandle child = Tx(entity.Index).FirstChild;
        while (child.IsAssigned && IsValid(child))
        {
            count++;
            child = Tx(child.Index).NextSibling;
        }

        return count;
    }

    /// Reparents child under parent, appending at the END of its children. An invalid parent makes
    /// it a root, and passing the parent it already has re-appends it, so this doubles as move to
    /// end.
    ///
    /// A reparent that would form a CYCLE is refused rather than corrupting the tree.
    public void SetParent(EntityHandle child, EntityHandle parent)
    {
        if (!IsValid(child) || (parent.IsAssigned && !IsValid(parent)) || (child == parent))
        {
            return;
        }

        if (parent.IsAssigned && IsDescendantOf(parent, child))
        {
            return;
        }

        RemoveFromParent(child);
        Tx(child.Index).Parent = parent;
        if (parent.IsAssigned)
        {
            AppendToList(child, ref Tx(parent.Index).FirstChild, ref Tx(parent.Index).LastChild);
        }
        else
        {
            AppendToList(child, ref m_firstRoot, ref m_lastRoot);
        }

        MarkDirty(child);

        // The ancestor chain changed, so the subtree's effective state has to resettle.
        RefreshEffectiveActive(child);
        m_revision++;
    }

    /// The editor's reparent: the entity STAYS PUT in the world and its local transform is
    /// recomputed against the new parent.
    ///
    /// The world matrices are composed fresh from the local chain rather than read from the cache,
    /// so this is right even when the cached transforms are dirty. A refused move changes nothing.
    public void SetParent(EntityHandle child, EntityHandle parent, bool keepWorldTransform)
    {
        if (!keepWorldTransform)
        {
            SetParent(child, parent);
            return;
        }

        if (!IsValid(child))
        {
            return;
        }

        Float4x4 childWorld = ComposeWorldMatrix(child);
        ulong before = m_revision;
        SetParent(child, parent);
        if (m_revision != before)
        {
            ApplyWorldAsLocal(child, childWorld);
        }
    }

    /// Sibling ORDERING: moves child under sibling's parent, immediately before it, or into the
    /// root list when sibling is a root. Same guards as SetParent, and O(1).
    public void MoveBefore(EntityHandle child, EntityHandle sibling)
    {
        if (!IsValid(child) || !IsValid(sibling) || (child == sibling))
        {
            return;
        }

        if (Tx(sibling.Index).PrevSibling == child)
        {
            return;
        }

        EntityHandle parent = Tx(sibling.Index).Parent;
        if (parent.IsAssigned && IsDescendantOf(parent, child))
        {
            return;
        }

        RemoveFromParent(child);

        EntityHandle prevOfSibling = Tx(sibling.Index).PrevSibling;
        Tx(child.Index).Parent = parent;
        Tx(child.Index).NextSibling = sibling;
        Tx(child.Index).PrevSibling = prevOfSibling;

        if (prevOfSibling.IsAssigned)
        {
            Tx(prevOfSibling.Index).NextSibling = child;
        }
        else if (parent.IsAssigned)
        {
            Tx(parent.Index).FirstChild = child;
        }
        else
        {
            m_firstRoot = child;
        }

        Tx(sibling.Index).PrevSibling = child;

        MarkDirty(child);

        // The splice may have changed the parent as well as the position.
        RefreshEffectiveActive(child);
        m_revision++;
    }

    public void MoveBefore(EntityHandle child, EntityHandle sibling, bool keepWorldTransform)
    {
        if (!keepWorldTransform)
        {
            MoveBefore(child, sibling);
            return;
        }

        if (!IsValid(child))
        {
            return;
        }

        Float4x4 childWorld = ComposeWorldMatrix(child);
        ulong before = m_revision;
        MoveBefore(child, sibling);
        if (m_revision != before)
        {
            ApplyWorldAsLocal(child, childWorld);
        }
    }

    /// A world matrix composed FRESH up the parent chain, independent of the cache, which is only
    /// current right after UpdateTransforms.
    public Float4x4 ComposeWorldMatrix(EntityHandle entity)
    {
        Float4x4 world = Float4x4.Identity();
        EntityHandle current = entity;
        while (IsValid(current))
        {
            world *= Tx(current.Index).Local.ToMatrix();
            current = Tx(current.Index).Parent;
        }

        return world;
    }

    /// The two pass world matrix update.
    ///
    /// First clear last frame's updated flags and snapshot the previous world matrix for anything
    /// that STOPPED moving; then recompute the dirty subtrees, parent before child.
    public void UpdateTransforms()
    {
        using ProfileScopeToken transformScope = GlobalProfiler.ProfileScope(
            "Scene.UpdateTransforms");

        uint count = (uint)m_transforms.Count;
        if (count == 0)
        {
            return;
        }

        foreach (uint index in m_transformsUpdatedThisFrame)
        {
            if (index >= (uint)m_transforms.Count)
            {
                continue;
            }

            Tx(index).UpdatedThisFrame = false;
            if (!Tx(index).Dirty && m_entities[(int)index].Alive)
            {
                Tx(index).PrevWorldMatrix = Tx(index).WorldMatrix;
            }
        }

        m_transformsUpdatedThisFrame.Clear();

        // Recurse from every dirty subtree TOP: a dirty entity whose parent is clean, or who has
        // none. MarkDirty propagates downward, so an interior dirty node always has a dirty
        // parent. A freshly REPARENTED entity under a clean parent is a top that a roots only scan
        // misses, and its world matrix would stay stale until something moved the parent, which is
        // how a pasted child ends up drawn at the origin.
        for (uint i = 0; i < count; i++)
        {
            if (!Tx(i).Dirty || !m_entities[(int)i].Alive)
            {
                continue;
            }

            EntityHandle parent = Tx(i).Parent;
            if (!parent.IsAssigned)
            {
                UpdateTransformRecursive(i, Float4x4.Identity());
            }
            else if (!Tx(parent.Index).Dirty)
            {
                // The parent is clean, so its cached world matrix is current.
                UpdateTransformRecursive(i, Tx(parent.Index).WorldMatrix);
            }
        }
    }

    // ---- change lists: moved, and activity ----
    //
    // A consumer that mirrors entities (a retained render scene, a spatial index) registers a list
    // once, and from then on every change of its kind appends the entity to it, once until the
    // consumer clears it. Entries are handles of the entity that changed: one destroyed since
    // reads as invalid (IsValid), never as the slot's next entity. Empty for an unknown list, and
    // BORROWED until the next change or clear.

    /// Moved: every world matrix recompute.
    public ChangeListId AddMovedList() => m_movedLists.Add();

    public void RemoveMovedList(ChangeListId list) => m_movedLists.Remove(list);

    public ReadOnlySpan<EntityHandle> Moved(ChangeListId list) => m_movedLists.Entries(list);

    public void ClearMoved(ChangeListId list) => m_movedLists.Clear(list);

    /// Activity: every entity whose effective activity flips (IsEffectivelyActive), whether its own
    /// flag changed, an ancestor's did, or a reparent put it under an inactive parent or out from
    /// under one. OnEntityActiveChanged tells only the entity whose own flag changed.
    public ChangeListId AddActivityList() => m_activityLists.Add();

    public void RemoveActivityList(ChangeListId list) => m_activityLists.Remove(list);

    public ReadOnlySpan<EntityHandle> ActivityChanged(ChangeListId list) =>
        m_activityLists.Entries(list);

    public void ClearActivityChanged(ChangeListId list) => m_activityLists.Clear(list);

    // ---- per scene systems ----

    /// Constructs and adds a system, one per type, which the scene OWNS. Its OnSceneCreate runs at
    /// once.
    public T AddSystem<T>()
        where T : SceneSystem, new()
    {
        T system = new T();
        m_systems.Add(system);
        m_systemsByType[typeof(T)] = system;
        InsertSortedSystem(system);
        system.AttachScene(this);
        system.OnSceneCreate(this);
        return system;
    }

    public T? GetSystem<T>()
        where T : SceneSystem =>
        m_systemsByType.TryGetValue(typeof(T), out SceneSystem? found) ? (T)found : null;

    public bool HasSystem<T>()
        where T : SceneSystem => m_systemsByType.ContainsKey(typeof(T));

    /// The world space box entity fills, as every system that measures entities
    /// (ISceneEntityBounds) answers it, merged: a mesh and its collider give the box holding both.
    /// False when no system has anything on the entity to measure.
    public bool EntityWorldBounds(EntityHandle entity, out AABB outBounds)
    {
        outBounds = AABB.Empty();
        bool any = false;
        foreach (SceneSystem system in m_sortedSystems)
        {
            ISceneEntityBounds? measures = system.AsEntityBounds;
            if ((measures != null) && measures.EntityBounds(this, entity, out AABB measured)
                && measured.IsValid())
            {
                outBounds = any ? Core.Math.Merge(outBounds, measured) : measured;
                any = true;
            }
        }

        return any;
    }

    /// The palette mesh is skinned with this frame, from the system that poses it
    /// (ISkinningPaletteSource). False when none does: the mesh draws in its bind pose.
    public bool FindSkinningPalette(EntityHandle mesh, out SkinningPalette outPalette)
    {
        outPalette = default;
        foreach (SceneSystem system in m_sortedSystems)
        {
            ISkinningPaletteSource? source = system.AsSkinningPaletteSource;
            if ((source != null) && source.SkinningPaletteOf(mesh, out outPalette)
                && (outPalette.BoneCount > 0))
            {
                return true;
            }
        }

        outPalette = default;
        return false;
    }

    /// Every palette source's PosedVersion together: it changes when any mesh of the scene starts
    /// or stops being posed, by any source, or a source comes or goes.
    public ulong SkinningPaletteVersion()
    {
        ulong hash = Hashing.FnvOffsetBasis;
        foreach (SceneSystem system in m_sortedSystems)
        {
            ISkinningPaletteSource? source = system.AsSkinningPaletteSource;
            if (source == null)
            {
                continue;
            }

            // The system is the source: its identity marks one coming or going. The Beef folded
            // its ADDRESS in; a C# object has no stable address, and the runtime's identity hash
            // is what stands for one. Unchecked because FNV relies on the multiply wrapping.
            hash = unchecked((hash ^ (ulong)(uint)RuntimeHelpers.GetHashCode(system))
                * Hashing.FnvPrime);
            hash = unchecked((hash ^ source.PosedVersion) * Hashing.FnvPrime);
        }

        return hash;
    }

    /// The closest hit of a ray on the scene's drawn surfaces, as every system that answers rays
    /// against what it draws (ISceneSurfaceQuery) finds it. False on a miss.
    public bool RaycastSurface(Float3 origin, Float3 direction, float maxDistance,
        Func<EntityHandle, bool>? accept, out SceneSurfaceHit outHit)
    {
        outHit = new SceneSurfaceHit();
        bool any = false;
        float reach = maxDistance;
        foreach (SceneSystem system in m_sortedSystems)
        {
            ISceneSurfaceQuery? query = system.AsSurfaceQuery;
            if ((query != null)
                && query.RaycastSurface(this, origin, direction, reach, accept,
                    out SceneSurfaceHit hit)
                && (hit.Distance <= reach))
            {
                // The next system need only beat it.
                reach = hit.Distance;
                outHit = hit;
                any = true;
            }
        }

        return any;
    }

    /// Visits every component manager, in UpdateOrder.
    public void ForEachManager(Action<ComponentManagerBase> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);

        foreach (SceneSystem system in m_sortedSystems)
        {
            ComponentManagerBase? manager = system.AsComponentManager;
            if (manager != null)
            {
                fn(manager);
            }
        }
    }

    /// The serializable manager with this id on disk, or null. What routes a component record back
    /// to its pool on load.
    public ComponentManagerBase? FindManagerBySerializationId(string typeId)
    {
        foreach (SceneSystem system in m_sortedSystems)
        {
            ComponentManagerBase? manager = system.AsComponentManager;
            if ((manager != null) && manager.IsSerializable
                && string.Equals(manager.SerializationTypeId, typeId, StringComparison.Ordinal))
            {
                return manager;
            }
        }

        return null;
    }

    /// The manager storing componentType, or null.
    ///
    /// This is the scene side of "get this entity's component of that type": a caller holds the
    /// scene, the entity and the manager, and re-resolves the LIVE component on every access.
    /// Never a stashed component reference: the pool swap removes, so one can move or, worse, come
    /// to name a different entity's component. The MANAGER is scene owned and stable for the
    /// scene's life, so this lookup happens once.
    public ComponentManagerBase? FindManagerByComponentType(Type componentType)
    {
        foreach (SceneSystem system in m_sortedSystems)
        {
            ComponentManagerBase? manager = system.AsComponentManager;
            if ((manager != null) && (manager.ComponentType == componentType))
            {
                return manager;
            }
        }

        return null;
    }

    /// The system whose settings block has the id settingsId, or null: for data that names a
    /// scene's settings as text (a property track's target).
    public SceneSystem? FindSystemBySettingsId(string settingsId)
    {
        if (string.IsNullOrEmpty(settingsId))
        {
            return null;
        }

        foreach (SceneSystem system in m_sortedSystems)
        {
            if (string.Equals(system.SettingsId, settingsId, StringComparison.Ordinal))
            {
                return system;
            }
        }

        return null;
    }

    /// The component manager whose component type's name is name, or null: for data that names a
    /// component as text (an animation track's target).
    public ComponentManagerBase? FindManagerByComponentName(string name)
    {
        foreach (SceneSystem system in m_sortedSystems)
        {
            ComponentManagerBase? manager = system.AsComponentManager;
            if ((manager?.ComponentType != null)
                && string.Equals(manager.ComponentType.Name, name, StringComparison.Ordinal))
            {
                return manager;
            }
        }

        return null;
    }

    /// Removes the system registered under systemType; a manager's pool goes with it. Returns
    /// whether there was one.
    ///
    /// The hot reload seam: a plugin contributed manager leaves a live scene BEFORE its module's
    /// registrations reverse, while the code that built it is still loaded.
    public bool RemoveSystem(Type systemType)
    {
        if (!m_systemsByType.Remove(systemType, out SceneSystem? system))
        {
            return false;
        }

        ComponentManagerBase? manager = system.AsComponentManager;
        if (manager != null)
        {
            // Its components go with it.
            _ = m_leavingManagers.Remove(manager);
        }

        _ = m_sortedSystems.Remove(system);
        if (m_systems.Remove(system))
        {
            (system as IDisposable)?.Dispose();
        }

        return true;
    }

    public bool RemoveSystem<T>()
        where T : SceneSystem => RemoveSystem(typeof(T));

    // ---- records awaiting the code that understands them ----

    public void AddUnresolvedComponent(UnresolvedComponent record) =>
        m_unresolvedComponents.Add(record);

    /// Moves out every record for typeId; the caller takes ownership of what it gets.
    public void TakeUnresolvedComponents(string typeId, List<UnresolvedComponent> outRecords)
    {
        ArgumentNullException.ThrowIfNull(outRecords);

        for (int i = m_unresolvedComponents.Count - 1; i >= 0; i--)
        {
            if (string.Equals(m_unresolvedComponents[i].TypeId, typeId,
                StringComparison.Ordinal))
            {
                outRecords.Add(m_unresolvedComponents[i]);
                m_unresolvedComponents.RemoveAt(i);
            }
        }
    }

    public void ClearUnresolvedComponents() => m_unresolvedComponents.Clear();

    public void ClearUnresolvedSettings() => m_unresolvedSettings.Clear();

    /// Moves out every unresolved component and settings record, in order; the caller takes
    /// ownership of what it gets.
    public void TakeUnresolvedRecords(List<UnresolvedComponent> outComponents,
        List<UnresolvedSettings> outSettings)
    {
        ArgumentNullException.ThrowIfNull(outComponents);
        ArgumentNullException.ThrowIfNull(outSettings);

        outComponents.AddRange(m_unresolvedComponents);
        m_unresolvedComponents.Clear();
        outSettings.AddRange(m_unresolvedSettings);
        m_unresolvedSettings.Clear();
    }

    public void AddUnresolvedSettings(UnresolvedSettings record) =>
        m_unresolvedSettings.Add(record);

    /// Moves out the record for systemId, if there is one. Ownership goes with it.
    public UnresolvedSettings? TakeUnresolvedSettings(string systemId)
    {
        for (int i = 0; i < m_unresolvedSettings.Count; i++)
        {
            if (string.Equals(m_unresolvedSettings[i].SystemId, systemId,
                StringComparison.Ordinal))
            {
                UnresolvedSettings record = m_unresolvedSettings[i];
                m_unresolvedSettings.RemoveAt(i);
                return record;
            }
        }

        return null;
    }

    public void SetRun(IRun? run)
    {
        if (m_runFlushQueued && (m_run != null) && !ReferenceEquals(m_run, run))
        {
            // The old run's flush would reach the scene through a run it left: the queued destroys
            // wait for the next step instead.
            m_run.Mutations.Cancel(this);
            m_runFlushQueued = false;
        }

        m_run = run;
    }

    // ---- entity events ----

    /// Adds a listener for this scene's entity events (borrowed; remove it before it goes). Not
    /// during a post. A sink already added is not added twice.
    public void AddEntityEventSink(IEntityEventSink sink)
    {
        Debug.Assert(!m_postingEntityEvent, "an entity event sink added during a post");
        foreach (IEntityEventSink existing in m_entityEventSinks)
        {
            if (ReferenceEquals(existing, sink))
            {
                return;
            }
        }

        m_entityEventSinks.Add(sink);
    }

    public void RemoveEntityEventSink(IEntityEventSink sink)
    {
        Debug.Assert(!m_postingEntityEvent, "an entity event sink removed during a post");
        for (int i = 0; i < m_entityEventSinks.Count; i++)
        {
            if (ReferenceEquals(m_entityEventSinks[i], sink))
            {
                m_entityEventSinks.RemoveAt(i);
                return;
            }
        }
    }

    /// Tells every sink, at once and in the order they were added. The scene stores nothing; each
    /// sink keeps its own queue and delivers at its own safe point.
    public void PostEntityEvent(EntityEvent entityEvent)
    {
        // A sink only takes the event in (it queues it); one that posted again would clear the
        // flag under the outer post, and the asserts on adding and removing sinks would miss it.
        Debug.Assert(!m_postingEntityEvent, "an entity event posted from a sink");
        m_postingEntityEvent = true;
        foreach (IEntityEventSink sink in m_entityEventSinks)
        {
            sink.OnEntityEvent(this, entityEvent);
        }

        m_postingEntityEvent = false;
    }

    // ---- play and edit state ----

    public void SetSimulationEnabled(bool enabled) => m_simulationEnabled = enabled;

    /// The fixed lane's step and its spiral of death clamp.
    public void SetFixedTiming(float step, uint maxSteps)
    {
        m_stepper.Step = step;
        m_stepper.MaxSteps = maxSteps;
    }

    /// The frame drive: accumulate scaledDelta, which is already context and scene scaled, run a
    /// fixed update per whole step, and publish the leftover as FixedAlpha. A test wanting exact
    /// control calls FixedUpdate itself.
    public uint AdvanceTime(float scaledDelta)
    {
        uint steps = m_stepper.Advance(scaledDelta);
        m_framesSinceFixedStep++;

        // The fixed step walks the scene as Update does: what it destroys waits for the end.
        bool outermost = !m_isUpdating;
        m_isUpdating = true;
        for (uint i = 0; i < steps; i++)
        {
            // Which step of the frame this is, for what reads once-a-frame edges (actions).
            RunFixedStep(i);
        }

        if (steps > 0)
        {
            m_framesSinceFixedStep = 0;
        }

        m_fixedAlpha = m_stepper.Alpha;
        if (outermost)
        {
            m_isUpdating = false;
            ProcessPendingDestroys();
        }

        return steps;
    }

    /// Enters play: simulation on, systems told.
    public void Start()
    {
        if (m_started)
        {
            return;
        }

        // Authored locals become world matrices BEFORE a system hears about it: world matrices are
        // identity until the first update, and a start callback that samples them, building a
        // physics body or reading a spawn point, must see the authored layout rather than
        // everything piled at the origin.
        UpdateTransforms();

        m_started = true;
        m_simulationEnabled = true;
        foreach (SceneSystem system in m_sortedSystems)
        {
            system.OnSceneStarted();
        }
    }

    public void Stop()
    {
        if (!m_started)
        {
            return;
        }

        foreach (SceneSystem system in m_sortedSystems)
        {
            system.OnSceneStopped();
        }

        m_started = false;
    }

    // ---- the update loop ----

    /// One frame: pending component initialisation, the gameplay phases, the transform recompute,
    /// extraction, then deferred destruction.
    ///
    /// Phases run in ScenePhase order and, within a phase, systems in UpdateOrder. A simulation
    /// only system is skipped while simulation is off.
    public void Update(float deltaTime)
    {
        using (GlobalProfiler.ProfileScope("Scene.Update"))
        {
            m_isUpdating = true;

            InitializePendingComponents();
            RunPhase(ScenePhase.PreUpdate, deltaTime);
            RunPhase(ScenePhase.Update, deltaTime);
            RunPhase(ScenePhase.AsyncUpdate, deltaTime);
            RunPhase(ScenePhase.PostUpdate, deltaTime);

            // The scene drains NO event bus: only the owning run scope does, since the scene has
            // no bus of its own.
            UpdateTransforms();
            RunPhase(ScenePhase.PostTransform, deltaTime);

            m_isUpdating = false;
            using (GlobalProfiler.ProfileScope("Scene.Cleanup"))
            {
                ProcessPendingDestroys();
            }
        }
    }

    public void FixedUpdate(float fixedDeltaTime)
    {
        foreach (SceneSystem system in m_sortedSystems)
        {
            if (system.IsSimulationOnly && !m_simulationEnabled)
            {
                continue;
            }

            system.OnFixedUpdate(fixedDeltaTime);
        }
    }

    /// Initialises components added since the last call, across every manager.
    public void InitializePendingComponents()
    {
        foreach (SceneSystem system in m_sortedSystems)
        {
            system.AsComponentManager?.InitializePendingComponents();
        }
    }

    // ---- internals ----

    /// A scope name per phase the update runs.
    private static string PhaseScopeName(ScenePhase phase) =>
        phase switch
        {
            ScenePhase.PreUpdate => "Scene.Phase.PreUpdate",
            ScenePhase.Update => "Scene.Phase.Update",
            ScenePhase.AsyncUpdate => "Scene.Phase.AsyncUpdate",
            ScenePhase.PostUpdate => "Scene.Phase.PostUpdate",
            ScenePhase.PostTransform => "Scene.Phase.PostTransform",
            _ => "Scene.Phase",
        };

    /// One fixed step with its frame published, which the pointer based context needs an address
    /// for: a local, so the frame lives across the call and no longer.
    private unsafe void RunFixedStep(uint index)
    {
        FixedStepFrame frame = new FixedStepFrame(index, m_framesSinceFixedStep);
        FixedStepFrame* previous = FixedStepFrames.Enter(&frame);
        FixedUpdate(m_stepper.Step);
        FixedStepFrames.Exit(previous);
    }

    /// One transform slot BY REFERENCE.
    ///
    /// The Beef wrote `mTransforms[i].Field = x` straight, because its List indexer gives a
    /// reference. A C# List indexer gives a copy, so a write through it would be lost; this is the
    /// one place that turns an index into a reference, and every transform write goes through it.
    private ref TransformData Tx(uint index) =>
        ref CollectionsMarshal.AsSpan(m_transforms)[(int)index];

    /// The pending destroys and leaving components go at the run's flush, queued once.
    private void QueueRunFlush()
    {
        if (m_runFlushQueued || (m_run == null))
        {
            return;
        }

        m_runFlushQueued = true;
        m_run.Mutations.Enqueue(this, () =>
        {
            m_runFlushQueued = false;
            ProcessPendingDestroys();
        });
    }

    private EntityHandle CreateEntityInternal(Guid id, string name)
    {
        uint index;
        if (m_freeList.Count != 0)
        {
            index = m_freeList[^1];
            m_freeList.RemoveAt(m_freeList.Count - 1);
        }
        else
        {
            index = (uint)m_entities.Count;
            m_entities.Add(new EntitySlot());
            m_transforms.Add(new TransformData());
        }

        EntitySlot slot = m_entities[(int)index];
        slot.Generation++;
        slot.Alive = true;
        slot.Active = true;

        // Created as an active ROOT, so there is no ancestor to dark it.
        slot.EffectiveActive = true;
        slot.PersistentId = id;
        slot.Name = name;

        // Identity local, no links, not dirty.
        Tx(index) = new TransformData();

        m_aliveCount++;
        m_revision++;

        EntityHandle handle = new EntityHandle(index, slot.Generation);
        m_idMap[id] = handle;

        // A new entity starts at the root.
        AppendToList(handle, ref m_firstRoot, ref m_lastRoot);
        return handle;
    }

    private void DestroyEntityImmediate(EntityHandle entity)
    {
        if (!IsValid(entity))
        {
            // Gone already (a destroy queued twice).
            return;
        }

        uint index = entity.Index;

        // The subtree goes first.
        DestroyChildren(index);

        RemoveFromParent(entity);

        // Managers free their components here.
        foreach (SceneSystem system in m_sortedSystems)
        {
            system.OnEntityDestroyed(entity);
        }

        // Its own hooks ran while it was still valid, so one may have parented an entity under it.
        // That child goes with it, as one moved in during a child's destroy does; left linked, it
        // would name the freed slot as its parent and sit in no child list and among no roots.
        DestroyChildren(index);

        EntitySlot slot = m_entities[(int)index];
        _ = m_idMap.Remove(slot.PersistentId);
        slot.Reset();

        // The slot's next entity is a different one: it is listed afresh when it changes. The
        // handle already listed stays, and reads as invalid.
        m_movedLists.Unlist(index);
        m_activityLists.Unlist(index);

        m_freeList.Add(index);
        m_aliveCount--;
        m_revision++;
        Tx(index) = new TransformData();
    }

    /// Destroys every child of the entity at index, following the list as hooks change it. The
    /// first child is read again after each one goes: each unlinks itself, and a destroy hook may
    /// have moved a sibling, so a next sibling read before the destroy could name an entity no
    /// longer there.
    private void DestroyChildren(uint index)
    {
        EntityHandle child = Tx(index).FirstChild;
        while (child.IsAssigned)
        {
            if (!IsValid(child))
            {
                // A link to the dead: cut.
                Tx(index).FirstChild = EntityHandle.Invalid;
                Tx(index).LastChild = EntityHandle.Invalid;
                break;
            }

            DestroyEntityImmediate(child);
            child = Tx(index).FirstChild;
        }
    }

    /// Recomputes the cached effective active bit for entity's whole subtree against its CURRENT
    /// parent chain.
    ///
    /// A branch whose own flag is false is not descended into: its descendants are already cached
    /// false whatever is above them, and that induction is what keeps the walk cheap.
    private void RefreshEffectiveActive(EntityHandle entity)
    {
        if (!IsValid(entity))
        {
            return;
        }

        EntityHandle parent = Tx(entity.Index).Parent;
        bool parentEffective = !parent.IsAssigned
            || m_entities[(int)parent.Index].EffectiveActive;

        Stack<(uint Index, bool ParentEffective)> stack = new Stack<(uint, bool)>();
        stack.Push((entity.Index, parentEffective));

        while (stack.Count != 0)
        {
            (uint index, bool itemParentEffective) = stack.Pop();
            EntitySlot slot = m_entities[(int)index];
            bool effective = slot.Active && itemParentEffective;

            if ((slot.EffectiveActive == effective) && !slot.Active)
            {
                continue;
            }

            if ((slot.EffectiveActive != effective) && m_activityLists.Any)
            {
                m_activityLists.Note(new EntityHandle(index, slot.Generation));
            }

            slot.EffectiveActive = effective;
            EntityHandle child = Tx(index).FirstChild;
            while (child.IsAssigned)
            {
                stack.Push((child.Index, effective));
                child = Tx(child.Index).NextSibling;
            }
        }
    }

    /// Marks an entity dirty, cascading DOWN the subtree.
    ///
    /// Down only: a parent is not moved by its child. Marking it too dirtied the parent's other
    /// children and, up the chain, the whole tree, so one moved entity recomputed (and reported as
    /// updated) everything under its root. UpdateTransforms starts from each dirty entity whose
    /// parent is clean, so a dirty subtree needs nothing marked above it.
    private void MarkDirty(EntityHandle entity)
    {
        if (!entity.IsAssigned || Tx(entity.Index).Dirty)
        {
            return;
        }

        Tx(entity.Index).Dirty = true;

        EntityHandle child = Tx(entity.Index).FirstChild;
        while (child.IsAssigned && IsValid(child))
        {
            EntityHandle next = Tx(child.Index).NextSibling;
            MarkDirty(child);
            child = next;
        }
    }

    /// Rewrites child's LOCAL transform so its world matrix stays childWorld under its current
    /// parent: the keep world half of a reparent. Row vector, so the local is the world times the
    /// parent's inverse.
    private void ApplyWorldAsLocal(EntityHandle child, Float4x4 childWorld)
    {
        EntityHandle parent = Tx(child.Index).Parent;
        Float4x4 local = parent.IsAssigned
            ? childWorld * Core.Math.Inverse(ComposeWorldMatrix(parent))
            : childWorld;
        SetLocalTransform(child, Transform.FromMatrix(local));
    }

    private void UpdateTransformRecursive(uint index, Float4x4 parentWorld)
    {
        Tx(index).PrevWorldMatrix = Tx(index).WorldMatrix;
        Tx(index).WorldMatrix = Tx(index).Local.ToMatrix() * parentWorld;
        Tx(index).Dirty = false;
        Tx(index).UpdatedThisFrame = true;
        m_transformsUpdatedThisFrame.Add(index);
        if (m_movedLists.Any)
        {
            m_movedLists.Note(new EntityHandle(index, m_entities[(int)index].Generation));
        }

        Float4x4 myWorld = Tx(index).WorldMatrix;
        EntityHandle child = Tx(index).FirstChild;
        while (child.IsAssigned && IsValid(child))
        {
            uint childIndex = child.Index;
            UpdateTransformRecursive(childIndex, myWorld);
            child = Tx(childIndex).NextSibling;
        }
    }

    /// O(1) append to a head and tail sibling list; the tail pointer is what avoids a walk.
    private void AppendToList(EntityHandle entity, ref EntityHandle head, ref EntityHandle tail)
    {
        Tx(entity.Index).NextSibling = EntityHandle.Invalid;
        Tx(entity.Index).PrevSibling = tail;

        if (!head.IsAssigned)
        {
            head = entity;
            tail = entity;
            return;
        }

        Tx(tail.Index).NextSibling = entity;
        tail = entity;
    }

    /// O(1) splice out through the back pointer, with no walk to find the predecessor.
    private void RemoveFromParent(EntityHandle child)
    {
        EntityHandle parent = Tx(child.Index).Parent;
        EntityHandle prev = Tx(child.Index).PrevSibling;
        EntityHandle next = Tx(child.Index).NextSibling;

        if (prev.IsAssigned)
        {
            Tx(prev.Index).NextSibling = next;
        }

        if (next.IsAssigned)
        {
            Tx(next.Index).PrevSibling = prev;
        }

        if (parent.IsAssigned)
        {
            if (Tx(parent.Index).FirstChild == child)
            {
                Tx(parent.Index).FirstChild = next;
            }

            if (Tx(parent.Index).LastChild == child)
            {
                Tx(parent.Index).LastChild = prev;
            }
        }
        else
        {
            if (m_firstRoot == child)
            {
                m_firstRoot = next;
            }

            if (m_lastRoot == child)
            {
                m_lastRoot = prev;
            }
        }

        Tx(child.Index).Parent = EntityHandle.Invalid;
        Tx(child.Index).NextSibling = EntityHandle.Invalid;
        Tx(child.Index).PrevSibling = EntityHandle.Invalid;
    }

    /// Whether entity IS ancestor or sits below it. Walked upward, which is the short direction.
    private bool IsDescendantOf(EntityHandle entity, EntityHandle ancestor)
    {
        EntityHandle current = entity;
        while (current.IsAssigned && IsValid(current))
        {
            if (current == ancestor)
            {
                return true;
            }

            current = Tx(current.Index).Parent;
        }

        return false;
    }

    private void RunPhase(ScenePhase phase, float deltaTime)
    {
        using ProfileScopeToken phaseScope = GlobalProfiler.ProfileScope(PhaseScopeName(phase));
        foreach (SceneSystem system in m_sortedSystems)
        {
            if (system.IsSimulationOnly && !m_simulationEnabled)
            {
                continue;
            }

            system.OnUpdate(phase, deltaTime);
        }
    }

    /// Insertion sort by UpdateOrder, ascending and STABLE: two systems with the same order keep
    /// the order they were added in, which is the only tie break an author controls.
    private void InsertSortedSystem(SceneSystem system)
    {
        m_sortedSystems.Add(system);
        int i = m_sortedSystems.Count - 1;
        while ((i > 0) && (m_sortedSystems[i - 1].UpdateOrder > system.UpdateOrder))
        {
            m_sortedSystems[i] = m_sortedSystems[i - 1];
            m_sortedSystems[i - 1] = system;
            i--;
        }
    }

    /// Destroys what was queued meanwhile, and what their destroy hooks queue, until none is left:
    /// no hook destroys under the walk of the subtree going.
    ///
    /// SNAPSHOT each round, because destroying a subtree can queue more, and the stale entries a
    /// nested destroy leaves behind are skipped by the validity check.
    private void ProcessPendingDestroys()
    {
        // The components marked leaving go first, each told as a removal tells it.
        if (m_leavingManagers.Count != 0)
        {
            ComponentManagerBase[] managers = [.. m_leavingManagers];
            m_leavingManagers.Clear();
            foreach (ComponentManagerBase manager in managers)
            {
                manager.RemoveLeaving();
            }
        }

        if (m_pendingDestroys.Count == 0)
        {
            return;
        }

        bool outermost = !m_isUpdating;
        m_isUpdating = true;
        List<EntityHandle> batch = [];
        while (m_pendingDestroys.Count != 0)
        {
            batch.Clear();
            batch.AddRange(m_pendingDestroys);
            m_pendingDestroys.Clear();

            foreach (EntityHandle entity in batch)
            {
                if (IsValid(entity))
                {
                    DestroyEntityImmediate(entity);
                }
            }
        }

        if (outermost)
        {
            m_isUpdating = false;
        }
    }
}
