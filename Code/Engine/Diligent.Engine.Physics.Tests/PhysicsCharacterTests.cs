using Diligent.Core;
using Diligent.Physics;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Engine.Physics.Tests;

/// The walking capsule: moving, jumping, teleporting, and shoving what it meets.
///
/// Where the Beef held a component POINTER across the steps, these hold a `ref` into the pool. It
/// stays good because no case adds a component after taking it, which is what would move the pool.
[Collection("EnginePhysics")]
public sealed class PhysicsCharacterTests
{
    [Fact]
    public void TheCharacterWalksJumpsAndLands()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();
        EntityHandle hero = AddHero(play);
        play.Start();

        // Settle onto the floor.
        play.Step(30);
        ref CharacterComponent character = ref play.Characters.Edit(hero);
        Assert.Equal(CharacterGround.OnGround, character.Ground);

        // Walk for a second.
        character.MoveVelocity = new Float3(3.0f, 0.0f, 0.0f);
        play.Step(60);
        play.Settle();
        Assert.True(Near(play.Scene.GetWorldPosition(hero).X, 3.0f, 0.1f));
        Assert.True(Near(play.Scene.GetWorldPosition(hero).Y, 0.9f, 0.03f));

        // Jump: it rises, then comes back to standing height.
        character.MoveVelocity = new Float3(0.0f, 0.0f, 0.0f);
        character.JumpSpeed = 5.0f;

        float apex = 0.0f;
        for (int i = 0; i < 120; i++)
        {
            play.Step();
            play.Settle();
            apex = Max(apex, play.Scene.GetWorldPosition(hero).Y);
        }

