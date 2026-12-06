using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.VG;

/// Keeps tessellated geometry for reuse across frames, evicting the least recently used.
///
/// Tessellation is the expensive part of drawing a path, and a user interface redraws mostly the
/// same shapes every frame. Caching by IDENTITY rather than by content means a path that has not
/// changed costs a lookup.
public sealed class PathCache
{
    private readonly Dictionary<ulong, CachedPath> m_cache = [];
    private int m_capacity = 256;
    private long m_accessCounter;

    public PathCache(int capacity = 256) => m_capacity = capacity;

    public int Count => m_cache.Count;

    /// Appends the path's filled mesh, tessellating it if what is cached does not match.
    public void GetOrTessellateFill(Path path, Color color, FillRule fillRule, bool antiAlias,
        List<VGVertex> outVertices, List<uint> outIndices, float tolerance = 0.25f)
    {
        CachedPath cached = GetOrCreate(path);
        cached.LastAccessTime = m_accessCounter++;

        if (cached.FillMatches(color, fillRule, antiAlias, tolerance))
        {
            cached.GetFillMesh(out ReadOnlySpan<VGVertex> cachedVertices,
                out ReadOnlySpan<uint> cachedIndices);
            Append(outVertices, outIndices, cachedVertices, cachedIndices);
            return;
        }

        List<VGVertex> vertices = [];
        List<uint> indices = [];
        FillTessellator.Tessellate(path, fillRule, color, antiAlias, vertices, indices, tolerance);

        ReadOnlySpan<VGVertex> freshVertices = CollectionsMarshal.AsSpan(vertices);
        ReadOnlySpan<uint> freshIndices = CollectionsMarshal.AsSpan(indices);
        cached.SetFillData(freshVertices, freshIndices, color, fillRule, antiAlias, tolerance);
        Append(outVertices, outIndices, freshVertices, freshIndices);
    }

    /// The stroke twin.
    ///
    /// The dash pattern, the dash offset and the tolerance are all part of the match, so a caller
    /// that changes only the dashing gets the dashing it asked for rather than what the entry was
    /// last tessellated with.
    public void GetOrTessellateStroke(Path path, Color color, StrokeStyle style,
        ReadOnlySpan<float> dashPattern, bool antiAlias, List<VGVertex> outVertices,
        List<uint> outIndices, float tolerance = 0.25f)
    {
        CachedPath cached = GetOrCreate(path);
        cached.LastAccessTime = m_accessCounter++;

        if (cached.StrokeMatches(color, style, dashPattern, antiAlias, tolerance))
        {
            cached.GetStrokeMesh(out ReadOnlySpan<VGVertex> cachedVertices,
                out ReadOnlySpan<uint> cachedIndices);
            Append(outVertices, outIndices, cachedVertices, cachedIndices);
            return;
        }

        List<VGVertex> vertices = [];
        List<uint> indices = [];

        List<FlattenedSubPath> subPaths = [];
        PathFlattener.Flatten(path, tolerance, subPaths);

        // Each subpath is stroked on its own, so a shape of several contours gets caps and joins
        // per contour rather than one run joining them all.
        foreach (FlattenedSubPath subPath in subPaths)
        {
            if (subPath.Points.Count >= 2)
            {
                StrokeTessellator.Tessellate(CollectionsMarshal.AsSpan(subPath.Points),
                    subPath.IsClosed, style, dashPattern, antiAlias, color, vertices, indices);
            }
        }

        ReadOnlySpan<VGVertex> freshVertices = CollectionsMarshal.AsSpan(vertices);
        ReadOnlySpan<uint> freshIndices = CollectionsMarshal.AsSpan(indices);
        cached.SetStrokeData(freshVertices, freshIndices, color, style, dashPattern, antiAlias,
            tolerance);
        Append(outVertices, outIndices, freshVertices, freshIndices);
    }

    /// Marks one path's geometry stale, so the next request retessellates.
    public void Invalidate(Path path)
    {
        if (m_cache.TryGetValue(path.InstanceId, out CachedPath? cached))
        {
            cached.Invalidate();
        }
    }

    public void Clear()
    {
        m_cache.Clear();
        m_accessCounter = 0;
    }

    public void SetCapacity(int capacity)
    {
        m_capacity = capacity;
        EvictIfNeeded();
    }

    /// Copies a cached mesh onto the end of the output, REBASING its indices: the cached ones start
    /// at zero, and the output already holds other geometry.
    private static void Append(List<VGVertex> outVertices, List<uint> outIndices,
        ReadOnlySpan<VGVertex> vertices, ReadOnlySpan<uint> indices)
    {
        uint baseIndex = (uint)outVertices.Count;
        outVertices.AddRange(vertices);

        foreach (uint index in indices)
        {
            outIndices.Add(baseIndex + index);
        }
    }

    private CachedPath GetOrCreate(Path path)
    {
        if (m_cache.TryGetValue(path.InstanceId, out CachedPath? existing))
        {
            return existing;
        }

        EvictIfNeeded();

        CachedPath created = new CachedPath();
        m_cache[path.InstanceId] = created;
        return created;
    }

    /// Evicts down to the capacity, oldest first.
    ///
    /// A linear scan per eviction: the cache holds a few hundred entries and evicts rarely, so a
    /// heap would cost more to maintain than it saves.
    private void EvictIfNeeded()
    {
        while (m_cache.Count >= m_capacity)
        {
            ulong oldestKey = 0;
            long oldestTime = long.MaxValue;
            bool found = false;

            foreach (KeyValuePair<ulong, CachedPath> entry in m_cache)
            {
                if (entry.Value.LastAccessTime >= oldestTime)
                {
                    continue;
                }

                oldestTime = entry.Value.LastAccessTime;
                oldestKey = entry.Key;
                found = true;
            }

            if (!found)
            {
                break;
            }

            m_cache.Remove(oldestKey);
        }
    }
}
