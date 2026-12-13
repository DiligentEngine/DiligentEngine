using Diligent.Core;
using Xunit;

namespace Particles.Tests;

/// The analytic collision behaviour: planes, spheres and boxes.
public class ParticleCollisionTests
{
    [Fact]
    public void AParticleBouncesOffTheGroundPlane()
    {
        ParticleSystem system = new ParticleSystem(10);
        CollisionBehavior collision = BuildOneParticle(system);
        collision.Planes[0] = new CollisionPlane(new Float3(0, 1, 0), 0.0f);
        collision.Bounce = 0.5f;
        collision.Friction = 0.0f;

        system.Update(0.016f);
        Assert.Equal(1, system.AliveCount);

        // Driven below the plane and heading further down.
        system.Streams.Positions![0] = new Float3(0, -1, 0);
        system.Streams.Velocities![0] = new Float3(0, -2, 0);
        system.Update(0.016f);

        // Reflected and halved by the restitution.
        Assert.Equal(1.0f, system.Streams.Velocities[0].Y, 0.001f);
        Assert.True(system.Streams.Positions[0].Y >= -0.001f);
    }

    [Fact]
    public void AParticleAlreadyLeavingIsNotPulledBack()
    {
        ParticleSystem system = new ParticleSystem(10);
        CollisionBehavior collision = BuildOneParticle(system);
        collision.Planes[0] = new CollisionPlane(new Float3(0, 1, 0), 0.0f);
        collision.Bounce = 1.0f;
        collision.Friction = 0.0f;

        system.Update(0.016f);
        system.Streams.Positions![0] = new Float3(0, -1, 0);

        // Penetrating, but already on its way out.
        system.Streams.Velocities![0] = new Float3(0, 3, 0);
        system.Update(0.016f);

        // Pushed to the surface, but the velocity is left alone: reflecting it here is what
        // makes a resting particle jitter.
        Assert.True(system.Streams.Velocities[0].Y > 0.0f);
    }

    [Fact]
    public void SphereAndBoxObstaclesPushOutAndReflect()
    {
        ParticleSystem system = new ParticleSystem(10);
        CollisionBehavior collision = BuildOneParticle(system, 2);
        collision.PlaneCount = 0;
        collision.Spheres[0] = new CollisionSphere(new Float3(0, 0, 0), 1.0f);
        collision.SphereCount = 1;
        collision.Boxes[0] = new CollisionBox(new Float3(5, 0, 0), new Float3(1, 1, 1));
        collision.BoxCount = 1;
        collision.Bounce = 1.0f;
        collision.Friction = 0.0f;

        system.Update(0.016f);
        Assert.Equal(2, system.AliveCount);

        // Inside the sphere, heading toward its centre.
        system.Streams.Positions![0] = new Float3(0.5f, 0, 0);
        system.Streams.Velocities![0] = new Float3(-1, 0, 0);

        // Just inside the box's top face, falling.
        system.Streams.Positions[1] = new Float3(5.0f, 0.5f, 0);
        system.Streams.Velocities[1] = new Float3(0, -1, 0);
        system.Update(0.016f);

        Assert.True(system.Streams.Positions[0].X >= 0.99f);
        Assert.Equal(1.0f, system.Streams.Velocities[0].X, 0.001f);
        Assert.True(system.Streams.Positions[1].Y >= 0.99f);
        Assert.Equal(1.0f, system.Streams.Velocities[1].Y, 0.001f);
    }

    [Fact]
    public void LifetimeLossAgesAParticleTowardDeath()
    {
        ParticleSystem system = new ParticleSystem(10);
        CollisionBehavior collision = BuildOneParticle(system);
        collision.Planes[0] = new CollisionPlane(new Float3(0, 1, 0), 0.0f);
        collision.LifetimeLoss = 0.5f;

        system.Update(0.016f);
        system.Streams.Positions![0] = new Float3(0, -1, 0);
        system.Streams.Velocities![0] = new Float3(0, -2, 0);
        float before = system.Streams.Ages![0];
        system.Update(0.016f);

        // Half of what was LEFT, so the loss is a fraction of the remaining life rather than
        // of the whole.
        Assert.True(system.Streams.Ages[0] > before + 4.0f);
    }

    /// One system holding a single particle with a ten second life, plus a collision
    /// behaviour the caller configures.
    private static CollisionBehavior BuildOneParticle(ParticleSystem system, int count = 1)
    {
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(10.0f, 10.0f);
        CollisionBehavior collision = system.AddBehavior<CollisionBehavior>();
        system.Emitter.Mode = EmissionMode.Burst;
        system.Emitter.BurstCount = count;
        system.Emitter.BurstInterval = 0.0f;
        return collision;
    }
}
