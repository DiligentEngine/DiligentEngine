// Generated from SDL3's SDL_rect.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * The structure that defines a point (using integers).
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_GetRectEnclosingPoints
 * \sa SDL_PointInRect
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_Point
{
    public int x;
    public int y;
}
/*
 * The structure that defines a point (using floating point values).
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_GetRectEnclosingPointsFloat
 * \sa SDL_PointInRectFloat
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_FPoint
{
    public float x;
    public float y;
}
/*
 * A rectangle, with the origin at the upper left (using integers).
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_RectEmpty
 * \sa SDL_RectsEqual
 * \sa SDL_HasRectIntersection
 * \sa SDL_GetRectIntersection
 * \sa SDL_GetRectAndLineIntersection
 * \sa SDL_GetRectUnion
 * \sa SDL_GetRectEnclosingPoints
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_Rect
{
    public int x;
    public int y;
    public int w;
    public int h;
}
/*
 * A rectangle stored using floating point values.
 *
 * The origin of the coordinate space is in the top-left, with increasing
 * values moving down and right. The properties `x` and `y` represent the
 * coordinates of the top-left corner of the rectangle.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_RectEmptyFloat
 * \sa SDL_RectsEqualFloat
 * \sa SDL_RectsEqualEpsilon
 * \sa SDL_HasRectIntersectionFloat
 * \sa SDL_GetRectIntersectionFloat
 * \sa SDL_GetRectAndLineIntersectionFloat
 * \sa SDL_GetRectUnionFloat
 * \sa SDL_GetRectEnclosingPointsFloat
 * \sa SDL_PointInRectFloat
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_FRect
{
    public float x;
    public float y;
    public float w;
    public float h;
}

public static unsafe partial class SDL
{
    /*
     * Determine whether two rectangles intersect.
     *
     * If either pointer is NULL the function will return false.
     *
     * \param A an SDL_Rect structure representing the first rectangle.
     * \param B an SDL_Rect structure representing the second rectangle.
     * \returns true if there is an intersection, false otherwise.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetRectIntersection
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasRectIntersection(SDL_Rect* A, SDL_Rect* B);

    /*
     * Calculate the intersection of two rectangles.
     *
     * If `result` is NULL then this function will return false.
     *
     * \param A an SDL_Rect structure representing the first rectangle.
     * \param B an SDL_Rect structure representing the second rectangle.
     * \param result an SDL_Rect structure filled in with the intersection of
     *               rectangles `A` and `B`.
     * \returns true if there is an intersection, false otherwise.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_HasRectIntersection
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetRectIntersection(SDL_Rect* A, SDL_Rect* B, SDL_Rect* result);

    /*
     * Calculate the union of two rectangles.
     *
     * \param A an SDL_Rect structure representing the first rectangle.
     * \param B an SDL_Rect structure representing the second rectangle.
     * \param result an SDL_Rect structure filled in with the union of rectangles
     *               `A` and `B`.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetRectUnion(SDL_Rect* A, SDL_Rect* B, SDL_Rect* result);

    /*
     * Calculate a minimal rectangle enclosing a set of points.
     *
     * If `clip` is not NULL then only points inside of the clipping rectangle are
     * considered.
     *
     * \param points an array of SDL_Point structures representing points to be
     *               enclosed.
     * \param count the number of structures in the `points` array.
     * \param clip an SDL_Rect used for clipping or NULL to enclose all points.
     * \param result an SDL_Rect structure filled in with the minimal enclosing
     *               rectangle.
     * \returns true if any points were enclosed or false if all the points were
     *          outside of the clipping rectangle.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetRectEnclosingPoints(SDL_Point* points, int count, SDL_Rect* clip, SDL_Rect* result);

    /*
     * Calculate the intersection of a rectangle and line segment.
     *
     * This function is used to clip a line segment to a rectangle. A line segment
     * contained entirely within the rectangle or that does not intersect will
     * remain unchanged. A line segment that crosses the rectangle at either or
     * both ends will be clipped to the boundary of the rectangle and the new
     * coordinates saved in `X1`, `Y1`, `X2`, and/or `Y2` as necessary.
     *
     * \param rect an SDL_Rect structure representing the rectangle to intersect.
     * \param X1 a pointer to the starting X-coordinate of the line.
     * \param Y1 a pointer to the starting Y-coordinate of the line.
     * \param X2 a pointer to the ending X-coordinate of the line.
     * \param Y2 a pointer to the ending Y-coordinate of the line.
     * \returns true if there is an intersection, false otherwise.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetRectAndLineIntersection(SDL_Rect* rect, int* X1, int* Y1, int* X2, int* Y2);

    /*
     * Determine whether two rectangles intersect with float precision.
     *
     * If either pointer is NULL the function will return false.
     *
     * \param A an SDL_FRect structure representing the first rectangle.
     * \param B an SDL_FRect structure representing the second rectangle.
     * \returns true if there is an intersection, false otherwise.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetRectIntersection
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasRectIntersectionFloat(SDL_FRect* A, SDL_FRect* B);

    /*
     * Calculate the intersection of two rectangles with float precision.
     *
     * If `result` is NULL then this function will return false.
     *
     * \param A an SDL_FRect structure representing the first rectangle.
     * \param B an SDL_FRect structure representing the second rectangle.
     * \param result an SDL_FRect structure filled in with the intersection of
     *               rectangles `A` and `B`.
     * \returns true if there is an intersection, false otherwise.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_HasRectIntersectionFloat
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetRectIntersectionFloat(SDL_FRect* A, SDL_FRect* B, SDL_FRect* result);

    /*
     * Calculate the union of two rectangles with float precision.
     *
     * \param A an SDL_FRect structure representing the first rectangle.
     * \param B an SDL_FRect structure representing the second rectangle.
     * \param result an SDL_FRect structure filled in with the union of rectangles
     *               `A` and `B`.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetRectUnionFloat(SDL_FRect* A, SDL_FRect* B, SDL_FRect* result);

    /*
     * Calculate a minimal rectangle enclosing a set of points with float
     * precision.
     *
     * If `clip` is not NULL then only points inside of the clipping rectangle are
     * considered.
     *
     * \param points an array of SDL_FPoint structures representing points to be
     *               enclosed.
     * \param count the number of structures in the `points` array.
     * \param clip an SDL_FRect used for clipping or NULL to enclose all points.
     * \param result an SDL_FRect structure filled in with the minimal enclosing
     *               rectangle.
     * \returns true if any points were enclosed or false if all the points were
     *          outside of the clipping rectangle.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetRectEnclosingPointsFloat(SDL_FPoint* points, int count, SDL_FRect* clip, SDL_FRect* result);

    /*
     * Calculate the intersection of a rectangle and line segment with float
     * precision.
     *
     * This function is used to clip a line segment to a rectangle. A line segment
     * contained entirely within the rectangle or that does not intersect will
     * remain unchanged. A line segment that crosses the rectangle at either or
     * both ends will be clipped to the boundary of the rectangle and the new
     * coordinates saved in `X1`, `Y1`, `X2`, and/or `Y2` as necessary.
     *
     * \param rect an SDL_FRect structure representing the rectangle to intersect.
     * \param X1 a pointer to the starting X-coordinate of the line.
     * \param Y1 a pointer to the starting Y-coordinate of the line.
     * \param X2 a pointer to the ending X-coordinate of the line.
     * \param Y2 a pointer to the ending Y-coordinate of the line.
     * \returns true if there is an intersection, false otherwise.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetRectAndLineIntersectionFloat(SDL_FRect* rect, float* X1, float* Y1, float* X2, float* Y2);
}
