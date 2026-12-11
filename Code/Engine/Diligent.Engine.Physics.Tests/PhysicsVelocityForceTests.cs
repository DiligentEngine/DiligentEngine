using Diligent.Core;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Physics.Tests;

/// A caller's velocity and held force on a body: SetVelocity moves it now (or once a body spawned
/// this frame is built), and SetForce holds a force across every fixed step until let go.
[Collection("EnginePhysics")]
public sealed class PhysicsVelocityForceTests
{
    [Fact]
    public void SetVelocityMovesTheBodyAndWaitsForOneNotBuiltYet()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        EntityHandle box = play.AddBox(0.0f);
        play.Start();
        play.Physics.SetGravity(new Float3(0, 0, 0));

        play.Physics.SetVelocity(box, new Float3(3.0f, 0.0f, 0.0f));
        Assert.True(Near(play.Physics.Velocity(box).X, 3.0f, 0.01f));

        // Half a second at 3 m/s, a little under for the damping.
        play.Step(30);
        play.Settle(1.0f);
        Assert.True(Near(play.Scene.GetWorldPosition(box).X, 1.5f, 0.1f));

        // A body spawned after the start is built at the next step, and takes the velocity then.
        EntityHandle late = play.AddBox(5.0f);
        play.Scene.UpdateTransforms();
        play.Physics.SetVelocity(late, new Float3(0.0f, 0.0f, 2.0f));
        Assert.True(play.Bodies.Get(late).HasPendingVelocity);
        play.Step(1);
        Assert.False(play.Bodies.Get(late).HasPendingVelocity);
        Assert.True(play.Physics.Velocity(late).Z > 1.9f);
    }

    [Fact]
    public void SetForceIsHeldEveryStepUntilLetGoAndAStopClearsIt()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        EntityHandle box = play.AddBox(0.0f);
        play.Bodies.Edit(box).Mass = 1000.0f;
        play.Start();
        play.Physics.SetGravity(new Float3(0, 0, 0));

        // 1000 N on 1000 kg: one metre per second squared, so about one metre per second after one
        // second of steps.
        play.Physics.SetForce(box, new Float3(1000.0f, 0.0f, 0.0f));
        play.Step(60);
        float pushed = play.Physics.Velocity(box).X;
        Assert.True(Near(pushed, 1.0f, 0.1f));

        // Let go: it coasts rather than keeps accelerating.
        play.Physics.SetForce(box, new Float3(0, 0, 0));
        play.Step(60);
        Assert.True(play.Physics.Velocity(box).X <= pushed);

        play.Physics.SetForce(box, new Float3(1000.0f, 0.0f, 0.0f));
        play.Scene.Stop();

        // A held force is run scoped.
        Assert.Equal(0.0f, play.Bodies.Get(box).HeldForce.X);
    }

    private static bool Near(float a, float b, float epsilon = 0.001f) =>
        PhysicsPlayScene.Near(a, b, epsilon);
}
