using Diligent.Core;
using Diligent.Physics;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Physics.Tests;

/// The effective active edges: what enters the world, what leaves it, and what comes back.
[Collection("EnginePhysics")]
public sealed class PhysicsActiveStateTests
{
    /// An entity that starts inactive NEVER gets a body, and activating builds one.
    [Fact]
    public void AnEntityStartedInactiveGetsNoBodyUntilItActivates()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();
        EntityHandle box = play.AddBox(5.0f);

        // Inactive BEFORE the start, which is the scene saved that way.
        play.Scene.SetActive(box, false);
        play.Start();

        Assert.NotNull(play.Physics.World);

        // The floor alone.
        Assert.Equal(1, play.Physics.World.BodyCount);
        Assert.False(play.Bodies.Get(box).Body.IsValid);

        // It does not fall, there being nothing in the world to fall.
        play.Step(60);
        play.Settle();
        Assert.True(Near(play.Scene.GetWorldPosition(box).Y, 5.0f));

        // The activation edge builds the body, and it lands.
        play.Scene.SetActive(box, true);
        play.Step(240);
        Assert.Equal(2, play.Physics.World.BodyCount);
        play.Settle();
        Assert.True(Near(play.Scene.GetWorldPosition(box).Y, 0.5f, 0.05f));
    }

    /// Deactivating LEAVES the world rather than merely skipping a sync: the backend steps
    /// everything it holds, so a skipped sync would leave the body falling invisibly.
    [Fact]
    public void DeactivatingLeavesTheWorldAndReactivatingResumes()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();
        EntityHandle box = play.AddBox(8.0f);
        play.Start();
        Assert.Equal(2, play.Physics.World!.BodyCount);

        play.Step(30);
        play.Settle();
        float midFall = play.Scene.GetWorldPosition(box).Y;
        Assert.True(midFall < 8.0f);

        play.Scene.SetActive(box, false);
        play.Step(60);
        Assert.Equal(1, play.Physics.World.BodyCount);
        Assert.False(play.Bodies.Get(box).Body.IsValid);

        play.Settle();

        // Frozen exactly where it was.
        Assert.True(Near(play.Scene.GetWorldPosition(box).Y, midFall, 0.01f));

        // Re-created at the CURRENT pose with its momentum cleared.
        play.Scene.SetActive(box, true);
        play.Step(240);
        Assert.Equal(2, play.Physics.World.BodyCount);
        play.Settle();
        Assert.True(Near(play.Scene.GetWorldPosition(box).Y, 0.5f, 0.05f));
    }

    /// A joint drops when its explicit TARGET deactivates, even though the joint's own entity stays
    /// active, and returns when the target does.
    [Fact]
    public void AJointDropsWithItsTargetAndReturnsWithIt()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();

        EntityHandle left = play.AddBox(0.5f);
        EntityHandle right = play.AddBox(0.5f);
        play.Scene.SetLocalPosition(left, new Float3(4.0f, 0.5f, 0.0f));
        play.Scene.SetLocalPosition(right, new Float3(5.2f, 0.5f, 0.0f));

        ref JointComponent joint = ref play.Joints.Add(right);
        joint.Kind = JointKind.Fixed;
        joint.TargetEntity = new EntityRef(play.Scene.GetEntityId(left));

        play.Start();
        play.Step(1);
        Assert.True(play.Joints.Get(right).Joint.IsValid);

        // The TARGET deactivates while the joint's own entity stays active.
        play.Scene.SetActive(left, false);
        play.Step(1);
        Assert.False(play.Joints.Get(right).Joint.IsValid);
        Assert.True(play.Bodies.Get(right).Body.IsValid);

        play.Scene.SetActive(left, true);

        // TWO steps: joints reconcile BEFORE bodies, so the reactivation tick recreates the BODY
        // and the tick after that rebuilds the joint, through the silent retry.
        play.Step(2);
        Assert.True(play.Joints.Get(right).Joint.IsValid);
    }

    private static bool Near(float a, float b, float epsilon = 0.001f) =>
        PhysicsPlayScene.Near(a, b, epsilon);
}
