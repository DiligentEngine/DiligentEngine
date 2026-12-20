using System.Collections.Generic;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Particles.Tests;

/// The per frame loop: emission, integration, ageing, the budget, level of detail and
/// determinism.
public class ParticleSystemTests
{
    [Fact]
    public void ContinuousEmissionSpawnsIntegratesAndAgesOut()
    {
        ParticleSystem system = new ParticleSystem(10000);
        BuildFountain(system, 100.0f);

        // A tenth of a second at a hundred a second.
        system.Update(0.1f);
        Assert.True((system.AliveCount >= 9) && (system.AliveCount <= 11));

        // The velocity carried them up, so position was integrated.
        Assert.True(system.Streams.Positions![0].Y > 0.0f);

        system.Emitter.IsEmitting = false;
        for (int i = 0; i < 300; i++)
        {
            system.Update(0.016f);
        }

        Assert.Equal(0, system.AliveCount);
    }

    /// A moving emitter passes its velocity on: the displacement over one step divided by that
    /// step's time, however long the system has run.
    [Fact]
    public void TheEmittersVelocityIsItsDisplacementOverTheStep()
    {
        ParticleSystem system = new ParticleSystem(100);
        VelocityInitializer velocity = system.AddInitializer<VelocityInitializer>();
        velocity.BaseVelocity = new Float3(0, 0, 0);
        velocity.VelocityInheritance = 1.0f;
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(5.0f, 5.0f);
        system.Emitter.Mode = EmissionMode.Continuous;
        system.Emitter.SpawnRate = 0.0f;

        // Run a while standing still, so the total time is far from one step's.
        for (int i = 0; i < 50; i++)
        {
            system.Update(0.1f);
        }

        Assert.Equal(0, system.AliveCount);

        // Move one unit along x during one tenth of a second that spawns: ten units a second.
        system.Emitter.SpawnRate = 100.0f;
        system.Position = new Float3(1, 0, 0);
        system.Update(0.1f);
        Assert.True(system.AliveCount > 0);
        Float3 v = system.Streams.StartVelocities![0];
        Assert.Equal(10.0f, v.X, 1e-3f);
        Assert.Equal(0.0f, v.Y, 1e-3f);
    }

    [Fact]
    public void TheBudgetIsAHardCap()
    {
        ParticleSystem system = new ParticleSystem(50);
        BuildFountain(system, 100000.0f);
        for (int i = 0; i < 10; i++)
        {
            system.Update(0.1f);
        }

        Assert.True(system.AliveCount <= 50);
    }

    [Fact]
    public void ModulesCanBeAddedAndRemoved()
    {
        ParticleSystem system = new ParticleSystem(100);
        BuildFountain(system);
        Assert.Equal(4, system.InitializerCount);
        Assert.Equal(1, system.BehaviorCount);

        system.RemoveInitializer(0);
        Assert.Equal(3, system.InitializerCount);
        system.RemoveBehavior(0);
        Assert.Equal(0, system.BehaviorCount);

        // Out of range is a no-op, not a crash.
        system.RemoveInitializer(99);
        Assert.Equal(3, system.InitializerCount);
    }

    [Fact]
    public void ReorderingPreservesIdentityAndRespectsBounds()
    {
        ParticleSystem system = new ParticleSystem(100);
        GravityBehavior gravity = system.AddBehavior<GravityBehavior>();
        DragBehavior drag = system.AddBehavior<DragBehavior>();
        WindBehavior wind = system.AddBehavior<WindBehavior>();
        Assert.Same(gravity, system.GetBehavior(0));
        Assert.Same(wind, system.GetBehavior(2));

        system.MoveBehavior(2, 0);
        Assert.Same(wind, system.GetBehavior(0));
        Assert.Same(gravity, system.GetBehavior(1));
        Assert.Same(drag, system.GetBehavior(2));

        system.MoveBehavior(0, 2);
        Assert.Same(wind, system.GetBehavior(2));
        Assert.Same(gravity, system.GetBehavior(0));

        system.MoveBehavior(0, 5);
        Assert.Same(gravity, system.GetBehavior(0));
        Assert.Equal(3, system.BehaviorCount);
    }

