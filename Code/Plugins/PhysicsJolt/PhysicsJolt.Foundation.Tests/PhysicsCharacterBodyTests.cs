using System.Collections.Generic;
using Diligent.Core;
using Xunit;

using static Diligent.Physics.Tests.PhysicsFixture;

namespace Diligent.Physics.Tests;

/// A character is in the world through an inner body of its capsule, and a ray or sweep passes out
/// of the body it starts inside, so the character's own probes still work.
[Collection("Physics")]
public sealed class PhysicsCharacterBodyTests
{
    /// A character standing on the floor at `x` (capsule centre 0.9 above it), settled.
    private static CharacterId StandingCharacter(PhysicsWorld world, float x, ulong userData)
    {
        CharacterDesc desc = new CharacterDesc
        {
            Position = new Float3(x, 0.9f, 0.0f),
            UserData = userData,
        };
        CharacterId id = world.CreateCharacter(desc);
        for (int i = 0; i < 10; i++)
        {
            world.SetCharacterVelocity(id, new Float3(0.0f, -1.0f, 0.0f));
            world.Step(Step);
            world.UpdateCharacter(id, Step);
        }

        return id;
    }

    /// A character had no body of its own: rays, overlaps and other bodies passed through it.
    [Fact]
    public void ARayFindsACharacterAndARayFromInsideItDoesNot()
    {
        using PhysicsWorld world = new PhysicsWorld();
        BodyDesc floor = FloorDesc();
        floor.UserData = 1;
        _ = world.CreateBody(floor);
        CharacterId character = StandingCharacter(world, 0.0f, 77);
        Assert.True(character.IsValid);

        Assert.True(world.RayCast(new Float3(-5.0f, 0.9f, 0.0f), new Float3(1.0f, 0.0f, 0.0f),
            10.0f, out RayHit hit));
        Assert.Equal(77ul, hit.UserData);
        Assert.True(Near(hit.Position.X, -0.35f, 0.02f),
            $"the capsule's surface, at {hit.Position.X}");

        // From the character's own centre, down: out of its capsule, onto the floor.
        Assert.True(world.RayCast(world.CharacterPosition(character),
            new Float3(0.0f, -1.0f, 0.0f), 5.0f, out hit));
        Assert.Equal(1ul, hit.UserData);

        // The same ray told to pass the floor over finds nothing.
        Assert.False(world.RayCast(world.CharacterPosition(character),
            new Float3(0.0f, -1.0f, 0.0f), 5.0f, out hit, 0xFFFFFFFF, false, 1));

        // An overlap at the character finds it.
        List<BodyId> found = [];
        QueryShape probe = new QueryShape { Kind = ShapeKind.Sphere, Radius = 0.2f };
        world.ShapeOverlap(probe, world.CharacterPosition(character), Quaternion.Identity, found);
        bool sawCharacter = false;
        foreach (BodyId id in found)
        {
            sawCharacter = sawCharacter || (world.UserData(id) == 77);
        }

        Assert.True(sawCharacter);
    }

    [Fact]
    public void RaysAndSweepsPassOutOfTheBodyTheyStartInside()
    {
        using PhysicsWorld world = new PhysicsWorld();
        BodyDesc floor = FloorDesc();
        floor.UserData = 1;
        _ = world.CreateBody(floor);
        BodyDesc crate = BoxAt(2.0f, MotionKind.Static);
        crate.UserData = 9;
        Assert.True(world.CreateBody(crate).IsValid);

        // From the crate's middle, down: the floor, not the crate at distance nought.
        Assert.True(world.RayCast(new Float3(0.0f, 2.0f, 0.0f), new Float3(0.0f, -1.0f, 0.0f),
            5.0f, out RayHit hit));
        Assert.Equal(1ul, hit.UserData);

        // From above, the crate is solid as ever.
        Assert.True(world.RayCast(new Float3(0.0f, 5.0f, 0.0f), new Float3(0.0f, -1.0f, 0.0f),
            10.0f, out hit));
        Assert.Equal(9ul, hit.UserData);
        Assert.True(Near(hit.Position.Y, 2.5f, 0.025f), $"the crate's top, at {hit.Position.Y}");

        // A small sphere swept down from inside the crate leaves it and lands on the floor.
        QueryShape ball = new QueryShape { Kind = ShapeKind.Sphere, Radius = 0.1f };
        Assert.True(world.ShapeCast(ball, new Float3(0.0f, 2.0f, 0.0f), Quaternion.Identity,
            new Float3(0.0f, -1.0f, 0.0f), 5.0f, out hit));
        Assert.Equal(1ul, hit.UserData);
    }

    /// Without a character-vs-character check, two characters walked through one another.
    [Fact]
    public void TwoCharactersWalkingIntoEachOtherStopAtEachOther()
    {
        using PhysicsWorld world = new PhysicsWorld();
        _ = world.CreateBody(FloorDesc());
        CharacterId left = StandingCharacter(world, -2.0f, 1);
        CharacterId right = StandingCharacter(world, 2.0f, 2);
        for (int i = 0; i < 180; i++)
        {
            world.SetCharacterVelocity(left, new Float3(2.0f, -1.0f, 0.0f));
            world.SetCharacterVelocity(right, new Float3(-2.0f, -1.0f, 0.0f));
            world.Step(Step);
            world.UpdateCharacter(left, Step);
            world.UpdateCharacter(right, Step);
        }

        float gap = world.CharacterPosition(right).X - world.CharacterPosition(left).X;
        Assert.True(gap > 0.6f,
            $"gap {gap}: two radii (0.35 each), less a small contact slack");
    }
}
