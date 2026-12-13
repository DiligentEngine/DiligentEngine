using System;
using System.Runtime.InteropServices;

namespace RecastNavigation;

/*
 * DebugUtils - Recast and Detour's own debug drawing: a heightfield, a region, a contour set, a
 * polygon mesh or a navigation mesh turned into primitives, through a sink the caller supplies.
 *
 * Source: https://github.com/recastnavigation/recastnavigation
 * License: zlib (recastnavigation/License.txt)
 *
 * Through the C wrapper (`recastnavigation-c/DebugUtils-c`), as the rest is.
 *
 * duDebugDraw IS AN ABSTRACT CLASS upstream, and that is the whole shape of this file: the
 * caller implements the sink, not the drawing. duCreateDebugDraw takes the six function pointers
 * it would have overridden, plus a userData carried back into each, and returns a handle that
 * every draw below writes through. So the engine's own line renderer, or an editor's, receives
 * the primitives and nothing here knows what they are drawn with.
 *
 * The callbacks are CALLED BACK FROM NATIVE CODE on the calling thread, so a managed one must be
 * [UnmanagedCallersOnly] and must not let an exception escape.
 */

/// What a begin starts: the primitive the vertices that follow make up.
public enum duDebugDrawPrimitives
{
    DU_DRAW_POINTS,
    DU_DRAW_LINES,
    DU_DRAW_TRIS,
    DU_DRAW_QUADS,
}

/// What a navigation mesh draw includes beyond the polygons.
[Flags]
public enum duDrawNavMeshFlags
{
    DU_DRAWNAVMESH_OFFMESHCONS = 0x01,
    DU_DRAWNAVMESH_CLOSEDLIST = 0x02,
    DU_DRAWNAVMESH_COLOR_TILES = 0x04,
}

/// The caller's draw sink, wrapping its six function pointers. Opaque, and the caller's to
/// destroy.
public struct duDebugDrawOpaque
{
}

/// DebugUtils' flat C surface, as `recastnavigation-c` exports it.
public static unsafe partial class DebugUtils
{
    public const string LibraryName = Recast.LibraryName;

    public const float DU_PI = 3.14159265f;

    // ---- The sink --------------------------------------------------------------------------

    /// The six overrides duDebugDraw would have had, as function pointers, each handed the
    /// userData given here. Any may be null, which the wrapper treats as a no-op.
    [LibraryImport(LibraryName, EntryPoint = "C_duCreateDebugDraw")]
    public static partial duDebugDrawOpaque* duCreateDebugDraw(void* userData,
        delegate* unmanaged[Cdecl]<void*, int, void> depthMaskFunc,
        delegate* unmanaged[Cdecl]<void*, int, void> textureFunc,
        delegate* unmanaged[Cdecl]<void*, duDebugDrawPrimitives, float, void> beginFunc,
        delegate* unmanaged[Cdecl]<void*, float, float, float, uint, void> vertexFunc,
        delegate* unmanaged[Cdecl]<void*, float, float, float, uint, float, float, void>
            vertexUVFunc,
        delegate* unmanaged[Cdecl]<void*, void> endFunc);

    [LibraryImport(LibraryName, EntryPoint = "C_duDestroyDebugDraw")]
    public static partial void duDestroyDebugDraw(duDebugDrawOpaque* dd);

    // ---- Colours ---------------------------------------------------------------------------

    /// A colour as the draws take it: ABGR packed, which is what the vertex callback receives.
    [LibraryImport(LibraryName, EntryPoint = "C_duRGBA")]
    public static partial uint duRGBA(int r, int g, int b, int a);

    [LibraryImport(LibraryName, EntryPoint = "C_duRGBAf")]
    public static partial uint duRGBAf(float fr, float fg, float fb, float fa);

    /// A distinct colour per integer, which is how a region or an area id is coloured.
    [LibraryImport(LibraryName, EntryPoint = "C_duIntToCol")]
    public static partial uint duIntToCol(int i, int a);

    [LibraryImport(LibraryName, EntryPoint = "C_duIntToColF")]
    public static partial void duIntToColF(int i, float* col);

    [LibraryImport(LibraryName, EntryPoint = "C_duMultCol")]
    public static partial uint duMultCol(uint col, uint d);

    [LibraryImport(LibraryName, EntryPoint = "C_duDarkenCol")]
    public static partial uint duDarkenCol(uint col);

    [LibraryImport(LibraryName, EntryPoint = "C_duLerpCol")]
    public static partial uint duLerpCol(uint ca, uint cb, uint u);

