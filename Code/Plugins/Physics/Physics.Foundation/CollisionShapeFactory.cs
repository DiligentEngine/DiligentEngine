using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Resource;

namespace Diligent.Physics.Resource;

/// Builds a cooked collision shape into what a collider binds.
///
/// PURELY CPU: the geometry and the cache are handed to the world as they are, and only built
/// into a shape when a body is created from them, so nothing here touches the backend at all.
public sealed class CollisionShapeFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<CollisionShape>();

    public Type CookedType => typeof(CollisionShapeSource);

    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance) => BuildFrom(instance);

    public object? DecodeStage(Instance instance) => BuildFrom(instance);

    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    private static CollisionShape? BuildFrom(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        if (instance.ReadObject() is not CollisionShapeSource source)
        {
            return null;
        }

        CollisionShape shape = new CollisionShape();
        ShapeGeometry geometry = shape.Geometry;
        geometry.Convex = source.Convex;

        // The points are stored flat and read back in threes; a trailing partial point is dropped
        // rather than read past.
        int pointCount = source.Points.Count / 3;
        Float3[] points = new Float3[pointCount];
        for (int v = 0; v < pointCount; v++)
        {
            points[v] = new Float3(source.Points[(v * 3) + 0], source.Points[(v * 3) + 1],
                source.Points[(v * 3) + 2]);
        }

        geometry.Points = points;
        geometry.Indices = source.Indices.ToArray();
        geometry.TriangleSlots = source.TriangleSlots.ToArray();
        shape.CacheBackend = source.CacheBackend;
        shape.Cache = source.Cache.ToArray();
        geometry.Triangles(shape.Outline);

        return shape;
    }
}
