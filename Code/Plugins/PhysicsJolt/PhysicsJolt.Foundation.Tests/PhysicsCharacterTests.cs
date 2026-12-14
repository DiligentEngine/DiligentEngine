using Diligent.Core;
using Xunit;

using static Diligent.Core.Math;
using static Diligent.Physics.Tests.PhysicsFixture;

namespace Diligent.Physics.Tests;

/// The character controller: walking, climbing what it can step over, and shoving what it cannot.
[Collection("Physics")]
public sealed class PhysicsCharacterTests
{
    [Fact]
    public void TheCharacterWalksClimbsStepsAndPushesLightBodies()
    {
        using PhysicsWorld world = FlatWorld();

        // A ledge ahead, low enough to step onto, running x from two to ten.
        BodyDesc ledge = new BodyDesc
        {
            Motion = MotionKind.Static,
            Layer = PhysicsLayer.Static,
            Position = new Float3(6.0f, 0.15f, 0.0f),
        };
        ledge.Shapes.Add(new ShapeDesc
        {
            Kind = ShapeKind.Box,
            HalfExtents = new Float3(4.0f, 0.15f, 2.0f),
        });
        Assert.True(world.CreateBody(ledge).IsValid);

        // A light crate ON the ledge, whose face is half a unit up: too tall to stair over, so a
        // walking character has to PUSH it.
        BodyDesc crate = BoxAt(0.8f);
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(crate.Shapes)[0].HalfExtents =
            new Float3(0.25f, 0.25f, 0.25f);
        crate.Position = new Float3(5.2f, 0.56f, 0.0f);
        crate.Density = 100.0f;
        BodyId crateBody = world.CreateBody(crate);

        CharacterDesc desc = new CharacterDesc
        {
            // The capsule's CENTRE, so its feet are on the floor.
            Position = new Float3(0.0f, 0.9f, 0.0f),

            // The default hundred newtons barely beats the crate's friction.
            MaxStrength = 800.0f,
        };
        CharacterId character = world.CreateCharacter(desc);
        Assert.True(character.IsValid);

        // Settle onto the floor.
        for (int i = 0; i < 30; i++)
        {
            world.SetCharacterVelocity(character, new Float3(0.0f, -1.0f, 0.0f));
            world.Step(Step);
            world.UpdateCharacter(character, Step);
        }

        Assert.Equal(CharacterGround.OnGround, world.GetCharacterGround(character));
        Assert.True(Near(world.CharacterPosition(character).Y, 0.9f, 0.02f));

        // Walk into the ledge and climb onto it.
        for (int i = 0; i < 72; i++)
        {
            world.SetCharacterVelocity(character, new Float3(3.0f, 0.0f, 0.0f));
            world.Step(Step);
            world.UpdateCharacter(character, Step);
        }

        Float3 onLedge = world.CharacterPosition(character);
        Assert.True(Near(onLedge.X, 3.6f, 0.15f), $"at x {onLedge.X}");
        Assert.True(Near(onLedge.Y, 1.2f, 0.03f), "standing on the ledge");
        Assert.Equal(CharacterGround.OnGround, world.GetCharacterGround(character));

        // Keep walking into the crate: it is SHOVED rather than climbed.
        for (int i = 0; i < 90; i++)
        {
            world.SetCharacterVelocity(character, new Float3(3.0f, 0.0f, 0.0f));
            world.Step(Step);
            world.UpdateCharacter(character, Step);
        }

        world.GetBodyTransform(crateBody, out Float3 cratePosition, out _);
        Assert.True(cratePosition.X > 5.5f, $"the crate at {cratePosition.X}");
        Assert.True(Near(world.CharacterPosition(character).Y, 1.2f, 0.05f),
            "still walking the ledge");
    }