    [LibraryImport(LibraryName, EntryPoint = "C_duTransCol")]
    public static partial uint duTransCol(uint c, uint a);

    /// Six colours for a box's faces, top and sides shaded from the two given.
    [LibraryImport(LibraryName, EntryPoint = "C_duCalcBoxColors")]
    public static partial void duCalcBoxColors(uint* colors, uint colTop, uint colSide);

    // ---- Shapes ----------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawCylinderWire")]
    public static partial void duDebugDrawCylinderWire(duDebugDrawOpaque* dd, float minx,
        float miny, float minz, float maxx, float maxy, float maxz, uint col, float lineWidth);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawBoxWire")]
    public static partial void duDebugDrawBoxWire(duDebugDrawOpaque* dd, float minx, float miny,
        float minz, float maxx, float maxy, float maxz, uint col, float lineWidth);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawArc")]
    public static partial void duDebugDrawArc(duDebugDrawOpaque* dd, float x0, float y0,
        float z0, float x1, float y1, float z1, float h, float as0, float as1, uint col,
        float lineWidth);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawArrow")]
    public static partial void duDebugDrawArrow(duDebugDrawOpaque* dd, float x0, float y0,
        float z0, float x1, float y1, float z1, float as0, float as1, uint col,
        float lineWidth);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawCircle")]
    public static partial void duDebugDrawCircle(duDebugDrawOpaque* dd, float x, float y,
        float z, float r, uint col, float lineWidth);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawCross")]
    public static partial void duDebugDrawCross(duDebugDrawOpaque* dd, float x, float y,
        float z, float size, uint col, float lineWidth);

    /// Six colours, one per face: see duCalcBoxColors.
    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawBox")]
    public static partial void duDebugDrawBox(duDebugDrawOpaque* dd, float minx, float miny,
        float minz, float maxx, float maxy, float maxz, uint* fcol);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawCylinder")]
    public static partial void duDebugDrawCylinder(duDebugDrawOpaque* dd, float minx,
        float miny, float minz, float maxx, float maxy, float maxz, uint col);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawGridXZ")]
    public static partial void duDebugDrawGridXZ(duDebugDrawOpaque* dd, float ox, float oy,
        float oz, int w, int h, float size, uint col, float lineWidth);

    // ---- The same shapes, appended ---------------------------------------------------------

    // These add to a batch the CALLER has begun, which is what lets several shapes share one
    // begin and end rather than one each.

    [LibraryImport(LibraryName, EntryPoint = "C_duAppendCylinderWire")]
    public static partial void duAppendCylinderWire(duDebugDrawOpaque* dd, float minx,
        float miny, float minz, float maxx, float maxy, float maxz, uint col);

    [LibraryImport(LibraryName, EntryPoint = "C_duAppendBoxWire")]
    public static partial void duAppendBoxWire(duDebugDrawOpaque* dd, float minx, float miny,
        float minz, float maxx, float maxy, float maxz, uint col);

    [LibraryImport(LibraryName, EntryPoint = "C_duAppendBoxPoints")]
    public static partial void duAppendBoxPoints(duDebugDrawOpaque* dd, float minx, float miny,
        float minz, float maxx, float maxy, float maxz, uint col);

    [LibraryImport(LibraryName, EntryPoint = "C_duAppendArc")]
    public static partial void duAppendArc(duDebugDrawOpaque* dd, float x0, float y0, float z0,
        float x1, float y1, float z1, float h, float as0, float as1, uint col);

    [LibraryImport(LibraryName, EntryPoint = "C_duAppendArrow")]
    public static partial void duAppendArrow(duDebugDrawOpaque* dd, float x0, float y0,
        float z0, float x1, float y1, float z1, float as0, float as1, uint col);

    [LibraryImport(LibraryName, EntryPoint = "C_duAppendCircle")]
    public static partial void duAppendCircle(duDebugDrawOpaque* dd, float x, float y, float z,
        float r, uint col);

    [LibraryImport(LibraryName, EntryPoint = "C_duAppendCross")]
    public static partial void duAppendCross(duDebugDrawOpaque* dd, float x, float y, float z,
        float size, uint col);

    [LibraryImport(LibraryName, EntryPoint = "C_duAppendBox")]
    public static partial void duAppendBox(duDebugDrawOpaque* dd, float minx, float miny,
        float minz, float maxx, float maxy, float maxz, uint* fcol);

    [LibraryImport(LibraryName, EntryPoint = "C_duAppendCylinder")]
    public static partial void duAppendCylinder(duDebugDrawOpaque* dd, float minx, float miny,
        float minz, float maxx, float maxy, float maxz, uint col);

