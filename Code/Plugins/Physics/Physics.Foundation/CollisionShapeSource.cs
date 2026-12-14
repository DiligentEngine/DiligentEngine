using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;

namespace Diligent.Physics.Resource;

/// The cooked record for a collision shape: the geometry (the truth, in no backend's terms) and
/// one backend's prepared form of it as a cache. Points are flat floats, three per point; the
/// indices are three per triangle (a hull's faces, or the mesh).
///
/// Version 2: the geometry replaced the backend's blob and its outline.
[Serialized(2)]
public sealed partial class CollisionShapeSource
{
    /// A hull, which may be dynamic, rather than a triangle mesh.
    public bool Convex;

    public List<float> Points = [];

    public List<uint> Indices = [];

    /// A mesh's material slot per triangle (empty: all nought).
    public List<uint> TriangleSlots = [];

    /// The backend that made Cache ("jolt"); empty: none.
    public string CacheBackend = "";

    /// That backend's binary shape state.
    public List<byte> Cache = [];

    /// Takes a cook's result.
    public void Assign(CookedShape cooked)
    {
        ArgumentNullException.ThrowIfNull(cooked);

        ShapeGeometry geometry = cooked.Geometry;
        Convex = geometry.Convex;
        Points.Clear();
        foreach (Float3 p in geometry.Points)
        {
            Points.Add(p.X);
            Points.Add(p.Y);
            Points.Add(p.Z);
        }

        Indices.Clear();
        Indices.AddRange(geometry.Indices);
        TriangleSlots.Clear();
        TriangleSlots.AddRange(geometry.TriangleSlots);
        CacheBackend = cooked.CacheBackend;
        Cache.Clear();
        Cache.AddRange(cooked.Cache);
    }
}