        Assert.True(apex > 1.8f);
        Assert.Equal(CharacterGround.OnGround, character.Ground);
        Assert.True(Near(play.Scene.GetWorldPosition(hero).Y, 0.9f, 0.03f));
    }

    /// A launch sets the vertical speed in the air, where a jump waits for the ground: a falling
    /// character launched mid-air goes back up, then lands as usual.
    [Fact]
    public void ALaunchWorksInTheAirWhereAJumpWaitsForTheGround()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();
        EntityHandle hero = AddHero(play);
        play.Start();
        play.Step(30);
        ref CharacterComponent character = ref play.Characters.Edit(hero);

        // Up, then past the apex: falling.
        character.JumpSpeed = 5.0f;
        float previous = 0.0f;
        float y = 0.0f;
        for (int i = 0; i < 60; i++)
        {
            play.Step();
            play.Settle();
            previous = y;
            y = play.Scene.GetWorldPosition(hero).Y;
            if ((i > 5) && (y < previous))
            {
                break;
            }
        }

        Assert.Equal(CharacterGround.InAir, character.Ground);
        Assert.True(y < previous, "falling");

        // A jump in the air is only held for the ground: the fall goes on.
        character.JumpSpeed = 5.0f;
        play.Step(3);
        play.Settle();
        float afterJump = play.Scene.GetWorldPosition(hero).Y;
        Assert.True(afterJump < y, "a jump does not lift a falling character");
        character.JumpSpeed = 0.0f;

        // A launch does, from where it is.
        character.Launch(6.0f);
        play.Step(6);
        play.Settle();
        Assert.True(play.Scene.GetWorldPosition(hero).Y > (afterJump + 0.2f),
            "the launch lifts it mid-air");
        Assert.False(character.LaunchPending, "consumed by the step");

        // And it comes down to stand again.
        play.Step(180);
        play.Settle();
        Assert.Equal(CharacterGround.OnGround, character.Ground);
        Assert.True(Near(play.Scene.GetWorldPosition(hero).Y, 0.9f, 0.03f));
    }

    /// A teleport is exact and drops momentum, so what was walking does not drift on after
    /// arriving.
    [Fact]
    public void SettingThePositionTeleportsTheCharacter()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();
        EntityHandle hero = AddHero(play);
        play.Start();
        play.Step(30);

        ref CharacterComponent character = ref play.Characters.Edit(hero);
        character.MoveVelocity = new Float3(3.0f, 0.0f, 0.0f);
        play.Step(5);

        character.SetPosition(new Float3(8.0f, 3.0f, -4.0f));

        // The fixed step consumes the request: it snaps, zeroes the velocity and skips the
        // integration so the snap is exact.
        play.Step(1);

        Assert.False(character.TeleportPending);
        Assert.True(Near(character.MoveVelocity.X, 0.0f));
        Assert.True(Near(character.CurrPosition.X, 8.0f));
        Assert.True(Near(character.CurrPosition.Z, -4.0f));

        // Both ends of the buffer are the destination, so the interpolation snaps with it.
        Assert.True(Near(character.PrevPosition.X, 8.0f));

        // From there it falls and settles where it was put, with no horizontal drift.
        play.Step(90);
        play.Settle();

        Float3 landed = play.Scene.GetWorldPosition(hero);
        Assert.True(Near(landed.X, 8.0f, 0.1f));
        Assert.True(Near(landed.Z, -4.0f, 0.1f));
        Assert.True(Near(landed.Y, 0.9f, 0.05f));
    }

    /// The push strength is applied LIVE each step, so a strong character shoves a crate a weak one
    /// would only nudge.
    [Fact]
    public void AStrongCharacterShovesADynamicCrate()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();

        // Small, so a real shove reads clearly.
        EntityHandle crate = play.AddBox(0.31f);
        play.Bodies.Edit(crate).HalfExtents = new Float3(0.3f, 0.3f, 0.3f);
        play.Scene.SetLocalPosition(crate, new Float3(1.0f, 0.31f, 0.0f));
        EntityHandle hero = AddHero(play);
        play.Characters.Edit(hero).MaxStrength = 8000.0f;

        play.Start();
        play.Step(20);

        float start = play.Scene.GetWorldPosition(crate).X;
        play.Characters.Edit(hero).MoveVelocity = new Float3(2.0f, 0.0f, 0.0f);
        play.Step(150);
        play.Settle();

        Assert.True(play.Scene.GetWorldPosition(crate).X > (start + 0.3f));
    }

    /// A character walking into a trigger raises TriggerEnter, and walking out TriggerExit. A
    /// character is a swept capsule, not a body in the solver, so the world's contact listener
    /// never saw it; the world now tests the capsule against triggers after each sweep and raises
    /// the events itself (a checkpoint is a trigger a player walks into). This test pinned the gap
    /// until then.
    [Fact]
    public void ACharacterWalkingIntoATriggerRaisesEnterAndOutOfItExit()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();

        EntityHandle volume = play.AddBox(0.9f, MotionKind.Kinematic);
        play.Scene.SetLocalPosition(volume, new Float3(3.0f, 0.9f, 0.0f));
        {
            ref RigidBodyComponent sensor = ref play.Bodies.Edit(volume);
            sensor.IsTrigger = true;
            sensor.HalfExtents = new Float3(0.7f, 1.0f, 0.7f);
        }

        EntityHandle hero = AddHero(play);
        play.Start();
        play.Step(20);

        RecordingContactSink recorder = new RecordingContactSink();
        play.Scene.AddEntityEventSink(recorder);
        try
        {
            // Straight through where the trigger is (x 2.3 to 3.7) and out past it.
            ref CharacterComponent character = ref play.Characters.Edit(hero);
            character.MoveVelocity = new Float3(3.0f, 0.0f, 0.0f);

            int entered = 0;
            int exited = 0;
            float enteredAt = 0.0f;
            for (int i = 0; i < 240; i++)
            {
                play.Step(1);
                foreach (RecordedContact contact in recorder.Contacts)
                {
                    // The volume's own event: each side of a contact is told once.
                    if (!((contact.A == volume) && (contact.B == hero)))
                    {
                        continue;
                    }

                    if ((contact.Kind == ContactKind.TriggerEnter) && (entered++ == 0))
                    {
                        enteredAt = character.CurrPosition.X;
                    }

                    if (contact.Kind == ContactKind.TriggerExit)
                    {
                        exited++;
                    }
                }

                recorder.Contacts.Clear();
            }

            // It really did walk through the volume and out.
            Assert.True(character.CurrPosition.X > 4.5f, $"at {character.CurrPosition.X}");
            Assert.Equal(1, entered);
            Assert.Equal(1, exited);

            // In when the capsule (radius 0.35) reaches the box's near side, give or take a step.
            Assert.True((enteredAt > 1.6f) && (enteredAt < 2.3f), $"entered at {enteredAt}");
        }
        finally
        {
            play.Scene.RemoveEntityEventSink(recorder);
        }
    }

    /// The standard recipe stands still on a slope (a grounded character moves only by its input);
    /// a board drives the whole velocity, integrating gravity along the ground's normal.
    [Fact]
    public void ADrivenCharacterKeepsMomentumDownASlope()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        float tilt = 15.0f * Pi / 180.0f;
        EntityHandle slope = play.Scene.CreateEntity("slope");
        Transform tilted = new Transform
        {
            // Rises to +x.
            Rotation = Quaternion.FromAxisAngle(new Float3(0.0f, 0.0f, 1.0f), tilt),
        };
        play.Scene.SetLocalTransform(slope, tilted);
        ref RigidBodyComponent body = ref play.Bodies.Add(slope);
        body.Motion = MotionKind.Static;
        body.Layer = PhysicsLayer.Static;
        body.HalfExtents = new Float3(40.0f, 0.5f, 5.0f);
        EntityHandle rider = play.Scene.CreateEntity("rider");
        play.Scene.SetLocalPosition(rider,
            new Float3(15.0f, (15.0f * Tan(tilt)) + 1.6f, 0.0f));
        _ = play.Characters.Add(rider);
        play.Start();

        // Falls onto the slope and settles.
        play.Step(60);

        ref CharacterComponent character = ref play.Characters.Edit(rider);
        Assert.Equal(CharacterGround.OnGround, character.Ground);
        Assert.True(Near(character.GroundNormal.X, -Sin(tilt), 0.02f),
            $"{character.GroundNormal.X}");
        Assert.True(Near(character.GroundNormal.Y, Cos(tilt), 0.02f));
        float standing = character.CurrPosition.X;
        play.Step(30);
        Assert.True(Near(character.CurrPosition.X, standing, 0.01f),
            "the standard recipe holds");
        Assert.True(Near(character.Velocity.X, 0.0f, 0.05f));

        // Driven: each step, gravity less its part along the normal, added to the velocity it has,
        // which is kept along the ground.
        Float3 gravity = new Float3(0.0f, -9.81f, 0.0f);
        float dt = 1.0f / 60.0f;
        for (int i = 0; i < 60; i++)
        {
            Float3 n = character.GroundNormal;
            Float3 v = character.Velocity;
            if (character.Grounded)
            {
                Float3 along = gravity - (n * Dot(gravity, n));
                v = v - (n * Dot(v, n)) + (along * dt);
            }
            else
            {
                v += gravity * dt;
            }

            character.Drive(v);
            play.Step();
        }

        // One second down a 15 degree slope, frictionless: about g sin 15 = 2.5 m/s, downhill (-x).
        Assert.True(character.Grounded);
        Assert.True((character.Velocity.X < -2.0f) && (character.Velocity.X > -3.0f),
            $"{character.Velocity.X}");
        Assert.True(character.CurrPosition.X < (standing - 1.0f));

        // A move hands control back to the standard recipe, which stops it.
        character.Move(0.0f, 0.0f);
        Assert.False(character.Driving);
        play.Step(2);
        float stopped = character.CurrPosition.X;
        play.Step(30);
        Assert.True(Near(character.CurrPosition.X, stopped, 0.01f));

        // A teleport drops a driven character's momentum as well.
        character.Drive(new Float3(-5.0f, 0.0f, 0.0f));
        character.SetPosition(new Float3(15.0f, (15.0f * Tan(tilt)) + 1.6f, 0.0f));
        play.Step(1);
        Assert.Equal(0.0f, character.DriveVelocity.X);
        Assert.Equal(0.0f, character.Velocity.X);
    }

    private static bool Near(float a, float b, float epsilon = 0.001f) =>
        PhysicsPlayScene.Near(a, b, epsilon);

    private static EntityHandle AddHero(PhysicsPlayScene play)
    {
        EntityHandle hero = play.Scene.CreateEntity("hero");
        play.Scene.SetLocalPosition(hero, new Float3(0.0f, 0.9f, 0.0f));
        _ = play.Characters.Add(hero);
        return hero;
    }
}
