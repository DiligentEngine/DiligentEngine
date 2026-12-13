using Diligent.Core;
using Xunit;

namespace Particles.Tests;

/// The structure of arrays container: lazy allocation, checked typed access, and the swap
/// remove that keeps it dense.
public class ParticleStreamTests
{
    [Fact]
    public void TheCoreStreamsExistAndTheRestAreLazy()
    {
        ParticleStreamContainer streams = new ParticleStreamContainer(64);
        Assert.NotNull(streams.Positions);
        Assert.NotNull(streams.Ages);
        Assert.NotNull(streams.Lifetimes);
        Assert.Null(streams.Velocities);

        streams.EnsureStream(ParticleStreamId.Velocity, StreamElementType.Float3);
        Assert.NotNull(streams.Velocities);
    }

    [Fact]
    public void EnsureStreamIsIdempotent()
    {
        ParticleStreamContainer streams = new ParticleStreamContainer(64);
        streams.EnsureStream(ParticleStreamId.Velocity, StreamElementType.Float3);
        ParticleStream? before = streams.GetStream(ParticleStreamId.Velocity);
        streams.EnsureStream(ParticleStreamId.Velocity, StreamElementType.Float3);

        // The SAME object, so a second module declaring the channel does not discard what the
        // first one already wrote.
        Assert.Same(before, streams.GetStream(ParticleStreamId.Velocity));
    }

    [Fact]
    public void TypedAccessRefusesTheWrongElementType()
    {
        ParticleStreamContainer streams = new ParticleStreamContainer(64);
        streams.EnsureStream(ParticleStreamId.Velocity, StreamElementType.Float3);

        // Null rather than a reinterpreted read of somebody else's bytes.
        Assert.Null(streams.GetCPUStream<float>(ParticleStreamId.Velocity));
        Assert.NotNull(streams.GetCPUStream<Float3>(ParticleStreamId.Velocity));
    }

    [Fact]
    public void SwapRemoveKeepsTheArraysDense()
    {
        ParticleStreamContainer streams = new ParticleStreamContainer(16);
        for (int i = 0; i < 5; i++)
        {
            streams.Positions![i] = new Float3(i, 0, 0);
            streams.Ages![i] = 0.0f;
            streams.Lifetimes![i] = 1.0f;
        }

        streams.AliveCount = 5;

        // Killing one pulls the LAST particle into its slot.
        streams.SwapRemove(1);
        Assert.Equal(4, streams.AliveCount);
        Assert.Equal(4.0f, streams.Positions![1].X, 0.001f);
    }

    [Fact]
    public void CompactDeadDropsEverythingPastItsLifetime()
    {
        ParticleStreamContainer streams = new ParticleStreamContainer(16);
        for (int i = 0; i < 5; i++)
        {
            streams.Positions![i] = new Float3(i, 0, 0);
            streams.Ages![i] = 0.0f;
            streams.Lifetimes![i] = 1.0f;
        }

        streams.AliveCount = 5;

        streams.Ages![0] = 2.0f;
        streams.Ages[2] = 2.0f;
        Assert.Equal(2, streams.CompactDead());
        Assert.Equal(3, streams.AliveCount);
    }

    [Fact]
    public void TheLifeRatioIsAgeOverLifetime()
    {
        ParticleStreamContainer streams = new ParticleStreamContainer(4);
        streams.AliveCount = 2;
        streams.Ages![0] = 0.5f;
        streams.Lifetimes![0] = 2.0f;
        Assert.Equal(0.25f, streams.GetLifeRatio(0), 0.001f);

        // A particle with no lifetime reads the END of every curve rather than dividing by
        // nothing.
        streams.Ages[1] = 1.0f;
        streams.Lifetimes[1] = 0.0f;
        Assert.Equal(1.0f, streams.GetLifeRatio(1), 0.001f);
    }
}
