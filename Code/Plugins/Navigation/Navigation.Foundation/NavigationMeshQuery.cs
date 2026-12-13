using System;
using Diligent.Core;
using RecastNavigation;
using static RecastNavigation.Detour;

namespace Navigation;

/// Pathfinding against a mesh, which it BORROWS: the mesh must outlive it.
public sealed unsafe class NavigationMeshQuery : IDisposable
{
    /// The polygons one search may pass through, and the corners one straight path may have.
    private const int MaxPathPolys = 256;
    private const int MaxStraightPath = 256;

    /// The nodes the search may open. More finds a way round more, and costs more to hold.
    private const int MaxNodes = 2048;

    /// How far a world point may sit off the mesh and still snap onto it. Taller than it is
    /// wide, because a point is far more often above or below the floor than beside it.
    private static readonly float[] HalfExtents = [2.0f, 4.0f, 2.0f];

    private dtNavMeshQueryOpaque* m_query;

    /// The default: everything included, and every area at unit cost.
    private dtQueryFilterOpaque* m_filter;

    public NavigationMeshQuery(NavigationMesh? mesh)
    {
        if ((mesh == null) || !mesh.IsValid)
        {
            return;
        }

        dtNavMeshQueryOpaque* query = dtAllocNavMeshQuery();
        if (query == null)
        {
            return;
        }

        if (dtStatusFailed(dtNavMeshQueryInit(query, mesh.NativeHandle, MaxNodes)) != 0)
        {
            dtFreeNavMeshQuery(query);
            return;
        }

        dtQueryFilterOpaque* filter = dtAllocQueryFilter();
        if (filter == null)
        {
            dtFreeNavMeshQuery(query);
            return;
        }

        m_query = query;
        m_filter = filter;
    }

    public bool IsValid => m_query != null;

    /// The nearest point ON the mesh, within the search box. False when there is none.
    public bool FindNearestPoint(Float3 point, out Float3 outPoint)
    {
        outPoint = new Float3(0.0f, 0.0f, 0.0f);
        if (m_query == null)
        {
            return false;
        }

        float* p = stackalloc float[3] { point.X, point.Y, point.Z };
        float* nearest = stackalloc float[3];
        uint reference = 0;

        fixed (float* extents = HalfExtents)
        {
            uint status = dtNavMeshQueryFindNearestPoly(m_query, p, extents, m_filter,
                &reference, nearest);
            if ((dtStatusFailed(status) != 0) || (reference == 0))
            {
                return false;
            }
        }

        outPoint = new Float3(nearest[0], nearest[1], nearest[2]);
        return true;
    }

    /// A path from one point to another.
    ///
    /// Ok with a COMPLETE path when the destination is reachable; Ok with an incomplete one
    /// when the corners lead only to the nearest reachable point, which is reported rather
    /// than failed; NotFound when either end has no polygon within the search box.
    public Result FindPath(Float3 start, Float3 end, NavigationPath outPath)
    {
        ArgumentNullException.ThrowIfNull(outPath);

        outPath.Clear();
        if (m_query == null)
        {
            return ErrorCode.Internal;
        }

        float* startPos = stackalloc float[3] { start.X, start.Y, start.Z };
        float* endPos = stackalloc float[3] { end.X, end.Y, end.Z };
        float* startNearest = stackalloc float[3];
        float* endNearest = stackalloc float[3];
        uint startRef = 0;
        uint endRef = 0;

        fixed (float* extents = HalfExtents)
        {
            uint s1 = dtNavMeshQueryFindNearestPoly(m_query, startPos, extents, m_filter,
                &startRef, startNearest);
            uint s2 = dtNavMeshQueryFindNearestPoly(m_query, endPos, extents, m_filter,
                &endRef, endNearest);
            if ((dtStatusFailed(s1) != 0) || (dtStatusFailed(s2) != 0) || (startRef == 0)
                || (endRef == 0))
            {
                return ErrorCode.NotFound;
            }
        }

        uint* pathPolys = stackalloc uint[MaxPathPolys];
        int pathCount = 0;
        uint found = dtNavMeshQueryFindPath(m_query, startRef, endRef, startNearest, endNearest,
            m_filter, pathPolys, &pathCount, MaxPathPolys);
        if ((dtStatusFailed(found) != 0) || (pathCount == 0))
        {
            return ErrorCode.NotFound;
        }

        // Reachable only when the corridor actually ENDS on the destination's polygon.
        // Detour also flags a partial result, and both are checked: either one alone has
        // missed a case in practice.
        bool partial = (dtStatusDetail(found, DT_PARTIAL_RESULT) != 0)
            || (pathPolys[pathCount - 1] != endRef);

        float* straight = stackalloc float[MaxStraightPath * 3];
        byte* straightFlags = stackalloc byte[MaxStraightPath];
        uint* straightRefs = stackalloc uint[MaxStraightPath];
        int straightCount = 0;
        uint pulled = dtNavMeshQueryFindStraightPath(m_query, startNearest, endNearest,
            pathPolys, pathCount, straight, straightFlags, straightRefs, &straightCount,
            MaxStraightPath, 0);
        if (dtStatusFailed(pulled) != 0)
        {
            return ErrorCode.Internal;
        }

        for (int i = 0; i < straightCount; i++)
        {
            outPath.Corners.Add(new Float3(straight[(i * 3) + 0], straight[(i * 3) + 1],
                straight[(i * 3) + 2]));
        }

        outPath.Complete = !partial;
        return Result.Ok;
    }

    public void Dispose()
    {
        if (m_filter != null)
        {
            dtFreeQueryFilter(m_filter);
            m_filter = null;
        }

        if (m_query != null)
        {
            dtFreeNavMeshQuery(m_query);
            m_query = null;
        }
    }
}