    [Fact]
    public void ResizingTheBudgetRedeclaresTheStreams()
    {
        ParticleSystem system = new ParticleSystem(50);
        BuildFountain(system, 500.0f);
        Assert.Equal(50, system.MaxParticles);
        for (int i = 0; i < 30; i++)
        {
            system.Step(1.0f / 60.0f);
        }

        Assert.Equal(50, system.AliveCount);

        system.SetMaxParticles(2000);
        Assert.Equal(2000, system.MaxParticles);

        // The resize restarts the alive set: the old streams are gone.
        Assert.Equal(0, system.AliveCount);

        for (int i = 0; i < 60; i++)
        {
            system.Step(1.0f / 60.0f);
        }

        Assert.True(system.AliveCount > 50);

        // The same value changes nothing and does not restart it.
        system.SetMaxParticles(2000);
        Assert.Equal(2000, system.MaxParticles);
        Assert.True(system.AliveCount > 50);
    }

    [Fact]
    public void ABurstWithNoIntervalFiresOnce()
    {
        ParticleSystem system = new ParticleSystem(1000);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(5.0f, 5.0f);
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 20;
        system.Emitter.BurstInterval = 0.0f;

        system.Update(0.016f);
        Assert.Equal(20, system.AliveCount);
        system.Update(0.016f);
        Assert.Equal(20, system.AliveCount);
    }

    [Fact]
    public void AOneShotDurationStopsAndALoopingOneRearms()
    {
        ParticleEmitter oneShot = new ParticleEmitter
        {
            Mode = EmissionMode.Continuous,
            SpawnRate = 100.0f,
            Duration = 0.1f,
            Looping = false,
        };

        Assert.Equal(5, oneShot.CalculateSpawnCount(0.05f));

        // The step past the end emits its part inside the window, then the window closes.
        Assert.Equal(5, oneShot.CalculateSpawnCount(0.10f));
        Assert.True(oneShot.CycleDone);
        Assert.Equal(0, oneShot.CalculateSpawnCount(0.05f));

        ParticleEmitter looping = new ParticleEmitter
        {
            Mode = EmissionMode.Continuous,
            SpawnRate = 100.0f,
            Duration = 0.1f,
            Looping = true,
        };

        Assert.Equal(5, looping.CalculateSpawnCount(0.05f));
        Assert.True(looping.CalculateSpawnCount(0.10f) > 0);
    }

    /// A world-space spawn is authored in the emitter's frame: its shape and start velocity turn
    /// with the emitter, and the particles it has already spawned stay where they went. Turned
    /// a quarter about y, the shape's x runs along -z and a velocity along z runs along x.
    [Fact]
    public void AWorldSpaceSpawnTurnsWithTheEmitter()
    {
        ParticleSystem system = new ParticleSystem(100);
        system.AddInitializer<PositionInitializer>().Shape = EmissionShape.Edge(2.0f);
        VelocityInitializer velocity = system.AddInitializer<VelocityInitializer>();
        velocity.BaseVelocity = new Float3(0, 0, 3);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(5.0f, 5.0f);
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 50;
        system.Position = new Float3(10, 0, 0);
        system.Rotation = Quaternion.FromAxisAngle(Float3.UnitY, 1.5707964f);

        system.Update(0.0f);
        Assert.Equal(50, system.AliveCount);
        float farthest = 0.0f;
        for (int i = 0; i < system.AliveCount; i++)
        {
            Float3 position = system.Streams.Positions![i];
            Float3 start = system.Streams.StartVelocities![i];
            Assert.Equal(10.0f, position.X, 1e-4f);
            Assert.Equal(3.0f, start.X, 1e-4f);
            Assert.Equal(0.0f, start.Z, 1e-4f);
            farthest = Max(farthest, Abs(position.Z));
        }

        Assert.True(farthest > 0.5f);

        // The same system simulating in its own space spawns unturned: its draw turns it.
        system.Reset();
        system.SimulationSpace = ParticleSpace.Local;
        system.Update(0.0f);
        Assert.Equal(0.0f, system.Streams.StartVelocities![0].X, 1e-4f);
        Assert.Equal(3.0f, system.Streams.StartVelocities![0].Z, 1e-4f);
    }

