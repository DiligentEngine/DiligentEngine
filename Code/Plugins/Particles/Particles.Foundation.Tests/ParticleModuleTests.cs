using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Particles.Tests;

/// The behaviours, run directly against a container so the effect around them is not part of
/// what is being tested.
public class ParticleModuleTests
{
    [Fact]
    public void GravityPullsVelocityDown()
    {
        ParticleStreamContainer streams = new ParticleStreamContainer(8);
        streams.EnsureStream(ParticleStreamId.Velocity, StreamElementType.Float3);
        streams.AliveCount = 1;
        streams.Velocities![0] = new Float3(0, 0, 0);

        Diligent.Core.Random rng = new Diligent.Core.Random(1);
        ParticleUpdateContext context = Context(ref rng, 0.5f);
        GravityBehavior gravity = new GravityBehavior();
        gravity.Update(streams, ref context);
        Assert.True(streams.Velocities[0].Y < 0.0f);
    }

    [Fact]
    public void DragCannotReverseAParticle()
    {
        ParticleStreamContainer streams = new ParticleStreamContainer(8);
        streams.EnsureStream(ParticleStreamId.Velocity, StreamElementType.Float3);
        streams.AliveCount = 1;
        streams.Velocities![0] = new Float3(10, 0, 0);

        Diligent.Core.Random rng = new Diligent.Core.Random(1);

        // A drag and a step whose product is far past one: the factor floors at nothing
        // rather than going negative.
        ParticleUpdateContext context = Context(ref rng, 1.0f);
        DragBehavior drag = new DragBehavior
        {
            Drag = 5.0f,
        };

        drag.Update(streams, ref context);
        Assert.Equal(0.0f, streams.Velocities[0].X, 0.001f);
    }

    [Fact]
    public void AlphaOverLifetimeSetsTheEnvelopeRatherThanScalingIt()
    {
        ParticleStreamContainer streams = OneMidLifeParticle();

        Diligent.Core.Random rng = new Diligent.Core.Random(1);
        ParticleUpdateContext context = Context(ref rng, 0.016f);
        AlphaOverLifetimeBehavior alpha = new AlphaOverLifetimeBehavior
        {
            Curve = ParticleCurveFloat.Linear(1.0f, 0.0f),
        };

        alpha.Update(streams, ref context);
        float first = streams.Colors![0].W;

        // Running it again at the SAME life ratio must give the same answer. A scaling
        // implementation would compound to nothing within a few frames.
        alpha.Update(streams, ref context);
        alpha.Update(streams, ref context);
        Assert.Equal(0.5f, first, 0.001f);
        Assert.Equal(first, streams.Colors[0].W, 0.001f);
    }

    [Fact]
    public void AnInactiveCurveLeavesTheStreamAlone()
    {
        ParticleStreamContainer streams = OneMidLifeParticle();

        Diligent.Core.Random rng = new Diligent.Core.Random(1);
        ParticleUpdateContext context = Context(ref rng, 0.016f);
        ColorOverLifetimeBehavior color = new ColorOverLifetimeBehavior();
        color.Update(streams, ref context);
        Assert.Equal(1.0f, streams.Colors![0].X, 0.001f);
        Assert.Equal(1.0f, streams.Colors[0].W, 0.001f);
    }

    [Fact]
    public void RotationStillTurnsWithoutACurve()
    {
        ParticleStreamContainer streams = new ParticleStreamContainer(8);
        streams.EnsureStream(ParticleStreamId.Rotation, StreamElementType.Float);
        streams.EnsureStream(ParticleStreamId.RotationSpeed, StreamElementType.Float);
        streams.AliveCount = 1;
        streams.Rotations![0] = 0.0f;
        streams.RotationSpeeds![0] = 2.0f;
        streams.Ages![0] = 0.0f;
        streams.Lifetimes![0] = 1.0f;

        Diligent.Core.Random rng = new Diligent.Core.Random(1);
        ParticleUpdateContext context = Context(ref rng, 0.5f);
        RotationOverLifetimeBehavior rotation = new RotationOverLifetimeBehavior();

        // No curve: the rate applies unscaled, because this behaviour is what integrates
        // rotation at all.
        rotation.Update(streams, ref context);
        Assert.Equal(1.0f, streams.Rotations[0], 0.001f);
    }

    [Fact]
    public void SpeedOverLifetimeMeasuresAgainstTheStartVelocity()
    {
        ParticleStreamContainer streams = new ParticleStreamContainer(8);
        streams.EnsureStream(ParticleStreamId.Velocity, StreamElementType.Float3);
        streams.EnsureStream(ParticleStreamId.StartVelocity, StreamElementType.Float3);
        streams.AliveCount = 1;
        streams.Velocities![0] = new Float3(4, 0, 0);
        streams.StartVelocities![0] = new Float3(10, 0, 0);
        streams.Ages![0] = 1.0f;
        streams.Lifetimes![0] = 1.0f;

        Diligent.Core.Random rng = new Diligent.Core.Random(1);
        ParticleUpdateContext context = Context(ref rng, 0.016f);
        SpeedOverLifetimeBehavior speed = new SpeedOverLifetimeBehavior
        {
            Curve = ParticleCurveFloat.Constant(0.5f),
        };

        speed.Update(streams, ref context);

        // Half of TEN, the start speed, not half of four.
        Assert.Equal(5.0f, streams.Velocities[0].X, 0.001f);
    }

    [Fact]
    public void AnAttractorIgnoresAParticleSittingOnIt()
    {
        ParticleStreamContainer streams = new ParticleStreamContainer(8);
        streams.EnsureStream(ParticleStreamId.Velocity, StreamElementType.Float3);
        streams.AliveCount = 1;
        streams.Positions![0] = new Float3(0, 0, 0);
        streams.Velocities![0] = new Float3(0, 0, 0);

        Diligent.Core.Random rng = new Diligent.Core.Random(1);
        ParticleUpdateContext context = Context(ref rng, 0.5f);
        AttractorBehavior attractor = new AttractorBehavior
        {
            Position = new Float3(0, 0, 0),
        };

        attractor.Update(streams, ref context);

        // No direction to pull along, so nothing happens rather than a division by nothing.
        Assert.Equal(0.0f, Length(streams.Velocities[0]), 0.001f);
    }

    /// One live particle, halfway through its life, with velocity and colour allocated.
    private static ParticleStreamContainer OneMidLifeParticle()
    {
        ParticleStreamContainer streams = new ParticleStreamContainer(8);
        streams.EnsureStream(ParticleStreamId.Velocity, StreamElementType.Float3);
        streams.EnsureStream(ParticleStreamId.Color, StreamElementType.Float4);
        streams.AliveCount = 1;
        streams.Velocities![0] = new Float3(0, 0, 0);
        streams.Colors![0] = new Float4(1, 1, 1, 1);
        streams.Ages![0] = 0.5f;
        streams.Lifetimes![0] = 1.0f;
        return streams;
    }

    private static ParticleUpdateContext Context(ref Diligent.Core.Random rng, float deltaTime) =>
        new ParticleUpdateContext(ref rng)
        {
            DeltaTime = deltaTime,
        };
}
