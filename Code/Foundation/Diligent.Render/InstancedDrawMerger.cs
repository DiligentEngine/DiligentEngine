using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Render;

/// A run's per instance record in the pass's layout: sixteen bytes in every pass (the draw offsets,
/// or the pick's with the entity).
[InlineArray(4)]
public struct MergedInstance
{
    private uint m_word;

    public static MergedInstance From<TRecord>(TRecord record)
        where TRecord : unmanaged =>
        Unsafe.BitCast<TRecord, MergedInstance>(record);
}

/// A pass's instanced runs, joined where they record the same commands.
///
/// Meshes batch by material, but many draws do not differ by it: the depth prepass, the shadows
/// and the pick bind no material for a plain opaque mesh, so objects each with a material of their
/// own resolve to draws that differ only in which instances they read, and are one draw here. What
/// a run resolved to is compared rather than its materials, so anything a material does change
/// (its faces, a cut-out, a depth program of its own) keeps its runs apart.
///
/// Used from one thread, a pass at a time, and kept for its capacity: Clear, then for each run
/// Open, resolve its draws into the list Open answers (no instances yet), Join (or JoinLast, where
/// the order drawn is seen), and Add its instances to the group; then Place each group's instances and Emit.
public sealed unsafe class InstancedDrawMerger
{
    private readonly List<ResolvedDraw> m_draws = [];
    private readonly List<Group> m_groups = [];

    /// The newest group of each hash; the others of it follow by Group.NextOfHash.
    private readonly Dictionary<ulong, int> m_groupByHash = [];

    private readonly List<Entry> m_entries = [];

    private int m_openFirst;

    public int GroupCount => m_groups.Count;

    public void Clear()
    {
        m_draws.Clear();
        m_groups.Clear();
        m_groupByHash.Clear();
        m_entries.Clear();
        m_openFirst = 0;
    }

    /// Starts a run: its draws (one per submesh range) are resolved into the returned list.
    public List<ResolvedDraw> Open()
    {
        m_openFirst = m_draws.Count;
        return m_draws;
    }

    /// The group the opened run belongs to, a new one when none records the same; -1 when the run
    /// resolved to nothing.
    public int Join()
    {
        int length = m_draws.Count - m_openFirst;
        if (length == 0)
        {
            return -1;
        }

        ulong hash = Hash(m_openFirst, length);
        int head = m_groupByHash.TryGetValue(hash, out int found) ? found : -1;
        for (int g = head; g >= 0; g = m_groups[g].NextOfHash)
        {
            Group group = m_groups[g];
            if (Same(m_openFirst, length, group.FirstDraw, group.DrawCount))
            {
                // The run is the group's already.
                m_draws.RemoveRange(m_openFirst, length);
                return g;
            }
        }

        m_groups.Add(new Group
        {
            FirstDraw = m_openFirst,
            DrawCount = length,
            NextOfHash = head,
        });
        int id = m_groups.Count - 1;
        m_groupByHash[hash] = id;
        return id;
    }

    /// As Join, but only the group before it can take the run, so draws whose order is seen keep it:
    /// instances of one draw are drawn in theirs.
    public int JoinLast()
    {
        int length = m_draws.Count - m_openFirst;
        if (length == 0)
        {
            return -1;
        }

        int last = m_groups.Count - 1;
        if ((last >= 0)
            && Same(m_openFirst, length, m_groups[last].FirstDraw, m_groups[last].DrawCount))
        {
            m_draws.RemoveRange(m_openFirst, length);
            return last;
        }

        m_groups.Add(new Group
        {
            FirstDraw = m_openFirst,
            DrawCount = length,
            NextOfHash = -1,
        });
        return last + 1;
    }

    /// Adds an instance to a group, after those already in it. `TRecord` is the pass's own sixteen
    /// byte record.
    public void Add<TRecord>(int group, TRecord record)
        where TRecord : unmanaged
    {
        m_entries.Add(new Entry(group, MergedInstance.From(record)));
        CollectionsMarshal.AsSpan(m_groups)[group].Count++;
    }

    public uint CountOf(int group) => m_groups[group].Count;

