using System.Collections.Generic;
using Diligent.Core;
using Xunit;

using static Diligent.Physics.Tests.PhysicsFixture;

namespace Diligent.Physics.Tests;

/// Contacts per body pair: begun once however many sub-shapes touch, kept through the bodies'
/// sleep, and a sensor's ended as a trigger exit.
[Collection("Physics")]
public sealed class PhysicsContactPairTests
{
    private static bool IsPair(ContactEvent contact, ulong a, ulong b)
        => ((contact.UserA == a) && (contact.UserB == b))
        || ((contact.UserA == b) && (contact.UserB == a));

    /// Steps the world `steps` times and counts the events of `kind` between bodies tagged `a` and
    /// `b`.
    private static int CountContacts(PhysicsWorld world, int steps, ContactKind kind, ulong a,
        ulong b)
    {
        int count = 0;
        List<ContactEvent> events = [];
        for (int i = 0; i < steps; i++)
        {
            world.Step(Step);
            events.Clear();
            world.DrainContacts(events);
            foreach (ContactEvent contact in events)
            {
                if ((contact.Kind == kind) && IsPair(contact, a, b))
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// A sensor's contact ended as a plain End: a script listening for its trigger exit never
    /// heard it.
    [Fact]
    public void ABodyFallingThroughASensorLeavesItWithATriggerExit()
    {
        using PhysicsWorld world = new PhysicsWorld();
        BodyDesc floor = FloorDesc();
        floor.UserData = 1;
        _ = world.CreateBody(floor);

        BodyDesc sensor = new BodyDesc
        {
            Motion = MotionKind.Kinematic,
            IsTrigger = true,

            // Well above the floor: the box falls clear of it.
            Position = new Float3(0.0f, 5.0f, 0.0f),
            UserData = 7,
        };
        sensor.Shapes.Add(new ShapeDesc
        {
            Kind = ShapeKind.Box,
            HalfExtents = new Float3(1.0f, 1.0f, 1.0f),
        });
        Assert.True(world.CreateBody(sensor).IsValid);

        BodyDesc drop = BoxAt(8.0f);
        drop.UserData = 42;
        Assert.True(world.CreateBody(drop).IsValid);

        int entered = 0;
        int exited = 0;
        int ended = 0;
        List<ContactEvent> events = [];
        for (int i = 0; i < 240; i++)
        {
            world.Step(Step);
            events.Clear();
            world.DrainContacts(events);
            foreach (ContactEvent contact in events)
            {
                if (!IsPair(contact, 7, 42))
                {
                    continue;
                }

                if (contact.Kind == ContactKind.TriggerEnter)
                {
                    entered++;
                }
                else if (contact.Kind == ContactKind.TriggerExit)
                {
                    exited++;
                }
                else if (contact.Kind == ContactKind.End)
                {
                    ended++;
                }
            }
        }

        Assert.Equal(1, entered);
        Assert.Equal(1, exited);
        Assert.Equal(0, ended);
    }

    /// The backend removes a pair's contact when its bodies fall asleep; that read as the box
    /// leaving the floor (an End while it lay still on it).
    [Fact]
    public void ABoxThatSettlesAndSleepsOnTheFloorIsStillInContact()
    {
        using PhysicsWorld world = new PhysicsWorld();
        BodyDesc floor = FloorDesc();
        floor.UserData = 1;
        _ = world.CreateBody(floor);
        BodyDesc drop = BoxAt(1.0f);
        drop.UserData = 42;
        BodyId cube = world.CreateBody(drop);
        Assert.True(cube.IsValid);

        int begun = 0;
        int ended = 0;
        List<ContactEvent> events = [];

        // Ten seconds: long past the box falling asleep.
        for (int i = 0; i < 600; i++)
        {
            world.Step(Step);
            events.Clear();
            world.DrainContacts(events);
            foreach (ContactEvent contact in events)
            {
                if (!IsPair(contact, 1, 42))
                {
                    continue;
                }

                if (contact.Kind == ContactKind.Begin)
                {
                    begun++;
                }
                else if (contact.Kind == ContactKind.End)
                {
                    ended++;
                }
            }
        }

        Assert.Equal(1, begun);
        Assert.Equal(0, ended); // no ends while it lay there
        Assert.False(world.IsBodyActive(cube),
            "it did fall asleep: the case under test happened");

        // Lifted off the floor, it does leave: the kept contact ends.
        world.SetBodyTransform(cube, new Float3(0.0f, 10.0f, 0.0f), Quaternion.Identity);
        Assert.Equal(1, CountContacts(world, 30, ContactKind.End, 1, 42));
    }

    /// Contacts arrived per sub-shape: a two-box compound landing flat raised two Begins.
    [Fact]
    public void ACompoundsTwoChildrenLandingTogetherBeginOneContact()
    {
        using PhysicsWorld world = new PhysicsWorld();
        BodyDesc floor = FloorDesc();
        floor.UserData = 1;
        _ = world.CreateBody(floor);

        BodyDesc twin = new BodyDesc
        {
            Motion = MotionKind.Dynamic,
            Layer = PhysicsLayer.Dynamic,
            Position = new Float3(0.0f, 1.0f, 0.0f),
            UserData = 42,
        };
        foreach (float x in (float[])[-1.0f, 1.0f])
        {
            twin.Shapes.Add(new ShapeDesc
            {
                Kind = ShapeKind.Box,
                HalfExtents = new Float3(0.5f, 0.5f, 0.5f),
                LocalPosition = new Float3(x, 0.0f, 0.0f),
            });
        }

        Assert.True(world.CreateBody(twin).IsValid);
        Assert.Equal(1, CountContacts(world, 120, ContactKind.Begin, 1, 42));
    }
}
