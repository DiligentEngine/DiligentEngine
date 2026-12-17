using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core.Logging;
using Diligent.Core.Reflection;
using Diligent.Resource;

namespace Diligent.Scenes;

/// What a walk reading a pool is handed: the component, read-only, and the entity that owns it.
public delegate void ComponentReader<T>(in T component, EntityHandle owner)
    where T : struct;

/// What a walk writing a pool is handed: the component, by reference so a write lands in the pool,
/// and the entity that owns it.
public delegate void ComponentVisitor<T>(ref T component, EntityHandle owner)
    where T : struct;

/// What the mark check is asked: whether the component still matches what the consumer holds.
public delegate bool ComponentMatches<T>(ref T component, EntityHandle owner)
    where T : struct;

/// A typed component pool, stored as a SPARSE SET. T is plain value data.
///
///   Dense    a truly contiguous list with no holes, for cache friendly iteration and straight
///            extraction into a system or the GPU.
///   Owners   the owning entity per dense slot, parallel to it.
///   Sparse   entity index to dense index, for O(1) has, get and remove by entity.
///
/// Removal SWAPS THE LAST element into the hole, which is what keeps the dense list packed. A
/// component is referenced by its owning entity and never by a stashed reference, because the pool
/// moves under one. At most one component of type T per entity.
///
/// A manager needing stable addresses or polymorphism in the pool can swap the storage behind this
/// same surface with no consumer noticing.
///
/// THE POINTERS BECOME REFERENCES. The Beef handed out `T*` into its pool and told callers not to
/// keep one across a structural change. A C# pool is a managed array the collector may move, so
/// there is no pointer to hand out; `ref T` into it is the same transient view with the same rule,
/// and the compiler stops it being stored in a field. Absence is a NULL REF, tested with
/// Unsafe.IsNullRef, which is the pattern the framework itself uses for exactly this
/// (CollectionsMarshal.GetValueRefOrNullRef).
///
/// DISPOSE IT. The Beef swept its pool in a destructor so a component owning heap data was torn
/// down by the same hook a removal uses. A C# finalizer may not touch other managed objects, and
/// what a component owns is usually the collector's anyway; what still needs the hook is a
/// component holding something to release explicitly, so the sweep is Dispose and the scene
/// disposes its systems.
public class ComponentManager<T> : ComponentManagerBase, IDisposable
    where T : struct
{
    private const uint Invalid = 0xFFFFFFFF;

    /// A pass over the pool every few calls, not all at once.
    private const int CheckSlice = 64;

    /// Packed component data, no holes.
    private readonly List<T> m_dense = [];

    /// The owning entity per dense slot.
    private readonly List<EntityHandle> m_owners = [];

    /// entity index to dense index.
    private readonly Dictionary<uint, uint> m_sparse = [];

    /// Entities awaiting their initialisation hook.
    private readonly List<EntityHandle> m_pendingInit = [];

    /// Components marked leaving (MarkLeaving), removed by RemoveLeaving. Few, and only within a
    /// step.
    private readonly List<EntityHandle> m_leaving = [];

    /// Per dense slot: listed in m_marked. Moves with its component in a removal's swap.
    private readonly List<bool> m_markBits = [];

    /// Written since ClearMarked, for the consumer.
    private readonly List<EntityHandle> m_marked = [];

    /// Removed since ClearMarked, for the consumer.
    private readonly List<EntityHandle> m_removed = [];

    private bool m_marking;

    /// The consumer's Debug check (SetMarkCheck).
    private ComponentMatches<T>? m_markCheck;

    private int m_checkCursor;
    private bool m_disposed;

    /// Whether Marked runs the consumer's check: in Debug builds of this library.
    public static bool ChecksMarks =>
#if DEBUG
        true;
#else
        false;
#endif

    public override uint ComponentCount => (uint)m_dense.Count;

    public uint Count => (uint)m_dense.Count;

    /// The contiguous fast path: the packed components TO READ, and the owners parallel to them.
    /// The raw pool: a component marked leaving is in it until the step ends.
    public ReadOnlySpan<T> Dense => CollectionsMarshal.AsSpan(m_dense);

    /// The packed components TO WRITE, for a system that writes every one every frame (an animator
    /// advancing time): its writes are not seen, and a consumer of the manager reads it as changing
    /// every frame. Named so the choice shows where it is made.
    public Span<T> DenseUnmarked => CollectionsMarshal.AsSpan(m_dense);

    public ReadOnlySpan<EntityHandle> Owners => CollectionsMarshal.AsSpan(m_owners);

    public override ReadOnlySpan<EntityHandle> OwnerHandles => Owners;

    public override Type ComponentType => typeof(T);

    public override bool IsMarking => m_marking;

    /// Adds a component for entity, one per type per entity.
    ///
    /// Returns a REFERENCE into the pool, which is transient: do not keep it across a structural
    /// change, re-resolve through Get. Initialisation is DEFERRED to the next
    /// InitializePendingComponents, so a component can see its siblings before it runs.
    public ref T Add(EntityHandle entity)
    {
        // Taken off and given back before it left (a removeFrom, then addTo, in one step): it was
        // never taken off, so it keeps its values and is not destroyed.
        if ((m_leaving.Count != 0) && Unmark(entity))
        {
            uint kept = RawIndex(entity);

            // No hook tells of it, and its caller may write it.
            MarkIndex(kept);
            return ref CollectionsMarshal.AsSpan(m_dense)[(int)kept];
        }

        Debug.Assert(!HasComponent(entity), "one component of a type per entity");

        int slot = m_dense.Count;

        // CONSTRUCTED, not zeroed: a component's field initialisers are its defaults, and
        // `default` would silently replace them with zero. MEASURED: `new T()` under
        // `where T : struct` calls a declared parameterless constructor, and `default` does not.
        m_dense.Add(new T());
        m_owners.Add(entity);
        m_markBits.Add(false);
        m_sparse[entity.Index] = (uint)slot;
        m_pendingInit.Add(entity);
        OnComponentCreated(ref CollectionsMarshal.AsSpan(m_dense)[slot], entity);

        // Marked after the hook: the hook runs on the default value, and the caller fills the
        // component in after this returns, so its consumer reads it at its next sync. The hook may
        // have moved the pool, so the slot is found again.
        uint added = RawIndex(entity);
        MarkIndex(added);
        return ref CollectionsMarshal.AsSpan(m_dense)[(int)added];
    }

    public override bool HasComponent(EntityHandle entity) => DenseIndex(entity) != Invalid;

    public bool Has(EntityHandle entity) => HasComponent(entity);

    public override bool AddDefaultComponent(EntityHandle entity)
    {
        if (HasComponent(entity))
        {
            return false;
        }

        _ = Add(entity);
        return true;
    }

    /// The live component for entity TO READ, or a NULL REF when it is absent or the handle is
    /// stale (Unsafe.IsNullRef tells). Read-only, so a write has to go through Edit, where the
    /// manager sees it: a field assigned through this does not compile, and a method of T that may
    /// write is refused by the engine's analyzer (DLG1002), since it would write to a copy.
    public ref readonly T Get(EntityHandle entity) => ref Find(entity);

    /// The live component for entity TO WRITE, or a null ref when it is absent or the handle is
    /// stale. Marks it, when marking is on.
    public ref T Edit(EntityHandle entity)
    {
        uint index = DenseIndex(entity);
        if (index == Invalid)
        {
            return ref Unsafe.NullRef<T>();
        }

        MarkIndex(index);
        return ref CollectionsMarshal.AsSpan(m_dense)[(int)index];
    }

    /// The live component for entity to write, as Edit gives it, its writes unseen: for a system
    /// keeping runtime state derived from the component, as ForEachUnmarked is. A consumer that
    /// wrote its own caches through Edit would hear of them as changes. Named so the choice shows
    /// where it is made.
    public ref T EditUnmarked(EntityHandle entity) => ref Find(entity);

    public override object? GetComponentBoxed(EntityHandle entity)
    {
        uint index = DenseIndex(entity);
        return (index != Invalid) ? m_dense[(int)index] : null;
    }

    public override bool SetComponentBoxed(EntityHandle entity, object value)
    {
        if (value is not T typed)
        {
            return false;
        }

        uint index = DenseIndex(entity);
        if (index == Invalid)
        {
            return false;
        }

        m_dense[(int)index] = typed;
        MarkIndex(index);
        return true;
    }

    public override bool VisitReferences(EntityHandle entity, IReferenceVisitor visitor)
    {
        ref T component = ref Edit(entity);
        if (Unsafe.IsNullRef(ref component))
        {
            return false;
        }

        ReferenceWalk.Walk(ref component, visitor);
        return true;
    }

    public override void RemoveComponent(EntityHandle entity)
    {
        // A leaving one too: this is how it leaves.
        uint index = RawIndex(entity);
        if (index == Invalid)
        {
            return;
        }

        if (m_leaving.Count != 0)
        {
            _ = Unmark(entity);
        }

        int slot = (int)index;

        // Unlinked first, then the hook is told, on the value copied out: a hook (a behaviour's
        // onDestroy) may add or remove components of this manager, which moves the pool, so the
        // index found above and any reference into the pool are only good until it runs.
        T removed = m_dense[slot];

        // Swap the last element into the hole, which is what keeps the pool packed.
        int last = m_dense.Count - 1;
        if (slot != last)
        {
            m_dense[slot] = m_dense[last];
            m_owners[slot] = m_owners[last];

            // Its mark moves with it.
            m_markBits[slot] = m_markBits[last];
            m_sparse[m_owners[slot].Index] = (uint)slot;
        }

        m_dense.RemoveAt(last);
        m_owners.RemoveAt(last);

        // A listed entry for the removed one is dropped at the next Marked.
        m_markBits.RemoveAt(last);
        if (m_marking)
        {
            m_removed.Add(entity);
        }

        _ = m_sparse.Remove(entity.Index);

        OnComponentDestroyed(ref removed, entity);
    }

    public void Remove(EntityHandle entity) => RemoveComponent(entity);

    public override bool MarkLeaving(EntityHandle entity)
    {
        if (RawIndex(entity) == Invalid)
        {
            return false;
        }

        if (!IsLeaving(entity))
        {
            m_leaving.Add(entity);
        }

        return true;
    }

    public override void RemoveLeaving()
    {
        // Taken out first: a destroy hook may mark more, which a later call removes.
        EntityHandle[] leaving = [.. m_leaving];
        m_leaving.Clear();
        foreach (EntityHandle entity in leaving)
        {
            RemoveComponent(entity);
        }
    }

    /// Visits every component TO READ with its owning entity, dense and with no holes, passing by
    /// those leaving (MarkLeaving), one marked during the walk included. Read-only as Get is: a
    /// write goes through ForEachEdit.
    public void ForEach(ComponentReader<T> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);

        for (int i = 0; i < m_dense.Count; i++)
        {
            if ((m_leaving.Count == 0) || !IsLeaving(m_owners[i]))
            {
                fn(in CollectionsMarshal.AsSpan(m_dense)[i], m_owners[i]);
            }
        }
    }

    /// Visits every component TO WRITE, as ForEach does; each visited counts as written.
    public void ForEachEdit(ComponentVisitor<T> fn) => VisitEach(fn, m_marking);

    /// Visits every component to write, as ForEachEdit does, its writes unseen: for a system
    /// rebuilding runtime state derived from the component every frame, whose writes no consumer
    /// needs to hear. Named so the choice shows where it is made.
    public void ForEachUnmarked(ComponentVisitor<T> fn) => VisitEach(fn, false);

    public override void SetMarking(bool marking)
    {
        if (!marking)
        {
            ClearMarked();
        }

        m_marking = marking;
    }

    public override void Mark(EntityHandle entity)
    {
        uint index = DenseIndex(entity);
        if (index != Invalid)
        {
            MarkIndex(index);
        }
    }

    public override ReadOnlySpan<EntityHandle> Marked()
    {
        // Entries whose component left since (removed, or its slot now another's) are dropped
        // here, so a removal costs no search.
        int kept = 0;
        for (int k = 0; k < m_marked.Count; k++)
        {
            uint index = DenseIndex(m_marked[k]);
            if ((index != Invalid) && m_markBits[(int)index])
            {
                // Seen: a second entry for it is a duplicate.
                m_markBits[(int)index] = false;
                m_marked[kept++] = m_marked[k];
            }
        }

        if (kept < m_marked.Count)
        {
            m_marked.RemoveRange(kept, m_marked.Count - kept);
        }

        foreach (EntityHandle entity in m_marked)
        {
            m_markBits[(int)DenseIndex(entity)] = true;
        }

#if DEBUG
        CheckUnmarked();
#endif
        return CollectionsMarshal.AsSpan(m_marked);
    }

    public override ReadOnlySpan<EntityHandle> Removed() => CollectionsMarshal.AsSpan(m_removed);

    public override void ClearMarked()
    {
        m_removed.Clear();
        foreach (EntityHandle entity in m_marked)
        {
            uint index = RawIndex(entity);
            if (index != Invalid)
            {
                m_markBits[(int)index] = false;
            }
        }

        m_marked.Clear();
    }

    /// In Debug builds, Marked runs stillMatches over a slice of the unmarked components and logs
    /// one that no longer matches what the consumer holds: a write that went round Edit. It
    /// reports, never repairs, since a repair would hide the missing mark.
    public void SetMarkCheck(ComponentMatches<T>? stillMatches) => m_markCheck = stillMatches;

    /// The settings block's ids, and every component's: each one's Ref&lt;T&gt; fields, read by
    /// its generated walk, so whatever re-pointed one since it was bound is seen.
    public override void CollectResourceIds(HashSet<Guid> outIds)
    {
        base.CollectResourceIds(outIds);
        Span<T> components = CollectionsMarshal.AsSpan(m_dense);
        for (int i = 0; i < components.Length; i++)
        {
            ReferenceIds.Collect(ref components[i], outIds);
        }
    }

    /// Runs the initialisation hook for everything added since the last call, skipping anything
    /// already removed again.
    public override void InitializePendingComponents()
    {
        foreach (EntityHandle entity in m_pendingInit)
        {
            ref T component = ref Find(entity);
            if (!Unsafe.IsNullRef(ref component))
            {
                OnComponentInitialized(ref component, entity);
            }
        }

        m_pendingInit.Clear();
    }

    /// Sweeps whatever is still held, so a component that owns something to release is torn down
    /// by the same hook a removal uses.
    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;
        Span<T> dense = CollectionsMarshal.AsSpan(m_dense);
        for (int i = 0; i < dense.Length; i++)
        {
            OnComponentDestroyed(ref dense[i], m_owners[i]);
        }

        GC.SuppressFinalize(this);
    }

    /// entity's component, unseen as a write: the manager's own paths (initialisation, a save).
    protected ref T Find(EntityHandle entity)
    {
        uint index = DenseIndex(entity);
        if (index == Invalid)
        {
            return ref Unsafe.NullRef<T>();
        }

        return ref CollectionsMarshal.AsSpan(m_dense)[(int)index];
    }

    // ---- lifecycle hooks, on the MANAGER rather than the component ----

    protected virtual void OnComponentCreated(ref T component, EntityHandle entity)
    {
    }

    protected virtual void OnComponentInitialized(ref T component, EntityHandle entity)
    {
    }

    /// Told after a removed component left the pool, with its value: the manager no longer finds
    /// it, and the reference is to that value, not into the pool.
    protected virtual void OnComponentDestroyed(ref T component, EntityHandle entity)
    {
    }

    /// The visit the ForEach forms share; mark lists each visited as written.
    private void VisitEach(ComponentVisitor<T> fn, bool mark)
    {
        ArgumentNullException.ThrowIfNull(fn);

        for (int i = 0; i < m_dense.Count; i++)
        {
            if ((m_leaving.Count == 0) || !IsLeaving(m_owners[i]))
            {
                if (mark)
                {
                    MarkIndex((uint)i);
                }

                fn(ref CollectionsMarshal.AsSpan(m_dense)[i], m_owners[i]);
            }
        }
    }

    /// Lists the component at dense index index as written, once, when marking is on.
    private void MarkIndex(uint index)
    {
        if (m_marking && !m_markBits[(int)index])
        {
            m_markBits[(int)index] = true;
            m_marked.Add(m_owners[(int)index]);
        }
    }

    private void CheckUnmarked()
    {
        if ((m_markCheck == null) || (m_dense.Count == 0))
        {
            return;
        }

        Span<T> dense = CollectionsMarshal.AsSpan(m_dense);
        for (int n = 0; (n < CheckSlice) && (n < dense.Length); n++)
        {
            if (m_checkCursor >= dense.Length)
            {
                m_checkCursor = 0;
            }

            int index = m_checkCursor++;
            if (!m_markBits[index] && !m_markCheck(ref dense[index], m_owners[index]))
            {
                string component = typeof(T).Name;
                uint owner = m_owners[index].Index;
                GlobalLogger.Log(LogLevel.Error,
                    $"Scene: {component} on entity {owner} changed without a mark: a write went round Edit");
            }
        }
    }

    /// The dense index of a live, generation matching component not leaving, or Invalid.
    private uint DenseIndex(EntityHandle entity)
    {
        uint dense = RawIndex(entity);
        return ((dense != Invalid) && (m_leaving.Count != 0) && IsLeaving(entity))
            ? Invalid
            : dense;
    }

    /// Whether entity's component is marked leaving.
    private bool IsLeaving(EntityHandle entity)
    {
        foreach (EntityHandle leaving in m_leaving)
        {
            if (leaving == entity)
            {
                return true;
            }
        }

        return false;
    }

    private bool Unmark(EntityHandle entity)
    {
        for (int i = 0; i < m_leaving.Count; i++)
        {
            if (m_leaving[i] == entity)
            {
                m_leaving.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    /// The dense index of a live, generation matching component, leaving or not, or Invalid.
    private uint RawIndex(EntityHandle entity)
    {
        if (!m_sparse.TryGetValue(entity.Index, out uint dense))
        {
            return Invalid;
        }

        // The stored owner carries the WHOLE handle, so a stale one, whose slot was reused, fails
        // the generation check and reads as absent.
        return (m_owners[(int)dense] == entity) ? dense : Invalid;
    }
}
