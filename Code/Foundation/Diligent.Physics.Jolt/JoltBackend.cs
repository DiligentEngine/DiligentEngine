using System;
using Diligent.Core;

namespace Diligent.Physics;

/// The Jolt backend: PhysicsWorld's worlds, every feature, Jolt's cook.
public sealed class JoltPhysicsBackend : IPhysicsBackend
{
    public string Id => JoltPhysics.BackendId;

    public PhysicsFeatures Features => new PhysicsFeatures
    {
        CharacterController = true,
        JointKinds = PhysicsFeatures.AllJoints,
        ContinuousCollision = true,
        Heightfields = true,
        Planes = true,
    };

    public IPhysicsWorld? CreateWorld(PhysicsWorldSettings settings) => new PhysicsWorld(settings);

    public bool CookConvexHull(ReadOnlySpan<Float3> points, float tolerance,
        CookedShape outShape) =>
        ShapeCooking.CookConvexHull(points, outShape, tolerance);

    public bool CookTriangleMesh(ReadOnlySpan<Float3> positions, ReadOnlySpan<uint> indices,
        ReadOnlySpan<uint> slots, CookedShape outShape) =>
        ShapeCooking.CookTriangleMesh(positions, indices, slots, outShape);
}

public static class JoltPhysics
{
    /// The Jolt backend's id, as its worlds and the caches its cook makes name it.
    public const string BackendId = "jolt";

    /// Registers the Jolt backend (idempotent).
    public static void Register()
    {
        if (PhysicsBackends.Find(BackendId) == null)
        {
            PhysicsBackends.Register(new JoltPhysicsBackend());
        }
    }

    /// Takes it out again.
    public static void Unregister() => PhysicsBackends.Unregister(BackendId);
}