    // ---- Detour ----------------------------------------------------------------------------

    /// `flags` is duDrawNavMeshFlags, as the one byte the wrapper takes.
    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawNavMesh")]
    public static partial void duDebugDrawNavMesh(duDebugDrawOpaque* dd,
        dtNavMeshOpaque* mesh, byte flags);

    /// The mesh with the query's closed list shaded, which shows what a search touched.
    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawNavMeshWithClosedList")]
    public static partial void duDebugDrawNavMeshWithClosedList(duDebugDrawOpaque* dd,
        dtNavMeshOpaque* mesh, dtNavMeshQueryOpaque* query, byte flags);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawNavMeshNodes")]
    public static partial void duDebugDrawNavMeshNodes(duDebugDrawOpaque* dd,
        dtNavMeshQueryOpaque* query);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawNavMeshBVTree")]
    public static partial void duDebugDrawNavMeshBVTree(duDebugDrawOpaque* dd,
        dtNavMeshOpaque* mesh);

    /// The links across tile edges, which is what to look at when a path stops at a seam.
    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawNavMeshPortals")]
    public static partial void duDebugDrawNavMeshPortals(duDebugDrawOpaque* dd,
        dtNavMeshOpaque* mesh);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawNavMeshPolysWithFlags")]
    public static partial void duDebugDrawNavMeshPolysWithFlags(duDebugDrawOpaque* dd,
        dtNavMeshOpaque* mesh, ushort polyFlags, uint col);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawNavMeshPoly")]
    public static partial void duDebugDrawNavMeshPoly(duDebugDrawOpaque* dd,
        dtNavMeshOpaque* mesh, uint polyRef, uint col);

    // ---- Recast ----------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawTriMesh")]
    public static partial void duDebugDrawTriMesh(duDebugDrawOpaque* dd, float* verts,
        int nverts, int* tris, float* normals, int ntris, byte* flags, float texScale);

    /// The same mesh with the walkable triangles coloured by slope, which is the first thing to
    /// look at when a navmesh comes out empty.
    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawTriMeshSlope")]
    public static partial void duDebugDrawTriMeshSlope(duDebugDrawOpaque* dd, float* verts,
        int nverts, int* tris, float* normals, int ntris, float walkableSlopeAngle,
        float texScale);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawHeightfieldSolid")]
    public static partial void duDebugDrawHeightfieldSolid(duDebugDrawOpaque* dd,
        rcHeightfieldOpaque* hf);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawHeightfieldWalkable")]
    public static partial void duDebugDrawHeightfieldWalkable(duDebugDrawOpaque* dd,
        rcHeightfieldOpaque* hf);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawCompactHeightfieldSolid")]
    public static partial void duDebugDrawCompactHeightfieldSolid(duDebugDrawOpaque* dd,
        rcCompactHeightfieldOpaque* chf);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawCompactHeightfieldRegions")]
    public static partial void duDebugDrawCompactHeightfieldRegions(duDebugDrawOpaque* dd,
        rcCompactHeightfieldOpaque* chf);

    /// The distance field, which only exists after rcBuildDistanceField.
    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawCompactHeightfieldDistance")]
    public static partial void duDebugDrawCompactHeightfieldDistance(duDebugDrawOpaque* dd,
        rcCompactHeightfieldOpaque* chf);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawHeightfieldLayers")]
    public static partial void duDebugDrawHeightfieldLayers(duDebugDrawOpaque* dd,
        rcHeightfieldLayerSetOpaque* lset);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawRegionConnections")]
    public static partial void duDebugDrawRegionConnections(duDebugDrawOpaque* dd,
        rcContourSetOpaque* cset, float alpha);

    /// The contours BEFORE simplification, beside duDebugDrawContours: the pair is how an
    /// over-aggressive maxSimplificationError is seen.
    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawRawContours")]
    public static partial void duDebugDrawRawContours(duDebugDrawOpaque* dd,
        rcContourSetOpaque* cset, float alpha);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawContours")]
    public static partial void duDebugDrawContours(duDebugDrawOpaque* dd,
        rcContourSetOpaque* cset, float alpha);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawPolyMesh")]
    public static partial void duDebugDrawPolyMesh(duDebugDrawOpaque* dd,
        rcPolyMeshOpaque* mesh);

    [LibraryImport(LibraryName, EntryPoint = "C_duDebugDrawPolyMeshDetail")]
    public static partial void duDebugDrawPolyMeshDetail(duDebugDrawOpaque* dd,
        rcPolyMeshDetailOpaque* dmesh);
}
