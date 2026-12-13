using System;
using Diligent.Core;
using Xunit;

namespace Particles.Tests;

/// The trail ring buffers, and the compaction that has to move them with their particles.
public class ParticleTrailTests
{
    [Fact]
    public void TheRingFillsAndCapsAtItsLength()
    {
        ParticleSystem system = new ParticleSystem(100);
        BuildTrailSystem(system, 3, 4);
        Assert.True(system.Trail.IsActive);

        system.Update(0.1f);
        Assert.Equal(3, system.AliveCount);
        Assert.Equal(4, system.TrailMaxPoints);
        Assert.Equal(1, system.TrailStates[0].Count);

        for (int i = 0; i < 10; i++)
        {
            system.Update(0.1f);
        }

        Span<ParticleTrailState> states = system.TrailStates;
        Assert.Equal(3, states.Length);
        foreach (ParticleTrailState state in states)
        {
            Assert.Equal(4, state.Count);
        }
    }

    [Fact]
    public void TheNewestPointIsTheParticlesPosition()
    {
        ParticleSystem system = new ParticleSystem(100);
        BuildTrailSystem(system, 3, 4);
        for (int i = 0; i < 6; i++)
        {
            system.Update(0.1f);
        }

        int head = system.TrailStates[0].Head;
        Assert.Equal(system.Streams.Positions![0].X, system.TrailPoints[head].Position.X, 0.001f);
    }

    [Fact]
    public void TheRecordIntervalGatesHowOftenPointsAreAdded()
    {
        ParticleSystem system = new ParticleSystem(100);
        BuildTrailSystem(system, 1, 16);
        system.Trail.RecordInterval = 0.5f;

        // A distance gate far out of reach, so only the interval can trigger a record.
        system.Trail.MinVertexDistance = 1.0e9f;

        for (int i = 0; i < 10; i++)
        {
            system.Update(0.1f);
        }

        Assert.Equal(1, system.AliveCount);

        // The first point plus roughly two interval points, not one per frame.
        int count = system.TrailStates[0].Count;
        Assert.True((count >= 2) && (count <= 4));
    }

    [Fact]
    public void ADistantParticleRecordsBeforeItsIntervalIsUp()
    {
        ParticleSystem system = new ParticleSystem(100);
        BuildTrailSystem(system, 1, 16);

        // The interval will never fire in this test; only the distance can.
        system.Trail.RecordInterval = 1.0e9f;
        system.Trail.MinVertexDistance = 0.1f;

        for (int i = 0; i < 10; i++)
        {
            system.Update(0.1f);
        }

        Assert.True(system.TrailStates[0].Count > 1);
    }

    [Fact]
    public void CompactionKeepsTheTrailsAlignedAndDrainsCleanly()
    {
        ParticleSystem system = new ParticleSystem(100)
        {
            RenderMode = ParticleRenderMode.Trail,
        };

        system.Trail.Enabled = true;
        system.Trail.MaxPoints = 8;
        system.Trail.RecordInterval = 0.0f;
        system.Trail.MinVertexDistance = 0.0f;
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(0.25f, 0.25f);
        system.AddInitializer<VelocityInitializer>().BaseVelocity = new Float3(2, 0, 0);
        system.Emitter.Mode = EmissionMode.Continuous;
        system.Emitter.SpawnRate = 200.0f;

        for (int i = 0; i < 30; i++)
        {
            system.Update(0.02f);
        }

        Span<ParticleTrailState> states = system.TrailStates;
        Assert.Equal(system.AliveCount, states.Length);
        foreach (ParticleTrailState state in states)
        {
            Assert.True((state.Count >= 0) && (state.Count <= 8));
        }

        system.Emitter.IsEmitting = false;
        for (int i = 0; i < 30; i++)
        {
            system.Update(0.02f);
        }

        Assert.Equal(0, system.AliveCount);
    }

    /// A moving trail system, recording every frame.
    private static void BuildTrailSystem(ParticleSystem system, int burst, int maxPoints)
    {
        system.RenderMode = ParticleRenderMode.Trail;
        system.Trail.Enabled = true;
        system.Trail.MaxPoints = maxPoints;
        system.Trail.RecordInterval = 0.0f;
        system.Trail.MinVertexDistance = 0.0f;
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(100.0f, 100.0f);
        system.AddInitializer<VelocityInitializer>().BaseVelocity = new Float3(5, 0, 0);
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = burst;
        system.Emitter.BurstInterval = 0.0f;
    }
}