    /// Where the group's instances go: room for CountOf records, and their offset in the buffer
    /// the draws bind. A group given none is not drawn.
    public void Place(int group, void* at, uint byteOffset)
    {
        ref Group placed = ref CollectionsMarshal.AsSpan(m_groups)[group];
        placed.At = (MergedInstance*)at;
        placed.ByteOffset = byteOffset;
    }

    /// Writes every placed group's instances and appends its draws, each reading the group's
    /// instances. Answers how many draws it appended.
    public uint Emit(List<ResolvedDraw> outDraws)
    {
        System.Span<Group> groups = CollectionsMarshal.AsSpan(m_groups);
        foreach (ref readonly Entry entry in CollectionsMarshal.AsSpan(m_entries))
        {
            ref Group group = ref groups[entry.Group];
            if (group.At != null)
            {
                group.At[group.Written++] = entry.Instance;
            }
        }

        uint emitted = 0;
        foreach (ref readonly Group group in groups)
        {
            if (group.At == null)
            {
                continue;
            }

            for (int d = 0; d < group.DrawCount; d++)
            {
                ResolvedDraw draw = m_draws[group.FirstDraw + d];
                draw.DrawOffset = group.ByteOffset;
                draw.InstanceCount = group.Count;
                outDraws.Add(draw);
                emitted++;
            }
        }

        return emitted;
    }

    /// Every field of a draw but the instances it reads (DrawOffset and InstanceCount).
    private static bool SameButInstances(in ResolvedDraw a, in ResolvedDraw b) =>
        (a.Pso == b.Pso) && (a.ViewSet == b.ViewSet) && (a.ViewOffset == b.ViewOffset)
        && (a.ViewDynamic == b.ViewDynamic) && (a.DrawSet == b.DrawSet)
        && (a.DrawDynamic == b.DrawDynamic) && (a.MaterialSet == b.MaterialSet)
        && (a.ClusterSet == b.ClusterSet) && a.AlphaThreshold.Equals(b.AlphaThreshold)
        && (a.VertexBuffer0 == b.VertexBuffer0) && (a.VertexOffset0 == b.VertexOffset0)
        && (a.VertexBuffer1 == b.VertexBuffer1) && (a.VertexOffset1 == b.VertexOffset1)
        && (a.IndexBuffer == b.IndexBuffer) && (a.IndexOffset == b.IndexOffset)
        && (a.IndexFormat == b.IndexFormat) && (a.IndexCount == b.IndexCount);

    private static ulong Mix(ulong hash, ulong value) => (hash ^ value) * 1099511628211ul;

    private ulong Hash(int first, int length)
    {
        ulong hash = 1469598103934665603ul;
        foreach (ref readonly ResolvedDraw draw in
            CollectionsMarshal.AsSpan(m_draws).Slice(first, length))
        {
            hash = Mix(hash, draw.Pso.Key);
            hash = Mix(hash, draw.MaterialSet.Key);
            hash = Mix(hash, draw.VertexBuffer0.Key);
            hash = Mix(hash, draw.VertexOffset0);
            hash = Mix(hash, draw.IndexBuffer.Key);
            hash = Mix(hash, draw.IndexOffset);
            hash = Mix(hash, draw.IndexCount);
        }

        return hash;
    }

    private bool Same(int a, int lengthA, int b, int lengthB)
    {
        if (lengthA != lengthB)
        {
            return false;
        }

        System.Span<ResolvedDraw> draws = CollectionsMarshal.AsSpan(m_draws);
        for (int i = 0; i < lengthA; i++)
        {
            if (!SameButInstances(draws[a + i], draws[b + i]))
            {
                return false;
            }
        }

        return true;
    }

    private struct Group
    {
        public int FirstDraw;
        public int DrawCount;

        /// The next group whose draws hash alike, or -1.
        public int NextOfHash;

        public uint Count;
        public uint Written;
        public uint ByteOffset;
        public MergedInstance* At;
    }

    private readonly struct Entry
    {
        public readonly int Group;
        public readonly MergedInstance Instance;

        public Entry(int group, MergedInstance instance)
        {
            Group = group;
            Instance = instance;
        }
    }
}