    /// A system emits from its offset, in its entity's frame: turned a quarter about y, an
    /// offset along x lands along -z of the entity. A local-space system's offset stays in the
    /// entity's frame, where its draw places it.
    [Fact]
    public void ASystemEmitsFromItsOffsetInItsEntitysFrame()
    {
        ParticleSystem system = new ParticleSystem(8);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(5.0f, 5.0f);
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 1;
        system.Offset = new Float3(2, 1, 0);
        system.Position = new Float3(10, 0, 0);
        system.Rotation = Quaternion.FromAxisAngle(Float3.UnitY, 1.5707964f);

        system.Update(0.0f);
        Float3 born = system.Streams.Positions![0];
        Assert.Equal(10.0f, born.X, 1e-4f);
        Assert.Equal(1.0f, born.Y, 1e-4f);
        Assert.Equal(-2.0f, born.Z, 1e-4f);

        system.Reset();
        system.SimulationSpace = ParticleSpace.Local;
        system.Update(0.0f);
        Assert.Equal(new Float3(2, 1, 0), system.Streams.Positions![0]);
    }

    /// A looping window's interval bursts fall at the same times in every cycle, counted from
    /// its start: a one second window bursting every quarter, three times, bursts at a quarter,
    /// a half and three quarters, then at one and a quarter, not at one. Steps of a sixteenth,
    /// so the sums are exact.
    [Fact]
    public void ALoopingWindowsBurstsKeepTheirTimesEveryCycle()
    {
        ParticleEmitter emitter = new ParticleEmitter
        {
            Mode = EmissionMode.Burst,
            BurstCount = 1,
            BurstInterval = 0.25f,
            BurstCycles = 3,
            Duration = 1.0f,
            Looping = true,
        };

        List<float> bursts = [];
        for (int step = 1; step <= 32; step++)
        {
            if (emitter.CalculateSpawnCount(0.0625f) > 0)
            {
                bursts.Add(step * 0.0625f);
            }
        }

        Assert.Equal([0.25f, 0.5f, 0.75f, 1.25f, 1.5f, 1.75f], bursts);

        // One step over two whole windows fires each window's three.
        emitter.Reset();
        Assert.Equal(6, emitter.CalculateSpawnCount(2.0f));
    }

    /// The lifetime curves scale each particle's start colour, its random tint included, and do
    /// not compound however many steps run: a start of (0.5, 1, 1, 0.8) under a colour curve of
    /// (1, 0.5, 1, 1) and an alpha curve of a half reads (0.5, 0.5, 1, 0.4) step after step.
    [Fact]
    public void LifetimeColourCurvesScaleTheStartColourWithoutCompounding()
    {
        ParticleSystem system = new ParticleSystem(8);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(100.0f, 100.0f);
        system.AddInitializer<ColorInitializer>().Color =
            RangeColor.Constant(new Float4(0.5f, 1.0f, 1.0f, 0.8f));
        system.AddBehavior<AlphaOverLifetimeBehavior>().Curve = ParticleCurveFloat.Constant(0.5f);
        system.AddBehavior<ColorOverLifetimeBehavior>().Curve =
            ParticleCurveColor.Constant(new Float4(1.0f, 0.5f, 1.0f, 1.0f));
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 1;

        for (int step = 0; step < 5; step++)
        {
            system.Update(0.0625f);
            Float4 color = system.Streams.Colors![0];
            Assert.Equal(0.5f, color.X, 1e-5f);
            Assert.Equal(0.5f, color.Y, 1e-5f);
            Assert.Equal(1.0f, color.Z, 1e-5f);
            Assert.Equal(0.4f, color.W, 1e-5f);
        }
    }

