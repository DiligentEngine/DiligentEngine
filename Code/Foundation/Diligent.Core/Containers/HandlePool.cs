using System;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Diligent.Core;

/// Names a value in a <see cref="HandlePool{TTag, T}"/> by its slot and the slot's generation.
/// Plain data: copied, compared and hashed as two integers. The tag makes a buffer's handle a
/// different type from a texture's.
///
/// The generation's top 8 bits are the id of the pool that made the handle, its low 24 bits the
/// slot's count. A pool bumps a slot's count when it frees the slot, so every copy of the handle
/// goes stale at once, and a handle from another pool of its type fails on the id.
public readonly struct Handle<TTag> : IEquatable<Handle<TTag>>
{
    public const uint InvalidIndex = 0xFFFFFFFF;

    public Handle()
    {
        Index = InvalidIndex;
        Generation = 0;
    }

    public Handle(uint index, uint generation)
    {
        Index = index;
        Generation = generation;
    }

    public uint Index { get; }

    public uint Generation { get; }

    public static Handle<TTag> Invalid => new Handle<TTag>();

    /// Assigned by a pool once; says nothing of whether its value is still there (the pool's Get
    /// and IsLive answer that). By the generation, which a pool never makes 0 (its id is 1 to
    /// 255): a handle zeroed as a field, an array element or a `default` is invalid too.
    public bool IsValid => Generation != 0;

    /// The id of the pool that made it (1 to 255).
    public uint PoolId => Generation >> HandlePoolIds.PoolIdShift;

    /// Its slot's count when it was made.
    public uint Count => Generation & HandlePoolIds.CountMask;

    /// The index and generation as one number: what tells two handles apart.
    public ulong Key => ((ulong)Generation << 32) | Index;

    public bool Equals(Handle<TTag> other) => Index == other.Index && Generation == other.Generation;

    public override bool Equals(object? obj) => obj is Handle<TTag> other && Equals(other);

    public override int GetHashCode() => (int)Key;

    public static bool operator ==(Handle<TTag> a, Handle<TTag> b) => a.Equals(b);

    public static bool operator !=(Handle<TTag> a, Handle<TTag> b) => !a.Equals(b);

    public override string ToString() => $"Handle<{typeof(TTag).Name}>({Index}, {Generation:X8})";
}

/// The ids of the live pools of each handle type: a pool stamps its id into its handles, so a
/// handle used on another pool of its type fails there.
public static class HandlePoolIds
{
    public const int PoolIdShift = 24;
    public const uint CountMask = (1u << PoolIdShift) - 1;

    /// Ids 1 to 255; 0 is never a pool's.
    public const uint PoolIdCount = 256;

    private static readonly Lock s_lock = new Lock();

    // WEAK IN ITS KEYS: a type of a project's own code, loaded into a collectible context, is
    // let go of with that context; a strong key here kept the context alive after its unload.
    private static readonly ConditionalWeakTable<Type, bool[]> s_taken = new();

    /// The lowest id free for handles of <paramref name="tag"/>; 0 when all 255 are taken.
    public static uint Claim(Type tag)
    {
        lock (s_lock)
        {
            if (!s_taken.TryGetValue(tag, out bool[]? taken))
            {
                taken = new bool[PoolIdCount];
                s_taken.AddOrUpdate(tag, taken);
            }

            for (uint id = 1; id < PoolIdCount; id++)
            {
                if (!taken[id])
                {
                    taken[id] = true;
                    return id;
                }
            }

            return 0;
        }
    }

    /// Frees <paramref name="id"/> for the next pool of <paramref name="tag"/>'s handles.
    public static void Release(Type tag, uint id)
    {
        lock (s_lock)
        {
            if (s_taken.TryGetValue(tag, out bool[]? taken) && id < PoolIdCount)
            {
                taken[id] = false;
            }
        }
    }
}

