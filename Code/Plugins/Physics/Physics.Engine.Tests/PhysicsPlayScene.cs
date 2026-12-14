using System;
using Diligent.Core;
using Diligent.Physics;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Engine.Physics.Tests;

/// A scene carrying the physics managers, which is what every case here is built from.
///
/// The scene system is driven DIRECTLY rather than through the subsystem: what is under test is the
/// per scene runtime, and a bare harness makes the fixed step and the interpolation explicit
/// instead of hidden behind a frame.
public sealed class PhysicsPlayScene : IDisposable
{
    public PhysicsPlayScene()
    {
        // The backend a host's physics_jolt plugin registers.
        JoltPhysics.Register();
        PhysicsScene.AddPhysicsSceneManagers(Scene);
        Physics = Scene.GetSystem<PhysicsSceneSystem>()!;
    }

    public Scene Scene { get; } = new Scene("physics-test");

    /// BORROWED from the scene.
    public PhysicsSceneSystem Physics { get; }

    public RigidBodyComponentManager Bodies => Scene.GetSystem<RigidBodyComponentManager>()!;

    public ColliderComponentManager Colliders => Scene.GetSystem<ColliderComponentManager>()!;

    public JointComponentManager Joints => Scene.GetSystem<JointComponentManager>()!;

    public CharacterComponentManager Characters =>
        Scene.GetSystem<CharacterComponentManager>()!;

    public static bool Near(float a, float b, float epsilon = 0.001f) => Abs(a - b) <= epsilon;

    /// A wide, thin static slab just below the origin.
    public EntityHandle AddFloor()
    {
        EntityHandle entity = Scene.CreateEntity("floor");
        Scene.SetLocalPosition(entity, new Float3(0.0f, -0.5f, 0.0f));

        ref RigidBodyComponent body = ref Bodies.Add(entity);
        body.Motion = MotionKind.Static;
        body.Layer = PhysicsLayer.Static;
        body.HalfExtents = new Float3(50.0f, 0.5f, 50.0f);
        return entity;
    }

    public EntityHandle AddBox(float y, MotionKind motion = MotionKind.Dynamic)
    {
        EntityHandle entity = Scene.CreateEntity("box");
        Scene.SetLocalPosition(entity, new Float3(0.0f, y, 0.0f));

        ref RigidBodyComponent body = ref Bodies.Add(entity);
        body.Motion = motion;
        body.Layer = (motion == MotionKind.Static)
            ? PhysicsLayer.Static
            : (motion == MotionKind.Kinematic) ? PhysicsLayer.Kinematic : PhysicsLayer.Dynamic;
        return entity;
    }

    public void Start()
    {
        // The world matrices have to be current before the bodies build.
        Scene.UpdateTransforms();
        Scene.Start();
        Scene.SetSimulationEnabled(true);
    }

    public void Step(int steps = 1)
    {
        for (int i = 0; i < steps; i++)
        {
            Scene.FixedUpdate(1.0f / 60.0f);
        }
    }

    /// Writes the interpolated poses into the scene and settles the world matrices, which is the
    /// order a real frame runs in: the physics subsystem sorts BEFORE the scene's own update.
    public void Settle(float alpha = 1.0f)
    {
        Physics.ApplyInterpolation(alpha);
        Scene.UpdateTransforms();
    }

    public void Dispose() => Scene.Dispose();
}
