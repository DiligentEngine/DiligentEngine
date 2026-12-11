using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Resource;

namespace Diligent.Physics.Resource;

/// Builds a cooked collision shape into what a collider binds.
///
/// PURELY CPU: the blob is handed to the world as bytes and only restored when a body is created
/// from it, so nothing here touches the backend at all.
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

        CollisionShape shape = new CollisionShape { Convex = source.Convex };
        shape.Blob = source.ShapeBlob.ToArray();

        // The outline is stored flat and read back in threes; a trailing partial vertex is dropped
        // rather than read past.
        int vertexCount = source.Outline.Count / 3;
        for (int v = 0; v < vertexCount; v++)
        {
            shape.Outline.Add(new Float3(source.Outline[(v * 3) + 0],
                source.Outline[(v * 3) + 1], source.Outline[(v * 3) + 2]));
        }

        return shape;
    }
}
