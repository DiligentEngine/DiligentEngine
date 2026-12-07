using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.VFS;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Physics.Resource.Tests;

/// A scratch mount, a database, and the two factories cooked physics content is built through.
///
/// DISPOSABLE where the Beef had a destructor: the scratch directory is removed on the way out,
/// and a finalizer is the wrong place for file work.
public sealed class PhysicsResourceFixture : IDisposable
{
    public const string ShapeTypeName = "Diligent.Physics.Resource.CollisionShapeSource";
    public const string MaterialTypeName = "Diligent.Physics.Resource.PhysicalMaterialSource";

    private readonly string m_root;

    public PhysicsResourceFixture(string root)
    {
        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        Serializables = new SerializableRegistry();
        PhysicsResources.RegisterAll(Serializables);

        Mount = new NativeFileSystem(m_root);
        Serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Serializers, "asset", Serializables);
        Manager = new ResourceManager(Database, null);

        PhysicsResources.AddFactories(Manager, Shapes, Materials);
    }

    public NativeFileSystem Mount { get; }

    public SerializerFactory Serializers { get; }

    public SerializableRegistry Serializables { get; }

    public ContentDatabase Database { get; }

    public ResourceManager Manager { get; }

    public CollisionShapeFactory Shapes { get; } = new CollisionShapeFactory();

    public PhysicalMaterialFactory Materials { get; } = new PhysicalMaterialFactory();

    /// The corners of a cube, which is the smallest cloud worth hulling.
    public static void CubeCorners(float half, List<Float3> outPoints)
    {
        ArgumentNullException.ThrowIfNull(outPoints);

        float[] ends = [-half, half];
        foreach (float x in ends)
        {
            foreach (float y in ends)
            {
                foreach (float z in ends)
                {
                    outPoints.Add(new Float3(x, y, z));
                }
            }
        }
    }

    /// Cooks a hull the way the builder would: the blob, and the outline cached beside it.
    public Guid CookHull(string name, float half = 0.5f)
    {
        List<Float3> corners = [];
        CubeCorners(half, corners);

        CollisionShapeSource record = new CollisionShapeSource { Convex = true };
        if (!ShapeCooking.CookConvexHull(corners.ToArray(), record.ShapeBlob))
        {
            return default;
        }

        List<Float3> triangles = [];
        _ = ShapeCooking.ExtractShapeTriangles(record.ShapeBlob.ToArray(), triangles);
        foreach (Float3 vertex in triangles)
        {
            record.Outline.Add(vertex.X);
            record.Outline.Add(vertex.Y);
            record.Outline.Add(vertex.Z);
        }

        Instance instance = Database.RootGroup.CreateInstance(name, ShapeTypeName)!;
        _ = instance.WriteObject(record);
        return instance.Id;
    }

    public Guid CookMaterial(string name, float friction, float restitution, float density)
    {
        PhysicalMaterialSource record = new PhysicalMaterialSource
        {
            Friction = friction,
            Restitution = restitution,
            Density = density,
        };

        Instance instance = Database.RootGroup.CreateInstance(name, MaterialTypeName)!;
        _ = instance.WriteObject(record);
        return instance.Id;
    }

    public void Dispose() => RemoveDirectoryRecursive(m_root);
}
