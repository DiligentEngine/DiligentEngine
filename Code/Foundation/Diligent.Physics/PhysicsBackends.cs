using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Physics;

/// What a backend's worlds support. Anything not listed is what every backend has: bodies of the
/// three motion kinds, boxes, spheres, capsules, cooked hulls and meshes, compounds, triggers,
/// the queries and contact events.
public struct PhysicsFeatures
{
    /// CreateCharacter and the calls on a character.
    public bool CharacterController;

    /// Bit JointKind: that kind of joint.
    public uint JointKinds;

    /// BodyDesc.ContinuousCollision.
    public bool ContinuousCollision;

    /// ShapeKind.Heightfield.
    public bool Heightfields;

    /// ShapeKind.Plane.
    public bool Planes;

    /// A convex hull's most corners; nought is no limit.
    public uint MaxHullPoints;

    /// A mesh's most material slots; nought is no limit.
    public uint MaxMaterialSlots;

    public PhysicsFeatures()
    {
    }

    public readonly bool HasJoint(JointKind kind) => ((JointKinds >> (int)kind) & 1) != 0;

    /// Every joint kind's bit.
    public static uint AllJoints => (1u << ((int)JointKind.Distance + 1)) - 1;
}

/// A physics backend: a library that runs worlds (Jolt, Box3D). It says what it supports and
/// makes worlds. The engine asks a backend's features, never its id, before it relies on
/// something only some backends have.
public interface IPhysicsBackend
{
    /// Its id ("jolt", "box3d"): what its worlds' BackendId and its cooked caches name.
    string Id { get; }

    PhysicsFeatures Features { get; }

    /// A new world, the caller's (disposed by it); null when it cannot make one.
    IPhysicsWorld? CreateWorld(PhysicsWorldSettings settings);

    // Cooking: the collision cook asks the project's backend, and its id is in the cook key.

    /// A convex hull of `points`, within this backend's limits: the hull's corners and faces as
    /// the geometry, and the backend's own prepared form as the cache. `tolerance` trades corners
    /// for fidelity (a point may sit this far outside; larger is simpler). False on degenerate
    /// input (fewer than four points, or four in one plane).
    bool CookConvexHull(ReadOnlySpan<Float3> points, float tolerance, CookedShape outShape);

    /// A static triangle mesh: its triangles with area (a material slot each, `slots` empty: all
    /// nought) as the geometry, and the backend's prepared form as the cache. False on empty or
    /// malformed input, or when no triangle has area.
    bool CookTriangleMesh(ReadOnlySpan<Float3> positions, ReadOnlySpan<uint> indices,
        ReadOnlySpan<uint> slots, CookedShape outShape);
}

/// The backends registered; a scene's world comes from the active one.
///
/// The Beef deleted a backend it dropped; here a dropped backend is simply let go, since a
/// backend holds nothing a collector cannot take back.
public static class PhysicsBackends
{
    /// In the order registered.
    private static readonly List<IPhysicsBackend> s_backends = [];
    private static string s_active = "";

    /// Adds `backend`, replacing one with its id. The first registered is active until another
    /// is chosen.
    public static void Register(IPhysicsBackend? backend)
    {
        if (backend == null)
        {
            return;
        }

        for (int i = 0; i < s_backends.Count; i++)
        {
            if (s_backends[i].Id == backend.Id)
            {
                s_backends[i] = backend;
                return;
            }
        }

        s_backends.Add(backend);
        if (s_active.Length == 0)
        {
            s_active = backend.Id;
        }
    }

    /// Removes the backend `id`; false when there is none. When it was active, the first left
    /// becomes active.
    public static bool Unregister(string id)
    {
        for (int i = 0; i < s_backends.Count; i++)
        {
            if (s_backends[i].Id == id)
            {
                bool wasActive = s_active == id;
                s_backends.RemoveAt(i);
                if (wasActive)
                {
                    s_active = (s_backends.Count > 0) ? s_backends[0].Id : "";
                }

                return true;
            }
        }

        return false;
    }

    /// The backend `id`, or null.
    public static IPhysicsBackend? Find(string id)
    {
        foreach (IPhysicsBackend backend in s_backends)
        {
            if (backend.Id == id)
            {
                return backend;
            }
        }

        return null;
    }

    /// Makes `id` the backend new worlds come from; false (nothing changes) when it is not
    /// registered.
    public static bool SetActive(string id)
    {
        if (Find(id) == null)
        {
            return false;
        }

        s_active = id;
        return true;
    }

    /// The backend new worlds come from, or null when none is registered.
    public static IPhysicsBackend? Active => Find(s_active);
}

/// The Jolt backend: PhysicsWorld's worlds, every feature.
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
