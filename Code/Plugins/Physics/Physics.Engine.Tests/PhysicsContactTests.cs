using Diligent.Core;
using Diligent.Physics;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Engine.Physics.Tests;

/// What a real collision delivers, and the impulse queue that lets a thing be launched before its
/// body exists.
[Collection("EnginePhysics")]
public sealed class PhysicsContactTests
{
    /// A collision is posted with BOTH sides resolved and its geometry intact.
    [Fact]
    public void ACollisionIsPostedToBothSidesWithResolvedEntitiesAndGeometry()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        EntityHandle floor = play.AddFloor();

        // Close enough to land almost at once.
        EntityHandle box = play.AddBox(1.4f);
        play.Start();

        RecordingContactSink recorder = new RecordingContactSink();
        play.Scene.AddEntityEventSink(recorder);
        try
        {
            bool sawBegin = false;
            bool boxTold = false;
            bool floorTold = false;
            for (int i = 0; (i < 120) && !sawBegin; i++)
            {
                play.Step(1);
                foreach (RecordedContact contact in recorder.Contacts)
                {
                    if (contact.Kind != ContactKind.Begin)
                    {
                        continue;
                    }

                    if (((contact.A == box) && (contact.B == floor))
                        || ((contact.A == floor) && (contact.B == box)))
                    {
                        sawBegin = true;
                        boxTold |= contact.A == box;
                        floorTold |= contact.A == floor;
                        Assert.Same(play.Scene, contact.Scene);

                        // An APPROACH speed, so never negative.
                        Assert.True(contact.Speed >= 0.0f);

                        // And a unit normal.
                        Assert.True(Near(Length(contact.Normal), 1.0f, 0.02f));
                    }
                }
            }

            Assert.True(sawBegin);
            Assert.True(boxTold && floorTold, "each side is told, the other as its other");
        }
        finally
        {
            play.Scene.RemoveEntityEventSink(recorder);
        }
    }

    /// The names games' handlers are written against: a rename here is a break in every game.
    [Fact]
    public void TheContactEventNamesAreTheOnesHandlersAreWrittenAgainst()
    {
        Assert.Equal("contactBegin", PhysicsEntityEvents.ContactBegin);
        Assert.Equal("contactEnd", PhysicsEntityEvents.ContactEnd);
        Assert.Equal("triggerEnter", PhysicsEntityEvents.TriggerEnter);
        Assert.Equal("triggerExit", PhysicsEntityEvents.TriggerExit);
    }

    /// An impulse applied before the body exists QUEUES, and the assembly flushes it.
    ///
    /// A body added after the scene started is built on the next step, so launching it in the same
    /// frame would otherwise be dropped and the thing would simply fall.
    [Fact]
    public void AnImpulseBeforeTheBodyExistsIsQueuedAndFlushed()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();

        // The world and the floor exist: this is the running game's state.
        play.Start();

        EntityHandle box = play.AddBox(5.0f);
        play.Scene.UpdateTransforms();

        play.Physics.ApplyImpulse(box, new Float3(0.0f, 0.0f, 5000.0f));

        // The assembly builds the body and flushes what was queued.
        play.Step(1);

        BodyId body = play.Bodies.Get(box).Body;
        Assert.True(body.IsValid);
        Assert.True(play.Physics.World!.LinearVelocity(body).Z > 0.0f);
    }

    /// The queue belongs to the RUN. It must not survive a stop, must not survive deactivation,
    /// and must not grow without bound on a body that never appears.
    [Fact]
    public void TheImpulseQueueIsRunScopedAndCannotAccumulate()
    {
        // Stopping clears what was queued in the last frame before it.
        using (PhysicsPlayScene play = new PhysicsPlayScene())
        {
            _ = play.AddFloor();
            EntityHandle box = play.AddBox(5.0f);
            play.Start();

            play.Scene.SetActive(box, false);

            // The reconcile destroys the body.
            play.Step(1);

            play.Physics.ApplyImpulse(box, new Float3(0.0f, 0.0f, 500.0f));
            play.Scene.Stop();
            Assert.Equal(0.0f, play.Bodies.Get(box).PendingImpulse.Z);
        }

        // And an impulse queued while the entity is inactive is dropped every reconcile, so coming
        // back does not launch a sum accumulated across the dark window.
        using (PhysicsPlayScene play = new PhysicsPlayScene())
        {
            _ = play.AddFloor();
            EntityHandle box = play.AddBox(2.0f);
            play.Start();

            play.Scene.SetActive(box, false);

            // The body is destroyed, and the queue clears with it.
            play.Step(1);

            // A caller spamming the call at a disabled entity.
            for (int i = 0; i < 60; i++)
            {
                play.Physics.ApplyImpulse(box, new Float3(0.0f, 0.0f, 5000.0f));
                play.Step(1);
            }

            Assert.Equal(0.0f, play.Bodies.Get(box).PendingImpulse.Z);

            // The activation edge builds the body, with no accumulated launch behind it.
            play.Scene.SetActive(box, true);
            play.Step(1);

            BodyId body = play.Bodies.Get(box).Body;
            Assert.True(body.IsValid);
            Assert.True(play.Physics.World!.LinearVelocity(body).Z < 1.0f);
        }
    }

    private static bool Near(float a, float b, float epsilon = 0.001f) =>
        PhysicsPlayScene.Near(a, b, epsilon);
}