/// Values of T in slots, named by <see cref="Handle{TTag}"/>.
///
/// Allocate stores a value and names it; Free takes it out and makes every copy of its handle
/// stale; Get answers a reference to the value, or a null reference for a handle that is invalid,
/// freed, or another pool's. A slot whose count would wrap is retired, never reused. The pool
/// holds its values and never disposes one: Free hands a value back for its owner to deal with,
/// and values left when the pool goes are the owner's to have taken out first (ForEach).
///
/// Threads: Allocate and Free are the owner's to serialize. Get and IsLive may run on other
/// threads at the same time as Allocate: slots live in fixed pages that never move, each page
/// published once, and a slot's count is read with acquire ordering. Freeing a handle another
/// thread is still reading is the owner's mistake, as with any value it destroys.
///
/// The Beef freed its pages in a destructor; here the pages are the collector's and what Dispose
/// is for is the pool id, of which there are only 255 per handle type. A pool that is never
/// disposed holds its id until the process ends.
public sealed class HandlePool<TTag, T> : IDisposable
{
    public const uint PageSize = 256;
    public const uint DefaultMaxSlots = 1 << 18; // 262,144

    private struct Slot
    {
        /// The count a live handle of this slot carries; the next one to hand out while the slot
        /// is free; 0 before its first use and once retired.
        public uint Count;
        public uint NextFree;

        /// The owner's (Allocate, Free, ForEach), never read by a lookup.
        public bool Live;
        public T Value;
    }

    private readonly Slot[]?[] m_pages;
    private readonly uint m_pageCount;
    private uint m_slotCount; // slots ever used: the high-water mark
    private uint m_freeHead = Handle<TTag>.InvalidIndex;
    private uint m_live;
    private uint m_poolId;

    public HandlePool(uint maxSlots = DefaultMaxSlots)
    {
        m_pageCount = (Base.Max(maxSlots, 1u) + PageSize - 1) / PageSize;
        m_pages = new Slot[]?[m_pageCount];
        m_poolId = HandlePoolIds.Claim(typeof(TTag));
        if (m_poolId == 0)
        {
            throw new InvalidOperationException(
                $"HandlePool: 255 pools of {typeof(TTag).Name} handles are alive already.");
        }
    }

    /// Stores <paramref name="value"/> and names it; Invalid when every slot is taken or retired.
    public Handle<TTag> Allocate(T value)
    {
        uint index;
        bool fresh = false;
        if (m_freeHead != Handle<TTag>.InvalidIndex)
        {
            index = m_freeHead;
            m_freeHead = SlotAt(index).NextFree;
        }
        else
        {
            if (m_slotCount >= m_pageCount * PageSize)
            {
                return Handle<TTag>.Invalid;
            }

            index = m_slotCount;
            if (index % PageSize == 0)
            {
                AddPage(index / PageSize);
            }

            m_slotCount++;
            fresh = true;
        }

        ref Slot slot = ref SlotAt(index);
        slot.Value = value;
        slot.Live = true;
        m_live++;

        // A freed slot already holds the count its next handle carries (Free bumped it, and no
        // handle has it yet); a fresh one gets its first, after the value is in place.
        if (fresh)
        {
            Volatile.Write(ref slot.Count, 1);
        }

        uint count = slot.Count;
        return new Handle<TTag>(index, (m_poolId << HandlePoolIds.PoolIdShift) | count);
    }

    /// Takes the value out, handing it back, and makes every copy of <paramref name="handle"/>
    /// stale. False, with nothing done, for a handle that is not live here.
    public bool Free(Handle<TTag> handle, out T value)
    {
        value = default!;

        ref Slot slot = ref LiveSlot(handle);
        if (Unsafe.IsNullRef(ref slot))
        {
            return false;
        }

        uint count = slot.Count;

        // Stale first, then emptied: a reader that sees the new count never reads the value.
        Volatile.Write(ref slot.Count, count == HandlePoolIds.CountMask ? 0 : count + 1); // 0: retired
        value = slot.Value;
        slot.Value = default!;
        slot.Live = false;
        m_live--;

        if (count != HandlePoolIds.CountMask)
        {
            slot.NextFree = m_freeHead;
            m_freeHead = handle.Index;
        }

        return true;
    }

