using System;
using Diligent.Core;
using Diligent.Resource;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Physics.Resource.Tests;

/// Cooked physics content built into what a collider and a rigid body bind.
[Collection("PhysicsResource")]
public sealed class PhysicsResourceTests
{
    private static bool Near(float a, float b, float epsilon = 0.01f) => Abs(a - b) <= epsilon;

    /// The blob survives the round trip through the database, and the outline comes back as whole
    /// triangles rather than as the flat floats it was stored as.
    [Fact]
    public void ACookedShapeBuildsWithItsBlobAndOutline()
    {
        using PhysicsResourceFixture fixture = new PhysicsResourceFixture("scratch_physics_shape");
        Guid id = fixture.CookHull("crate");
        Assert.NotEqual(Guid.Empty, id);

        Proxy<CollisionShape> shape = fixture.Manager.Bind<CollisionShape>(id);
        Assert.NotNull(shape.Get);
        Assert.Equal(ResourceState.Ready, shape.State);

        Assert.True(shape.Get.Convex);
        Assert.Equal(8, shape.Get.Geometry.Points.Length); // the cube's corners
        Assert.Equal(36, shape.Get.Geometry.Indices.Length);
        Assert.Equal(JoltPhysics.BackendId, shape.Get.CacheBackend);
        Assert.False(shape.Get.CacheFor(JoltPhysics.BackendId).IsEmpty);
        // Another backend's world builds from the geometry.
        Assert.True(shape.Get.CacheFor("another").IsEmpty);
        Assert.Equal(36, shape.Get.Outline.Count); // the geometry's triangles, whole
    }

    /// A body built from the cooked shape simulates like the shape it was cooked from, which is the
    /// whole path from the cooker to the world.
    [Fact]
    public void ACookedShapeCarriesStraightIntoAWorld()
    {
        using PhysicsResourceFixture fixture =
            new PhysicsResourceFixture("scratch_physics_shape_world");
        Proxy<CollisionShape> shape =
            fixture.Manager.Bind<CollisionShape>(fixture.CookHull("crate"));
        Assert.NotNull(shape.Get);

        using PhysicsWorld world = new PhysicsWorld();

        BodyDesc floor = new BodyDesc
        {
            Motion = MotionKind.Static,
            Layer = PhysicsLayer.Static,
            Position = new Float3(0.0f, -0.5f, 0.0f),
        };
        floor.Shapes.Add(new ShapeDesc
        {
            Kind = ShapeKind.Box,
            HalfExtents = new Float3(50.0f, 0.5f, 50.0f),
        });
        _ = world.CreateBody(floor);

        BodyDesc drop = new BodyDesc { Position = new Float3(0.0f, 5.0f, 0.0f) };

        // The product's own geometry and cache, as the Beef handed it the product's spans:
        // borrowed, and read only while the body is created.
        drop.Shapes.Add(new ShapeDesc
        {
            Kind = ShapeKind.Cooked,
            Geometry = shape.Get!.Geometry.View,
            Cache = shape.Get.CacheFor(JoltPhysics.BackendId),
        });

        BodyId body = world.CreateBody(drop);
        Assert.True(body.IsValid);

        for (int i = 0; i < 300; i++)
        {
            world.Step(1.0f / 60.0f);
        }

        world.GetBodyTransform(body, out Float3 position, out _);
        Assert.True(Near(position.Y, 0.5f, 0.05f), "resting on its own half extent");
    }

    [Fact]
    public void ACookedSurfaceBuildsIntoItsProperties()
    {
        using PhysicsResourceFixture fixture =
            new PhysicsResourceFixture("scratch_physics_material");
        Guid id = fixture.CookMaterial("ice", 0.05f, 0.2f, 900.0f);

        Proxy<PhysicalMaterial> material = fixture.Manager.Bind<PhysicalMaterial>(id);
        Assert.NotNull(material.Get);
        Assert.True(Near(material.Get.Friction, 0.05f));
        Assert.True(Near(material.Get.Restitution, 0.2f));
        Assert.True(Near(material.Get.Density, 900.0f, 0.5f));
    }

    /// Something else stored under the type name is not a shape rather than a shape that failed to
    /// read, so nothing is built from it.
    [Fact]
    public void ARecordOfTheWrongTypeBuildsNothing()
    {
        using PhysicsResourceFixture fixture =
            new PhysicsResourceFixture("scratch_physics_mismatch");
        Guid id = fixture.CookMaterial("ice", 0.05f, 0.2f, 900.0f);

        // A surface bound as though it were a shape.
        Proxy<CollisionShape> shape = fixture.Manager.Bind<CollisionShape>(id);
        Assert.Null(shape.Get);
    }
}
