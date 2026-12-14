using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Physics.Resource;

/// The runtime product a collider binds, which hands its geometry, and its cache when the world's
/// backend made it, to the world as a cooked shape.
public sealed class CollisionShape
{
    public ShapeGeometry Geometry { get; } = new ShapeGeometry();

    public string CacheBackend { get; set; } = "";

    /// AN ARRAY where the Beef had a List, so a body's `ShapeDesc.Cache` BORROWS it
    /// (`ReadOnlyMemory&lt;byte&gt;`, decision 33) instead of copying the cache every time a body
    /// is described. The factory assigns it once from the cooked record.
    public byte[] Cache { get; set; } = [];

    /// The geometry's triangles, three vertices each: what the gizmo, the page and the thumbnail
    /// draw.
    public List<Float3> Outline { get; } = [];

    public bool Convex => Geometry.Convex;

    /// Takes a cook's result, its outline included (a shape cooked in place, with no content
    /// database).
    public void Assign(CookedShape cooked)
    {
        ArgumentNullException.ThrowIfNull(cooked);

        Geometry.CopyFrom(cooked.Geometry);
        CacheBackend = cooked.CacheBackend;
        Cache = (byte[])cooked.Cache.Clone();
        Outline.Clear();
        Geometry.Triangles(Outline);
    }

    /// The cache when `backend` made it, else empty (the world builds from the geometry).
    /// BORROWED: the shape lives as long as the resource does, and a body reads it only while it
    /// is being created.
    public ReadOnlyMemory<byte> CacheFor(string backend)
    {
        if ((Cache.Length == 0) || (CacheBackend != backend))
        {
            return default;
        }

        return Cache;
    }
}