    /// With a random start each particle draws its own place on the sheet at birth, kept for
    /// its life; without one, none is drawn.
    [Fact]
    public void ARandomFlipbookStartGivesEachParticleItsOwn()
    {
        ParticleSystem system = new ParticleSystem(32);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(5.0f, 5.0f);
        system.Flipbook = new FlipbookSettings
        {
            Enabled = true,
            Columns = 4,
            Rows = 4,
        };
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 16;

        system.Update(0.0f);
        Assert.Null(system.Streams.FlipbookStarts);

        system.Reset();
        system.Flipbook.RandomStart = true;
        system.Update(0.0f);
        CPUStream<float> starts = system.Streams.FlipbookStarts!;
        HashSet<int> cells = [];
        for (int i = 0; i < system.AliveCount; i++)
        {
            Assert.InRange(starts[i], 0.0f, 0.99999f);
            cells.Add((int)(starts[i] * 16));
        }

        Assert.True(cells.Count > 4, $"{cells.Count} cells among sixteen particles");
        float first = starts[0];
        system.Update(0.1f);
        Assert.Equal(first, system.Streams.FlipbookStarts![0]);
    }

    /// A step longer than a one-shot's whole window (a frame hitch) still fires its burst and
    /// its rate's share, then the one-shot is done.
    [Fact]
    public void AStepLongerThanAOneShotsWindowStillFiresItsBurst()
    {
        ParticleEmitter flash = new ParticleEmitter
        {
            Mode = EmissionMode.ContinuousAndBurst,
            SpawnRate = 40.0f,
            BurstCount = 6,
            Duration = 0.1f,
            Looping = false,
        };

        // 0.15 s: the burst, and the rate over the 0.1 s inside the window.
        Assert.Equal(10, flash.CalculateSpawnCount(0.15f));
        Assert.True(flash.CycleDone);
        Assert.False(flash.IsEmitting);
        Assert.Equal(0, flash.CalculateSpawnCount(0.15f));
    }

    /// A start delay holds every emission off, the bursts too; the part of a step past its end
    /// emits; the emission window counts from its end; a loop does not wait again; a reset waits
    /// again. Step lengths are powers of two, so the sums are exact.
    [Fact]
    public void AStartDelayHoldsEmissionAndTheWindowStartsAfterIt()
    {
        ParticleEmitter burst = new ParticleEmitter
        {
            Mode = EmissionMode.Burst,
            BurstCount = 10,
            StartDelay = 0.5f,
        };
        Assert.True(burst.Waiting);
        Assert.Equal(0, burst.CalculateSpawnCount(0.25f));
        Assert.Equal(10, burst.CalculateSpawnCount(0.5f));
        Assert.False(burst.Waiting);

        // A rate of 8 a second: the half second past the delay's end emits 4, not the step's 8.
        ParticleEmitter oneShot = new ParticleEmitter
        {
            Mode = EmissionMode.Continuous,
            SpawnRate = 8.0f,
            StartDelay = 0.5f,
            Duration = 1.0f,
            Looping = false,
        };
        Assert.Equal(4, oneShot.CalculateSpawnCount(1.0f));

        // The window runs a whole second from the delay's end, not from the start: a second and a
        // quarter in, a quarter second of it is left.
        Assert.Equal(2, oneShot.CalculateSpawnCount(0.25f));
        Assert.False(oneShot.CycleDone);
        Assert.Equal(2, oneShot.CalculateSpawnCount(0.5f));
        Assert.True(oneShot.CycleDone);
        Assert.Equal(0, oneShot.CalculateSpawnCount(0.5f));

        ParticleEmitter looping = new ParticleEmitter
        {
            Mode = EmissionMode.Continuous,
            SpawnRate = 8.0f,
            StartDelay = 0.5f,
            Duration = 1.0f,
            Looping = true,
        };
        Assert.Equal(0, looping.CalculateSpawnCount(0.5f));
        Assert.Equal(8, looping.CalculateSpawnCount(1.0f));

        // Into the second cycle with no second wait.
        Assert.Equal(4, looping.CalculateSpawnCount(0.5f));

        looping.Reset();
        Assert.True(looping.Waiting);
        Assert.Equal(0, looping.CalculateSpawnCount(0.25f));
    }

