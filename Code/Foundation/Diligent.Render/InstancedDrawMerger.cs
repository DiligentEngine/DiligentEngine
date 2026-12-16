using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Render;

/// Gathers a pass's instanced runs, joining those that record the same commands.
///
/// A mesh scene batches by material, but many of its draws do not differ by it: the depth prepass,
/// the shadows and the pick bind none for a plain opaque one, and the forward pass binds one group
/// for every material of the table with the same textures (MaterialTable). Objects each with a
/// material of their own then resolve to draws that differ only in which instances they read, and
/// are one draw here. What a run resolved to is compared rather than its materials, so anything a
/// material does change (its faces, a cut-out, wind, a program of its own) keeps its runs apart.
///
/// Used from one thread, a pass at a time, and kept for its capacity.
internal sealed class InstancedDrawMerger
{
    private readonly List<ResolvedDraw> m_draws = [];
    private readonly List<Group> m_groups = [];
    private readonly Dictionary<int, int> m_groupByHash = [];
    private readonly List<Entry> m_entries = [];
    private int m_openFirst;

    /// The joined runs, in the order the first of each came.
    public int GroupCount => m_groups.Count;

    public void Clear()
    {
        m_draws.Clear();
        m_groups.Clear();
        m_groupByHash.Clear();
        m_entries.Clear();
        m_openFirst = 0;
    }

    /// Starts a run: its draws (one per submesh range) are resolved into the returned list, with
    /// no instances yet, then Join finds its group.
    public List<ResolvedDraw> Open()
    {
        m_openFirst = m_draws.Count;
        return m_draws;
    }

    /// The group the opened run belongs to, a new one when none records the same; -1 when the run
    /// resolved to nothing.
    public int Join()
    {
        Span<ResolvedDraw> run = CollectionsMarshal.AsSpan(m_draws)[m_openFirst..];
        if (run.IsEmpty)
        {
            return -1;
        }

        int hash = Hash(run);
        int head = m_groupByHash.TryGetValue(hash, out int first) ? first : -1;
        for (int g = head; g >= 0; g = m_groups[g].NextOfHash)
        {
            if (Same(run, DrawsOf(g)))
            {
                CollectionsMarshal.SetCount(m_draws, m_openFirst);
                return g;
            }
        }

        m_groups.Add(new Group
        {
            FirstDraw = m_openFirst,
            DrawCount = run.Length,
            NextOfHash = head,
        });
        m_groupByHash[hash] = m_groups.Count - 1;
        return m_groups.Count - 1;
    }

    /// Adds an instance to a group, after those already in it.
    public void Add(int group, MeshDrawOffsets offsets)
    {
        m_entries.Add(new Entry { Group = group, Offsets = offsets });
        CollectionsMarshal.AsSpan(m_groups)[group].Count++;
    }

    public uint CountOf(int group) => m_groups[group].Count;

    /// Where the group's instances go: room for CountOf entries, and their offset in the buffer.
    /// A group given none is not drawn.
    public unsafe void Place(int group, MeshDrawOffsets* at, uint byteOffset)
    {
        ref Group placed = ref CollectionsMarshal.AsSpan(m_groups)[group];
        placed.At = at;
        placed.ByteOffset = byteOffset;
    }

    /// Writes every placed group's instances and appends its draws. Returns how many were appended.
    public unsafe uint Emit(List<ResolvedDraw> outDraws)
    {
        Span<Group> groups = CollectionsMarshal.AsSpan(m_groups);
        foreach (ref readonly Entry entry in CollectionsMarshal.AsSpan(m_entries))
        {
            ref Group group = ref groups[entry.Group];
            if (group.At != null)
            {
                group.At[group.Written++] = entry.Offsets;
            }
        }

        uint emitted = 0;
        for (int g = 0; g < groups.Length; g++)
        {
            if (groups[g].At == null)
            {
                continue;
            }

            foreach (ResolvedDraw resolved in DrawsOf(g))
            {
                ResolvedDraw draw = resolved;
                draw.DrawOffset = groups[g].ByteOffset;
                draw.InstanceCount = groups[g].Count;
                outDraws.Add(draw);
                emitted++;
            }
        }

        return emitted;
    }

    private Span<ResolvedDraw> DrawsOf(int group) =>
        CollectionsMarshal.AsSpan(m_draws).Slice(m_groups[group].FirstDraw,
            m_groups[group].DrawCount);

    private static int Hash(ReadOnlySpan<ResolvedDraw> run)
    {
        HashCode hash = new HashCode();
        foreach (ref readonly ResolvedDraw draw in run)
        {
            hash.Add(draw.Pso.Key);
            hash.Add(draw.MaterialSet.Key);
            hash.Add(draw.AlphaThreshold);
            hash.Add(draw.VertexBuffer0.Key);
            hash.Add(draw.VertexOffset0);
            hash.Add(draw.IndexBuffer.Key);
            hash.Add(draw.IndexOffset);
            hash.Add(draw.IndexCount);
        }

        return hash.ToHashCode();
    }

    private static bool Same(ReadOnlySpan<ResolvedDraw> a, ReadOnlySpan<ResolvedDraw> b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }

        for (int i = 0; i < a.Length; i++)
        {
            if (!SameButInstances(a[i], b[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// Every field of a draw but the instances it reads (DrawOffset and InstanceCount).
    private static bool SameButInstances(in ResolvedDraw a, in ResolvedDraw b) =>
        (a.Pso == b.Pso)
        && (a.ViewSet == b.ViewSet) && (a.ViewOffset == b.ViewOffset)
        && (a.ViewDynamic == b.ViewDynamic)
        && (a.DrawSet == b.DrawSet) && (a.DrawDynamic == b.DrawDynamic)
        && (a.MaterialSet == b.MaterialSet) && (a.ClusterSet == b.ClusterSet)
        && (a.AlphaThreshold == b.AlphaThreshold)
        && (a.VertexBuffer0 == b.VertexBuffer0) && (a.VertexOffset0 == b.VertexOffset0)
        && (a.VertexBuffer1 == b.VertexBuffer1) && (a.VertexOffset1 == b.VertexOffset1)
        && (a.IndexBuffer == b.IndexBuffer) && (a.IndexOffset == b.IndexOffset)
        && (a.IndexFormat == b.IndexFormat) && (a.IndexCount == b.IndexCount);

    private unsafe struct Group
    {
        public int FirstDraw;
        public int DrawCount;

        /// The next group whose draws hash alike, or -1.
        public int NextOfHash;

        public uint Count;
        public uint Written;
        public uint ByteOffset;
        public MeshDrawOffsets* At;
    }

    private struct Entry
    {
        public int Group;

        /// In the pass's layout: the pick's is the same sixteen bytes.
        public MeshDrawOffsets Offsets;
    }
}