    /// Free, the value dropped: for values that need nothing done as they go.
    public bool Free(Handle<TTag> handle) => Free(handle, out _);

    /// A reference to the value <paramref name="handle"/> names, or a null reference when it is
    /// invalid, freed, or another pool's. Test it with Unsafe.IsNullRef, or use
    /// <see cref="TryGet"/>, or ask <see cref="IsLive"/> first.
    ///
    /// The Beef returned a pointer. A reference is the C# counterpart that the collector tracks,
    /// so the value may be a managed type and the slot still never moves out from under it.
    public ref T Get(Handle<TTag> handle)
    {
        ref Slot slot = ref LiveSlot(handle);
        if (Unsafe.IsNullRef(ref slot))
        {
            return ref Unsafe.NullRef<T>();
        }

        return ref slot.Value;
    }

    /// A copy of the value, for the callers that want one rather than a reference into the pool.
    public bool TryGet(Handle<TTag> handle, out T value)
    {
        ref T stored = ref Get(handle);
        if (Unsafe.IsNullRef(ref stored))
        {
            value = default!;
            return false;
        }

        value = stored;
        return true;
    }

    public bool IsLive(Handle<TTag> handle) => !Unsafe.IsNullRef(ref LiveSlot(handle));

    /// How many values are stored.
    public uint Count => m_live;

    public bool IsEmpty => m_live == 0;

    /// The id this pool stamps into its handles (1 to 255).
    public uint PoolId => m_poolId;

    /// Calls <paramref name="visit"/> with each stored value and its handle, in slot order. The
    /// owner's thread, with no Allocate or Free from inside it.
    public void ForEach(Action<Handle<TTag>, T> visit)
    {
        ArgumentNullException.ThrowIfNull(visit);

        for (uint index = 0; index < m_slotCount; index++)
        {
            ref Slot slot = ref SlotAt(index);
            if (!slot.Live)
            {
                continue;
            }

            visit(
                new Handle<TTag>(index, (m_poolId << HandlePoolIds.PoolIdShift) | slot.Count),
                slot.Value);
        }
    }

    /// Hands this pool's id back. The values it still holds are the owner's to have taken out.
    public void Dispose()
    {
        if (m_poolId != 0)
        {
            HandlePoolIds.Release(typeof(TTag), m_poolId);
            m_poolId = 0;
        }
    }

    private void AddPage(uint page)
    {
        Slot[] slots = new Slot[PageSize];
        for (uint i = 0; i < PageSize; i++)
        {
            slots[i].NextFree = Handle<TTag>.InvalidIndex;
        }

        Volatile.Write(ref m_pages[page], slots);
    }

    private ref Slot SlotAt(uint index)
    {
        Slot[]? slots = Volatile.Read(ref m_pages[index / PageSize]);
        if (slots is null)
        {
            return ref Unsafe.NullRef<Slot>();
        }

        return ref slots[index % PageSize];
    }

    private ref Slot LiveSlot(Handle<TTag> handle)
    {
        if (!handle.IsValid
            || handle.PoolId != m_poolId
            || handle.Count == 0
            || handle.Index / PageSize >= m_pageCount)
        {
            return ref Unsafe.NullRef<Slot>();
        }

        ref Slot slot = ref SlotAt(handle.Index);

        // The count alone decides: a free slot holds the count its next handle will carry, which
        // no handle has yet, and a retired one holds 0, which none ever has.
        if (Unsafe.IsNullRef(ref slot) || Volatile.Read(ref slot.Count) != handle.Count)
        {
            return ref Unsafe.NullRef<Slot>();
        }

        return ref slot;
    }
}
