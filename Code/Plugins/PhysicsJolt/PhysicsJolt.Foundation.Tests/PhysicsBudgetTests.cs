using System;
using Diligent.Core.Logging;
using Xunit;

using static Diligent.Physics.Tests.PhysicsFixture;

namespace Diligent.Physics.Tests;

/// What a world shares and what it says when a budget is met.
[Collection("Physics")]
public sealed class PhysicsBudgetTests
{
    /// CreateBody returned an invalid id with nothing said: a level past the budget lost bodies
    /// silently. It is said once, naming the setting.
    [Fact]
    public void AWorldPastItsBodyBudgetSaysSoOnce()
    {
        RingLogger log = new RingLogger(32, LogLevel.Error, "physics-budget");
        ILogger? previous = GlobalLogger.Detach();
        GlobalLogger.Init(log);
        try
        {
            PhysicsWorldSettings settings = new PhysicsWorldSettings { MaxBodies = 4 };
            using PhysicsWorld world = new PhysicsWorld(settings);
            for (int i = 0; i < 4; i++)
            {
                Assert.True(world.CreateBody(BoxAt(i * 2.0f)).IsValid);
            }

            Assert.False(world.CreateBody(BoxAt(20.0f)).IsValid);
            Assert.False(world.CreateBody(BoxAt(22.0f)).IsValid);
            world.Step(1.0f / 60.0f); // the world steps on with what it holds
        }
        finally
        {
            _ = GlobalLogger.Detach();
            if (previous is not null)
            {
                GlobalLogger.Init(previous);
            }
        }

        Assert.Equal(1, log.Count);
        string line = new string(log.GetMessage(0));
        Assert.Contains("MaxBodies", line, StringComparison.Ordinal);
    }

    /// Each world made its own pool of a thread per core; two scenes ran two pools. They share
    /// one, held while any world is, and each steps as before.
    [Fact]
    public void WorldsShareOneWorkerPoolEachSteppingAsBefore()
    {
        int before = PhysicsJobPool.Users;
        {
            using PhysicsWorld first = new PhysicsWorld();
            using PhysicsWorld second = new PhysicsWorld();
            Assert.Equal(before + 2, PhysicsJobPool.Users);
            _ = first.CreateBody(FloorDesc());
            _ = second.CreateBody(FloorDesc());
            BodyId a = first.CreateBody(BoxAt(3.0f));
            BodyId b = second.CreateBody(BoxAt(3.0f));
            for (int i = 0; i < 120; i++)
            {
                first.Step(1.0f / 60.0f);
                second.Step(1.0f / 60.0f);
            }

            first.GetBodyTransform(a, out Diligent.Core.Float3 pa, out _);
            second.GetBodyTransform(b, out Diligent.Core.Float3 pb, out _);
            Assert.True(Near(pa.Y, 0.5f, 0.03f), $"first at {pa.Y}");
            Assert.True(Near(pb.Y, 0.5f, 0.03f), $"second at {pb.Y}");
        }

        Assert.Equal(before, PhysicsJobPool.Users);
    }
}
