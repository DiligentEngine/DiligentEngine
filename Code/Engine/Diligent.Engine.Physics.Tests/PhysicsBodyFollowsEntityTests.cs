using Diligent.Core;
using Diligent.Physics;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Engine.Physics.Tests;

/// A body follows what is done to its entity while live: a move, an edit and a rescale.
[Collection("EnginePhysics")]
public sealed class PhysicsBodyFollowsEntityTests
{
    /// The body owned its pose: a caller or the editor moving the entity was overwritten by the
    /// next step's write-back.
    [Fact]
    public void ADynamicBodyMovedByItsEntitysTransformGoesThere()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();
        EntityHandle crate = play.AddBox(0.5f);
        play.Start();
        play.Step(30);
        play.Settle();

        play.Scene.SetLocalPosition(crate, new Float3(10.0f, 0.5f, -3.0f));
        play.Scene.UpdateTransforms();
        play.Step(2);
        BodyId body = play.Bodies.Get(crate).Body;
        Assert.True(body.IsValid);
        play.Physics.World!.GetBodyTransform(body, out Float3 position, out _);
        Assert.True(Near(position.X, 10.0f, 0.1f) && Near(position.Z, -3.0f, 0.1f),
            $"moved to {position.X}, {position.Z}");

        // Left alone, it stays where the physics put it: no teleport from its own write-back.
        play.Settle();
        play.Step(30);
        play.Physics.World.GetBodyTransform(body, out position, out _);
        Assert.True(Near(position.X, 10.0f, 0.1f) && Near(position.Y, 0.5f, 0.05f),
            $"settled at {position.X}, {position.Y}");
    }

    /// A body was built once: an edit while live did nothing, and a box, sphere, capsule or plane
    /// ignored its entity's scale, so a scaled prefab collided at its unscaled size.
    [Fact]
    public void ABodyEditedWhileLiveIsBuiltAgainAndPrimitivesTakeTheEntitysScale()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();
        EntityHandle crate = play.AddBox(5.0f, MotionKind.Static);
        {
            Transform transform = play.Scene.GetLocalTransform(crate);

            // A unit box drawn 2 m on a side.
            transform.Scale = new Float3(2.0f, 2.0f, 2.0f);
            play.Scene.SetLocalTransform(crate, transform);
        }

        play.Start();
        play.Step(1);

        // Scaled x2, the box's top is at 5 + 1.
        Assert.True(play.Physics.World!.RayCast(new Float3(0, 20, 0), new Float3(0, -1, 0), 30.0f,
            out RayHit hit));
        Assert.True(Near(hit.Position.Y, 6.0f, 0.01f), $"top at {hit.Position.Y}");

        // Its half extents edited in play: the body follows (top at 5 + 2 * 1.5).
        play.Bodies.Edit(crate).HalfExtents = new Float3(1.5f, 1.5f, 1.5f);
        play.Step(1);
        Assert.True(play.Physics.World.RayCast(new Float3(0, 20, 0), new Float3(0, -1, 0), 30.0f,
            out hit));
        Assert.True(Near(hit.Position.Y, 8.0f, 0.01f), $"edited top at {hit.Position.Y}");

        // Rebuilt, not added.
        Assert.Equal(2, play.Physics.World.BodyCount);

        // Rescaled in play: the body follows again.
        {
            Transform transform = play.Scene.GetLocalTransform(crate);
            transform.Scale = new Float3(1.0f, 1.0f, 1.0f);
            play.Scene.SetLocalTransform(crate, transform);
        }

        play.Scene.UpdateTransforms();
        play.Step(1);
        Assert.True(play.Physics.World.RayCast(new Float3(0, 20, 0), new Float3(0, -1, 0), 30.0f,
            out hit));
        Assert.True(Near(hit.Position.Y, 6.5f, 0.01f), $"rescaled top at {hit.Position.Y}");
    }

    /// A jointed body rebuilt by an edit keeps its joint: the joint is made again on the new body,
    /// rather than left on the one the edit destroyed (and the new body falling free).
    [Fact]
    public void AJointedBodyEditedWhileLiveKeepsItsJoint()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();

        EntityHandle door = play.Scene.CreateEntity("door");
        play.Scene.SetLocalPosition(door, new Float3(0.0f, 2.0f, 0.0f));
        play.Bodies.Add(door).HalfExtents = new Float3(1.0f, 1.0f, 0.05f);
        ref JointComponent joint = ref play.Joints.Add(door);

        // No ancestor body, so it anchors to the WORLD.
        joint.Kind = JointKind.Hinge;
        joint.LocalAxis = new Float3(0.0f, 1.0f, 0.0f);

        play.Start();
        play.Step(10);
        play.Settle();
        BodyId before = play.Bodies.Get(door).Body;

        play.Bodies.Edit(door).HalfExtents = new Float3(1.0f, 1.0f, 0.1f);
        play.Step(120);
        play.Settle();

        Assert.True(play.Bodies.Get(door).Body != before, "the edit rebuilt the body");
        Assert.True(play.Joints.Get(door).Joint.IsValid, "the joint is there");
        Assert.True(play.Physics.World!.JointHolds(play.Joints.Get(door).Joint,
            play.Bodies.Get(door).Body), "on the new body");
        float y = play.Scene.GetWorldPosition(door).Y;
        Assert.True(Near(y, 2.0f, 0.05f), $"held at its pivot, at {y}");
    }

    private static bool Near(float a, float b, float epsilon) => Abs(a - b) <= epsilon;
}
