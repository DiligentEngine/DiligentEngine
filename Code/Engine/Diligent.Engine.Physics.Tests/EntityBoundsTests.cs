using Diligent.Core;
using Diligent.Physics;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Engine.Physics.Tests;

/// Bodies and colliders measure their entities for the scene (ISceneEntityBounds) by their authored
/// shapes, through the entity's world matrix; a plane is endless and measures nothing. The managers
/// answer, not the physics scene system, which exists only while simulating.
[Collection("EnginePhysics")]
public sealed class EntityBoundsTests
{
    [Fact]
    public void BodiesAndCollidersMeasureByTheirAuthoredShapes()
    {
        using Scene scene = new Scene("bounds");
        RigidBodyComponentManager bodies = scene.AddSystem<RigidBodyComponentManager>();
        ColliderComponentManager colliders = scene.AddSystem<ColliderComponentManager>();

        // A crate body, moved and scaled: its half extents through the world matrix.
        EntityHandle crate = scene.CreateEntity("crate");
        Transform transform = new Transform
        {
            Position = new Float3(0.0f, 2.0f, 0.0f),
            Scale = new Float3(2.0f, 1.0f, 1.0f),
        };
        scene.SetLocalTransform(crate, transform);
        ref RigidBodyComponent body = ref bodies.Add(crate);
        body.Shape = ShapeKind.Box;
        body.HalfExtents = new Float3(1.0f, 0.5f, 0.25f);

        // A capsule collider: its radius across, its half height plus radius along Y.
        EntityHandle post = scene.CreateEntity("post");
        scene.SetLocalPosition(post, new Float3(5.0f, 0.0f, 0.0f));
        ref ColliderComponent capsule = ref colliders.Add(post);
        capsule.Shape = ShapeKind.Capsule;
        capsule.Radius = 0.3f;
        capsule.HalfHeight = 1.0f;

        // A plane is endless: it measures nothing.
        EntityHandle ground = scene.CreateEntity("ground");
        bodies.Add(ground).Shape = ShapeKind.Plane;
        scene.UpdateTransforms();

        Assert.True(scene.EntityWorldBounds(crate, out AABB crateBounds));
        Assert.True(IsNear(crateBounds.Min.X, -2.0f));
        Assert.True(IsNear(crateBounds.Max.X, 2.0f));
        Assert.True(IsNear(crateBounds.Min.Y, 1.5f));
        Assert.True(IsNear(crateBounds.Max.Z, 0.25f));

        Assert.True(scene.EntityWorldBounds(post, out AABB pill));
        Assert.True(IsNear(pill.Min.X, 4.7f));
        Assert.True(IsNear(pill.Max.Y, 1.3f));

        Assert.False(scene.EntityWorldBounds(ground, out _));
    }

    private static bool IsNear(float a, float b) => Abs(a - b) < 1e-4f;
}
