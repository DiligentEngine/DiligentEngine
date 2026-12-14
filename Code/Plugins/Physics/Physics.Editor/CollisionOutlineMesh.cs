using System;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Physics.Resource;

namespace Diligent.Editor.Physics;

/// A cooked collider's display outline, a flat triangle list, as a static mesh the thumbnail stage
/// can draw.
public static class CollisionOutlineMesh
{
    /// False when the outline has no whole triangle; the mesh is left cleared.
    public static bool Build(CollisionShape shape, StaticMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(mesh);

        mesh.ClearForReload();

        int count = shape.Outline.Count - (shape.Outline.Count % 3);
        if (count < 3)
        {
            return false;
        }

        mesh.Vertices.EnsureCapacity(count);
        mesh.Indices.Resize((uint)count);
        for (int i = 0; i < count; i++)
        {
            mesh.Vertices.Add(new StaticMeshVertex(shape.Outline[i], new Float3(0, 1, 0),
                new Float2(0, 0), 0xFFFFFFFFu, new Float4(1, 0, 0, 1)));
            mesh.Indices.Add((uint)i);
        }

        mesh.GenerateNormals();
        mesh.GenerateTangents();
        _ = mesh.CalculateBounds();
        mesh.SubMeshes.Add(new SubMesh(0, (int)mesh.IndexCount, 0, PrimitiveType.Triangles));
        return true;
    }
}
