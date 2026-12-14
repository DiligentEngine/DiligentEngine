using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Physics;
using Diligent.Physics.Resource;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Engine.Physics.Tests.PhysicsPlayScene;

namespace Diligent.Engine.Physics.Tests;

/// Bodies whose colliders name one collision shape resource share the world's one shape for it,
/// which the scene system lets go when nothing in the scene names the resource any more (a body
/// made with it keeps it: the world's own tests show that).
[Collection("EnginePhysics")]
public sealed class SharedCookedShapeTests
{
    /// A scratch database holding one cooked unit-cube hull, and a manager to bind it through.
    ///
    /// DISPOSABLE where the Beef had a destructor: the scratch directory is removed on the way
    /// out, and a finalizer is the wrong place for file work.
    private sealed class Fixture : IDisposable
    {
        private readonly string m_root;

        public Fixture(string root)
        {
            m_root = root;
            _ = RemoveDirectoryRecursive(m_root);
            _ = CreateDirectory(m_root);
            PhysicsResources.RegisterAll(Serializables);
            Mount = new NativeFileSystem(m_root);
            Serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
            Database = new ContentDatabase(Mount, Serializers, "asset", Serializables);
            Manager = new ResourceManager(Database, null);
            PhysicsResources.AddFactories(Manager, Shapes, Materials);

            Hull = CookCube("crate", 0.5f);
            BigHull = CookCube("slab", 1.0f);
        }

        public NativeFileSystem Mount { get; }

        public SerializerFactory Serializers { get; }

        public SerializableRegistry Serializables { get; } = new SerializableRegistry();

        public ContentDatabase Database { get; }

        public ResourceManager Manager { get; }

        public CollisionShapeFactory Shapes { get; } = new CollisionShapeFactory();

        public PhysicalMaterialFactory Materials { get; } = new PhysicalMaterialFactory();

        public Guid Hull { get; }

        /// A second resource: a cube twice the size.
        public Guid BigHull { get; }

        private Guid CookCube(string name, float half)
        {
            List<Float3> corners = [];
            float[] ends = [-half, half];
            foreach (float x in ends)
            {
                foreach (float y in ends)
                {
                    foreach (float z in ends)
                    {
                        corners.Add(new Float3(x, y, z));
                    }
                }
            }

            CookedShape cooked = new CookedShape();
            Assert.True(ShapeCooking.CookConvexHull(corners.ToArray(), cooked));
            CollisionShapeSource record = new CollisionShapeSource();
            record.Assign(cooked);
            Instance instance = Database.RootGroup.CreateInstance(name,
                "Diligent.Physics.Resource.CollisionShapeSource")!;
            Assert.True(instance.WriteObject(record).IsOk);
            return instance.Id;
        }

        public void Dispose() => RemoveDirectoryRecursive(m_root);
    }

    [Fact]
    public void BodiesNamingOneCollisionShapeShareTheWorldsShapeLetGoWithTheResource()
    {
        using Fixture fixture = new Fixture("scratch_shared_cooked_shape");

        // Two crates over the one resource, the second twice the size.
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();
        EntityHandle small = play.AddBox(3.0f);
        EntityHandle large = play.AddBox(6.0f);
        play.Scene.SetLocalPosition(large, new Float3(4.0f, 6.0f, 0.0f));
        Transform transform = play.Scene.GetLocalTransform(large);
        transform.Scale = new Float3(2.0f, 2.0f, 2.0f);
        play.Scene.SetLocalTransform(large, transform);

        // And a third over another resource.
        EntityHandle slab = play.AddBox(3.0f);
        play.Scene.SetLocalPosition(slab, new Float3(-4.0f, 3.0f, 0.0f));
        foreach (EntityHandle crate in (EntityHandle[])[small, large, slab])
        {
            ref RigidBodyComponent body = ref play.Bodies.Edit(crate);
            body.Shape = ShapeKind.Cooked;
            body.CollisionShape.SetId((crate == slab) ? fixture.BigHull : fixture.Hull);
        }

        play.Bodies.ResolveResources(fixture.Manager);
        play.Start();

        Assert.Equal(2, play.Physics.SharedShapeCount); // one per resource
        Assert.Equal(2, play.Physics.World!.ShapeCount);

        // Each body's mass is its own: the large crate holds eight times the volume.
        BodyId smallBody = play.Bodies.Get(small).Body;
        BodyId largeBody = play.Bodies.Get(large).Body;
        float smallMass = play.Physics.World.BodyMass(smallBody);
        Assert.True(Near(play.Physics.World.BodyMass(largeBody), 8.0f * smallMass,
            0.02f * 8.0f * smallMass));
        play.Step(300);
        play.Settle();
        Assert.True(Near(play.Scene.GetWorldPosition(small).Y, 0.5f, 0.08f));
        Assert.True(Near(play.Scene.GetWorldPosition(large).Y, 1.0f, 0.08f));
        Assert.True(Near(play.Scene.GetWorldPosition(slab).Y, 1.0f, 0.08f),
            "its own shape, twice the size");

        // Still named by one crate: kept.
        play.Bodies.Remove(small);
        play.Step(2);
        Assert.Equal(2, play.Physics.SharedShapeCount);
        Assert.Equal(2, play.Physics.World.ShapeCount);

        // Named by none: let go; the other resource's stays.
        play.Bodies.Remove(large);
        play.Step(2);
        Assert.Equal(1, play.Physics.SharedShapeCount);
        Assert.Equal(1, play.Physics.World.ShapeCount);
        play.Bodies.Remove(slab);
        play.Step(2);
        Assert.Equal(0, play.Physics.SharedShapeCount);
        Assert.Equal(0, play.Physics.World.ShapeCount);
    }
}
