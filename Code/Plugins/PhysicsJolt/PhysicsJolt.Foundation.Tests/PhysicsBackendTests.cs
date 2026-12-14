using System;
using Diligent.Core;
using Xunit;

using static Diligent.Physics.Tests.PhysicsFixture;

namespace Diligent.Physics.Tests;

/// Backends register by id and say what their worlds support; the first registered is active
/// until another is chosen.
[Collection("Physics")]
public sealed class PhysicsBackendTests
{
    /// A backend of its own id that runs Jolt's worlds and claims fewer features.
    private sealed class TestBackend : IPhysicsBackend
    {
        public int Made { get; private set; }

        public string Id => "test";

        public PhysicsFeatures Features => new PhysicsFeatures
        {
            JointKinds = 1u << (int)JointKind.Fixed,
            MaxHullPoints = 128,
        };

        public IPhysicsWorld? CreateWorld(PhysicsWorldSettings settings)
        {
            Made++;
            return new PhysicsWorld(settings);
        }

        public bool CookConvexHull(ReadOnlySpan<Float3> points, float tolerance,
            CookedShape outShape) => false;

        public bool CookTriangleMesh(ReadOnlySpan<Float3> positions, ReadOnlySpan<uint> indices,
            ReadOnlySpan<uint> slots, CookedShape outShape) => false;
    }

    [Fact]
    public void BackendsRegisterByIdTheFirstIsActiveUntilAnotherIsChosen()
    {
        JoltPhysics.Register();
        JoltPhysics.Register(); // idempotent
        IPhysicsBackend? jolt = PhysicsBackends.Find(JoltPhysics.BackendId);
        Assert.NotNull(jolt);
        PhysicsFeatures all = jolt.Features;
        Assert.True(all.CharacterController && all.ContinuousCollision && all.Heightfields
            && all.Planes);
        Assert.True(all.HasJoint(JointKind.Fixed) && all.HasJoint(JointKind.Distance));
        Assert.Equal(0u, all.MaxHullPoints);
        using (IPhysicsWorld? world = jolt.CreateWorld(new PhysicsWorldSettings()))
        {
            Assert.NotNull(world);
            Assert.Equal(JoltPhysics.BackendId, world.BackendId);
            Assert.True(world.CreateBody(BoxAt(1.0f)).IsValid);
        }

        PhysicsBackends.Register(new TestBackend());
        Assert.Same(jolt, PhysicsBackends.Active); // still the first
        Assert.False(PhysicsBackends.SetActive("missing"));
        Assert.True(PhysicsBackends.SetActive("test"));
        IPhysicsBackend? test = PhysicsBackends.Active;
        Assert.True((test != null) && (test.Id == "test"));
        Assert.True(test.Features.HasJoint(JointKind.Fixed));
        Assert.False(test.Features.HasJoint(JointKind.Hinge));
        Assert.False(test.Features.CharacterController);
        Assert.True(PhysicsBackends.Unregister("test"));
        Assert.Same(jolt, PhysicsBackends.Active); // the active one gone, the first left is
        Assert.False(PhysicsBackends.Unregister("test"));
    }
}