    /// A system with a start delay has nothing alive until it ends, and a restart waits again. A
    /// prewarm runs as the system's first seconds would, so it spends the delay before anything
    /// else.
    [Fact]
    public void ASystemsStartDelayKeepsItEmptyUntilItEndsAndPrewarmSpendsIt()
    {
        ParticleSystem system = new ParticleSystem(1000, 7);
        BuildFountain(system);
        system.Emitter.StartDelay = 0.5f;
        system.Update(0.25f);
        Assert.Equal(0, system.AliveCount);
        system.Update(0.5f);
        Assert.True(system.AliveCount > 0);

        system.Reset();
        system.Update(0.25f);
        Assert.Equal(0, system.AliveCount);

        ParticleSystem prewarmed = new ParticleSystem(1000, 7);
        BuildFountain(prewarmed);
        prewarmed.Emitter.StartDelay = 0.5f;
        prewarmed.PrewarmTime = 1.0f;
        prewarmed.Update(0.0f);
        Assert.True(prewarmed.AliveCount > 0);
        Assert.False(prewarmed.Emitter.Waiting);
    }

    [Fact]
    public void TheSameSeedGivesTheSameParticles()
    {
        ParticleSystem a = new ParticleSystem(1000, 42);
        ParticleSystem b = new ParticleSystem(1000, 42);
        BuildFountain(a, 200.0f);
        BuildFountain(b, 200.0f);
        for (int i = 0; i < 20; i++)
        {
            a.Update(0.02f);
            b.Update(0.02f);
        }

        Assert.Equal(b.AliveCount, a.AliveCount);
        Assert.True(a.AliveCount > 0);
        for (int i = 0; i < a.AliveCount; i++)
        {
            Assert.Equal(b.Streams.Positions![i].X, a.Streams.Positions![i].X, 0.001f);
            Assert.Equal(b.Streams.Positions[i].Y, a.Streams.Positions[i].Y, 0.001f);
        }
    }

    [Fact]
    public void ResetReplaysFromTheSeed()
    {
        ParticleSystem system = new ParticleSystem(100, 12345);
        system.AddInitializer<PositionInitializer>().Shape = EmissionShape.Sphere(3.0f);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(5.0f, 5.0f);
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 16;

        system.Update(0.016f);
        Assert.Equal(16, system.AliveCount);
        Float3 first = system.Streams.Positions![3];

        system.Reset();
        system.Update(0.016f);
        Assert.Equal(0.0f, Length(system.Streams.Positions[3] - first), 0.001f);
    }

    [Fact]
    public void BeyondTheCullDistanceNothingSpawns()
    {
        ParticleSystem system = new ParticleSystem(1000);
        BuildFountain(system, 100.0f);
        system.LodStartDistance = 10.0f;
        system.LodCullDistance = 20.0f;
        system.Position = new Float3(0, 0, 0);

        system.Update(0.1f, new Float3(100, 0, 0));
        Assert.Equal(0.0f, system.LodRateMultiplier, 0.001f);
        Assert.Equal(0, system.AliveCount);
        Assert.True(system.IsLodCulled);
    }

