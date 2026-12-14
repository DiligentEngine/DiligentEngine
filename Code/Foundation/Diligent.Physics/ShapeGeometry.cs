using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Physics;

/// A cooked shape's geometry, in no backend's terms: the truth every backend builds its shape
/// from. A convex hull is its corner points with its faces as triangles over them; a triangle mesh
/// is its vertices, its triangles and a material slot per triangle.
///
/// ARRAYS where the Beef held lists, so a body's `ShapeDesc.Geometry` BORROWS them as memory
/// (decision 33) instead of copying the geometry every time a body is described. A cook assigns
/// them once.
public sealed class ShapeGeometry
{
    public bool Convex { get; set; }

    public Float3[] Points { get; set; } = [];

    /// Three per triangle, counter-clockwise seen from outside.
    public uint[] Indices { get; set; } = [];

    /// A mesh's material slot per triangle (empty: all nought); a hull has none.
    public uint[] TriangleSlots { get; set; } = [];

    public void Clear()
    {
        Convex = false;
        Points = [];
        Indices = [];
        TriangleSlots = [];
    }

    public void CopyFrom(ShapeGeometry other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Convex = other.Convex;
        Points = (Float3[])other.Points.Clone();
        Indices = (uint[])other.Indices.Clone();
        TriangleSlots = (uint[])other.TriangleSlots.Clone();
    }

    /// The geometry as a body description carries it: memory over these arrays, which must
    /// outlive the view.
    public ShapeGeometryView View =>
        new ShapeGeometryView(Convex, Points, Indices, TriangleSlots);

    /// The triangles, three positions each, appended: what an outline or a thumbnail draws.
    public void Triangles(List<Float3> outTriangles) => View.Triangles(outTriangles);
}

/// A ShapeGeometry as a body description carries it: memory over arrays the caller keeps. A
/// `ReadOnlyMemory` rather than the Beef's span, because a struct field cannot be a span.
public struct ShapeGeometryView
{
    public bool Convex;
    public ReadOnlyMemory<Float3> Points;
    public ReadOnlyMemory<uint> Indices;
    public ReadOnlyMemory<uint> TriangleSlots;

    public ShapeGeometryView()
    {
        Convex = false;
        Points = default;
        Indices = default;
        TriangleSlots = default;
    }

    public ShapeGeometryView(bool convex, ReadOnlyMemory<Float3> points,
        ReadOnlyMemory<uint> indices, ReadOnlyMemory<uint> triangleSlots)
    {
        Convex = convex;
        Points = points;
        Indices = indices;
        TriangleSlots = triangleSlots;
    }

    /// The triangles, three positions each, appended; an index past the points reads as the
    /// origin.
    public readonly void Triangles(List<Float3> outTriangles)
    {
        ArgumentNullException.ThrowIfNull(outTriangles);

        ReadOnlySpan<Float3> points = Points.Span;
        ReadOnlySpan<uint> indices = Indices.Span;
        for (int i = 0; (i + 2) < indices.Length; i += 3)
        {
            for (int v = 0; v < 3; v++)
            {
                uint index = indices[i + v];
                outTriangles.Add((index < (uint)points.Length) ? points[(int)index]
                    : new Float3(0, 0, 0));
            }
        }
    }
}

/// What a cook makes: the geometry, and the backend's prepared form of it (Jolt's saved shape),
/// which loads faster than building from the geometry. CacheBackend names the backend that made
/// the cache.
public sealed class CookedShape
{
    public ShapeGeometry Geometry { get; } = new ShapeGeometry();

    public string CacheBackend { get; set; } = "";

    /// An array for the same reason as the geometry's: a body borrows it.
    public byte[] Cache { get; set; } = [];

    public void Clear()
    {
        Geometry.Clear();
        CacheBackend = "";
        Cache = [];
    }
}

/// The backend this library builds its worlds on.
public static class PhysicsBackend
{
    /// Its id ("jolt"), as a cooked shape's CacheBackend names it.
    public const string Id = "jolt";
}