    /// A board or a sled steers by the slope under it: the character reads the ground's normal,
    /// straight up in the air and for a character that does not exist.
    [Fact]
    public void ACharacterReadsTheNormalOfTheSlopeItStandsOnAndUpInTheAir()
    {
        using PhysicsWorld world = new PhysicsWorld();

        // A slab tilted 20 degrees about Z: it rises toward +x, so its top faces
        // (-sin 20, cos 20, 0).
        float tilt = 20.0f * Pi / 180.0f;
        BodyDesc slope = new BodyDesc
        {
            Motion = MotionKind.Static,
            Layer = PhysicsLayer.Static,
            Rotation = Quaternion.FromAxisAngle(new Float3(0.0f, 0.0f, 1.0f), tilt),
        };
        slope.Shapes.Add(new ShapeDesc
        {
            Kind = ShapeKind.Box,
            HalfExtents = new Float3(20.0f, 0.5f, 5.0f),
        });
        Assert.True(world.CreateBody(slope).IsValid);

        CharacterDesc desc = new CharacterDesc { Position = new Float3(0.0f, 2.5f, 0.0f) };
        CharacterId character = world.CreateCharacter(desc);
        Assert.True(character.IsValid);

        // Falling: in the air, the normal is straight up.
        world.SetCharacterVelocity(character, new Float3(0.0f, -1.0f, 0.0f));
        world.Step(Step);
        world.UpdateCharacter(character, Step);
        Assert.Equal(CharacterGround.InAir, world.GetCharacterGround(character));
        Assert.True(Near(world.CharacterGroundNormal(character).Y, 1.0f, 0.001f));

        // Landed: the slope's own normal (20 degrees is well under the default 50 degree limit).
        for (int i = 0; i < 90; i++)
        {
            world.SetCharacterVelocity(character, new Float3(0.0f, -3.0f, 0.0f));
            world.Step(Step);
            world.UpdateCharacter(character, Step);
        }

        Assert.Equal(CharacterGround.OnGround, world.GetCharacterGround(character));
        Float3 normal = world.CharacterGroundNormal(character);
        Assert.True(Near(normal.X, -Sin(tilt), 0.02f), $"{normal}");
        Assert.True(Near(normal.Y, Cos(tilt), 0.02f));
        Assert.True(Near(normal.Z, 0.0f, 0.02f));

        // An unknown character reads up rather than a zero vector.
        Assert.True(Near(world.CharacterGroundNormal(CharacterId.Invalid).Y, 1.0f, 0.001f));
    }

    /// Every call on a stale or never valid handle is a no-op, since a handle outliving what it
    /// named is ordinary rather than a caller's mistake.
    [Fact]
    public void AStaleCharacterHandleIsSafeToCallOn()
    {
        using PhysicsWorld world = new PhysicsWorld();

        CharacterDesc desc = new CharacterDesc { Position = new Float3(0.0f, 1.0f, 0.0f) };
        CharacterId character = world.CreateCharacter(desc);
        Assert.True(character.IsValid);

        world.DestroyCharacter(character);

        world.SetCharacterVelocity(character, new Float3(1, 0, 0));
        world.SetCharacterStrength(character, 10.0f);
        world.SetCharacterPosition(character, new Float3(5, 5, 5));
        world.UpdateCharacter(character, Step);
        Assert.Equal(new Float3(0, 0, 0), world.CharacterVelocity(character));
        Assert.Equal(new Float3(0, 0, 0), world.CharacterPosition(character));
        Assert.Equal(CharacterGround.InAir, world.GetCharacterGround(character));

        // A slot freed is a slot REUSED, which is what keeps a churn of characters bounded, and
        // the stale handle names nothing in it: not the character that took the slot.
        desc.Position = new Float3(4.0f, 1.0f, 0.0f);
        CharacterId next = world.CreateCharacter(desc);
        Assert.True(next.IsValid);
        Assert.Equal(character.Index, next.Index);
        Assert.NotEqual(character, next);
        world.SetCharacterPosition(character, new Float3(9, 9, 9));
        Assert.Equal(new Float3(0, 0, 0), world.CharacterPosition(character));
        Assert.True(Near(world.CharacterPosition(next).X, 4.0f, 0.001f));
        world.DestroyCharacter(character); // a stale destroy leaves the new one alone
        Assert.True(Near(world.CharacterPosition(next).X, 4.0f, 0.001f));
        world.DestroyCharacter(next);
    }
}