    [Fact]
    public void PrewarmPopulatesTheFirstFrame()
    {
        ParticleSystem system = new ParticleSystem(500);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(10.0f, 10.0f);
        system.Emitter.SpawnRate = 100.0f;

        // A second of simulation before the first visible frame.
        system.PrewarmTime = 1.0f;

        system.Update(0.016f);
        Assert.True(system.AliveCount > 50);
    }

    [Fact]
    public void ACpuOnlyBehaviourKeepsTheSystemOnTheCpu()
    {
        ParticleSystem system = new ParticleSystem(4096)
        {
            DesiredMode = SimulationMode.Auto,
        };

        _ = system.AddBehavior<GravityBehavior>();
        system.ResolveSimulationMode();
        Assert.Equal(SimulationMode.GPU, system.ResolvedMode);

        _ = system.AddBehavior<TurbulenceBehavior>();
        system.ResolveSimulationMode();
        Assert.Equal(SimulationMode.CPU, system.ResolvedMode);
    }

    [Fact]
    public void ASmallSystemStaysOnTheCpuWhateverItSupports()
    {
        ParticleSystem system = new ParticleSystem(64)
        {
            DesiredMode = SimulationMode.Auto,
        };

        _ = system.AddBehavior<GravityBehavior>();
        system.ResolveSimulationMode();

        // The dispatch would cost more than the work.
        Assert.Equal(SimulationMode.CPU, system.ResolvedMode);
    }

    /// The detail level scaled each step's whole spawn count: 30 a second at 60 steps a second
    /// is 0 or 1 a step, and half of 1 truncated to 0, so a thinned slow emitter spawned
    /// nothing.
    [Fact]
    public void ASlowEmitterAtHalfDetailStillSpawnsAtHalfItsRate()
    {
        ParticleSystem system = new ParticleSystem(1000);
        BuildFountain(system, 30.0f);
        system.LodStartDistance = 10.0f;
        system.LodCullDistance = 30.0f;

        // One second, the camera halfway through the fade.
        for (int i = 0; i < 60; i++)
        {
            system.Update(1.0f / 60.0f, new Float3(20.0f, 0.0f, 0.0f));
        }

        // Halfway through the fade (with the minimum rate's floor, a little over a half).
        float scale = system.LodRateMultiplier;
        Assert.True((scale > 0.4f) && (scale < 0.7f), $"scale {scale}");

        // A second at the thinned rate.
        float expected = 30.0f * scale;
        float alive = system.AliveCount;
        Assert.True((alive >= expected - 2.0f) && (alive <= expected + 2.0f),
            $"{alive} alive, {expected} expected");
    }

    /// The last position started at the origin: an emitter placed far away read the whole
    /// distance as one step's motion, and its first particles flew off at it.
    [Fact]
    public void TheFirstStepInheritsNoVelocityFromTheEmittersPlace()
    {
        ParticleSystem system = new ParticleSystem(100);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(1.0f, 1.0f);
        VelocityInitializer velocity = system.AddInitializer<VelocityInitializer>();
        velocity.BaseVelocity = new Float3(0, 0, 0);
        velocity.VelocityInheritance = 1.0f;
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = 4;
        system.Position = new Float3(500.0f, 0.0f, 0.0f);
        system.Update(1.0f / 60.0f);
        Assert.Equal(4, system.AliveCount);
        float speed = Length(system.Streams.Velocities![0]);
        Assert.True(speed < 0.01f, $"first particle at {speed} m/s");
    }

    /// An upward fountain: continuous emission, a two second life, and gravity.
    private static void BuildFountain(ParticleSystem system, float rate = 100.0f)
    {
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(2.0f, 2.0f);
        system.AddInitializer<VelocityInitializer>().BaseVelocity = new Float3(0, 5, 0);
        _ = system.AddInitializer<SizeInitializer>();
        _ = system.AddInitializer<ColorInitializer>();
        _ = system.AddBehavior<GravityBehavior>();
        system.Emitter.Mode = EmissionMode.Continuous;
        system.Emitter.SpawnRate = rate;
    }
}
