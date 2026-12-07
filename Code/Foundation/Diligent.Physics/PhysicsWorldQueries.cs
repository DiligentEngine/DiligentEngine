using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using JoltC;

using static Diligent.Core.Math;
using static JoltC.JoltCNative;

namespace Diligent.Physics;

/// Rays, points, overlaps and sweeps, and the process wide callbacks they are driven by.
public sealed unsafe partial class PhysicsWorld
{
    // ==================== queries ====================

    /// The query side layer filter: a body is considered when its GROUP's bit is in the mask.
    ///
    /// The mask rides in the user word rather than in an object, because the backend's filter
    /// procedures are process wide and only the user word is per filter.
    /// A body filter's user word: pass solid bodies only, a trigger (a sensor) not being a surface.
    private const nint SolidBodiesOnly = 1;

    /// Triggers only: what a character stands inside.
    private const nint SensorsOnly = 2;

    /// A character's sweep: what a dynamic body meets, less characters' inner bodies (other
    /// characters are met through the character-vs-character check, which sees where they are now).
    private const nint NoCharacters = 3;

    /// The modes above are small words; anything past them is a QueryBodies a ray or sweep passes.
    private const nint LastMode = 3;

    /// A ray or sweep's bodies: triggers unless skipped, never the ignored user word's body or a
    /// body the query starts inside.
    private sealed class QueryBodies
    {
        public bool SkipTriggers;
        public bool HasIgnore;
        public ulong IgnoreUserData;
        public List<uint> StartsInside { get; } = [];
    }

    /// What a ray's closest hit is collected into, as a sweep's is.
    private sealed class RayCollected
    {
        public JPH_RayCastResult Hit;
        public bool Found;
    }

    /// What a sweep's closest hit is collected into. The backend hands one result at a time
    /// through a plain function, so the destination has to travel as the user word.
    ///
    /// The Beef pointed these at stack locals; a managed object cannot hold an interior pointer
    /// into a frame that may move, so the result is held BY VALUE here and read back off the
    /// object after the query.
    private sealed class ShapeCastCollected
    {
        public JPH_ShapeCastResult Hit;
        public bool Found;
    }

    /// A user word for a filter object.
    ///
    /// The dispatch below tells a mode from an object by its SIZE, which is the Beef's own scheme.
    /// A GCHandle is an address in the runtime's handle table and never one of the three small
    /// words, but that is the runtime's business rather than a documented promise, so it is
    /// checked here: a handle that ever came back small would otherwise be read as a mode and
    /// quietly pass every body.
    private static void* UserWord(GCHandle handle)
    {
        nint value = GCHandle.ToIntPtr(handle);
        if (value <= LastMode)
        {
            throw new InvalidOperationException(
                "a GCHandle collided with a filter mode word; the dispatch in PhysicsWorld's "
                + "body filter assumes handles are larger than " + LastMode);
        }

        return (void*)value;
    }

    private static T Target<T>(void* user)
        where T : class
        => (T)GCHandle.FromIntPtr((nint)user).Target!;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte BodyKindShouldCollide(void* user, uint body)
    {
        if ((nint)user <= LastMode)
        {
            return 1;
        }

        QueryBodies query = Target<QueryBodies>(user);
        return (byte)(query.StartsInside.Contains(body) ? 0 : 1);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte BodyKindShouldCollideLocked(void* user, JPH_Body* body)
    {
        switch ((nint)user)
        {
            case SolidBodiesOnly:
                return (byte)((JPH_Body_IsSensor(body) == 0) ? 1 : 0);

            case SensorsOnly:
                return (byte)((JPH_Body_IsSensor(body) != 0) ? 1 : 0);

            case NoCharacters:
                return (byte)((PhysicsLayers.Semantic(JPH_Body_GetObjectLayer(body))
                    != PhysicsLayers.Character) ? 1 : 0);

            default:
                if ((nint)user <= LastMode)
                {
                    return 1;
                }

                QueryBodies query = Target<QueryBodies>(user);
                if (query.SkipTriggers && (JPH_Body_IsSensor(body) != 0))
                {
                    return 0;
                }

                return (byte)((!query.HasIgnore
                    || (JPH_Body_GetUserData(body) != query.IgnoreUserData)) ? 1 : 0);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte GroupMaskShouldCollide(void* user, uint layer)
    {
        uint mask = (uint)(nint)user;
        return (byte)(((mask & (1u << (int)PhysicsLayers.Group(layer))) != 0) ? 1 : 0);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void CollectPoint(void* user, JPH_CollidePointResult* result)
    {
        List<BodyId> bodies = Target<List<BodyId>>(user);
        bodies.Add(new BodyId(result->bodyID));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void CollectOverlap(void* user, JPH_CollideShapeResult* result)
    {
        List<BodyId> bodies = Target<List<BodyId>>(user);
        BodyId id = new BodyId(result->bodyID2);
        foreach (BodyId existing in bodies)
        {
            if (existing == id)
            {
                return;
            }
        }

        bodies.Add(id);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void CollectRay(void* user, JPH_RayCastResult* result)
    {
        RayCollected collected = Target<RayCollected>(user);
        collected.Hit = *result;
        collected.Found = true;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void CollectCast(void* user, JPH_ShapeCastResult* result)
    {
        ShapeCastCollected collected = Target<ShapeCastCollected>(user);
        collected.Hit = *result;
        collected.Found = true;
    }

    /// The procedures are PROCESS WIDE, one table for every filter and listener of a kind, so they
    /// are installed once and dispatch on the user word.
    ///
    /// The tables themselves are UNMANAGED because the backend keeps the pointer it is handed
    /// rather than copying what it points at: the Beef made them static fields, and a static field
    /// of a struct type in C# has no address that is stable for the process, so they are allocated
    /// once off the unmanaged heap and never freed.
    ///
    /// PROCESS WIDE also means exclusive: another module installing its own procedures for either
    /// of these would REPLACE ours for every world in the process, not add to them. Anything else
    /// needing a query side layer filter goes through this one and dispatches on the user word.
    private static readonly object CallbackLock = new object();

    private static bool s_callbacksInstalled;

    private static void InstallCallbacks()
    {
        lock (CallbackLock)
        {
            if (s_callbacksInstalled)
            {
                return;
            }

            s_callbacksInstalled = true;

            JPH_ObjectLayerFilter_Procs* layerProcs =
                (JPH_ObjectLayerFilter_Procs*)NativeMemory.AllocZeroed(
                    (nuint)sizeof(JPH_ObjectLayerFilter_Procs));
            layerProcs->ShouldCollide = &GroupMaskShouldCollide;
            JPH_ObjectLayerFilter_SetProcs(layerProcs);

            JPH_BodyFilter_Procs* bodyProcs = (JPH_BodyFilter_Procs*)NativeMemory.AllocZeroed(
                (nuint)sizeof(JPH_BodyFilter_Procs));
            bodyProcs->ShouldCollide = &BodyKindShouldCollide;
            bodyProcs->ShouldCollideLocked = &BodyKindShouldCollideLocked;
            JPH_BodyFilter_SetProcs(bodyProcs);

            JPH_ContactListener_Procs* contactProcs =
                (JPH_ContactListener_Procs*)NativeMemory.AllocZeroed(
                    (nuint)sizeof(JPH_ContactListener_Procs));
            contactProcs->OnContactValidate = null;
            contactProcs->OnContactAdded = &OnContactAdded;
            contactProcs->OnContactPersisted = null;
            contactProcs->OnContactRemoved = &OnContactRemoved;
            JPH_ContactListener_SetProcs(contactProcs);
        }
    }

    /// Builds the transient convex volume a sweep or an overlap is done with. THE CALLER OWNS what
    /// comes back, and false means there is nothing to own.
    ///
    /// A cooked, plane or heightfield kind is not a query shape and answers false, so the query
    /// no-ops rather than asserting. The dimensions come straight off a script surface, so a non
    /// positive one is refused HERE instead of feeding the broad phase a NaN.
    ///
    /// The Beef ran the query inside a closure over the shape. A C# lambda cannot close over a
    /// pointer, so this hands the shape back and the callers bracket it themselves; the validation
    /// stays in the one place, which is what the helper was for.
    private static bool TryBuildQueryShape(QueryShape query, out JPH_Shape* shape)
    {
        shape = null;
        switch (query.Kind)
        {
            case ShapeKind.Box:
            {
                float minExtent = Min(query.HalfExtents.X,
                    Min(query.HalfExtents.Y, query.HalfExtents.Z));
                if (!(minExtent > 0.0f))
                {
                    return false;
                }

                // The backend asserts the half extent is at least the convex radius, so a thin box
                // gets a smaller radius rather than a failed assertion.
                JPH_Vec3 halfExtents = ToJolt(query.HalfExtents);
                shape = (JPH_Shape*)JPH_BoxShape_Create(&halfExtents,
                    Min(JoltCConstants.JPH_DEFAULT_CONVEX_RADIUS, minExtent * 0.5f));
                break;
            }

            case ShapeKind.Sphere:
                if (!(query.Radius > 0.0f))
                {
                    return false;
                }

                shape = (JPH_Shape*)JPH_SphereShape_Create(query.Radius);
                break;

            case ShapeKind.Capsule:
                if (!(query.Radius > 0.0f) || !(query.HalfHeight > 0.0f))
                {
                    return false;
                }

                shape = (JPH_Shape*)JPH_CapsuleShape_Create(query.HalfHeight, query.Radius);
                break;

            default:
                return false;
        }

        return shape is not null;
    }

    /// The closest body along the ray. The mask's bit g considers bodies in group g. Triggers are
    /// hit unless `skipTriggers`: a probe for ground wants solid surfaces only. A ray that starts
    /// inside a body passes out of it without a hit (a character's own probe from within its
    /// capsule), and bodies whose user word is `ignoreUserData` are passed over.
    public bool RayCast(Float3 from, Float3 direction, float maxDistance, out RayHit outHit,
        uint groupMask = 0xFFFFFFFF, bool skipTriggers = false, ulong? ignoreUserData = null)
    {
        outHit = new RayHit();

        JPH_Vec3 origin = ToJolt(from);

        // The backend takes the ray's direction UNNORMALISED and reports the hit as a fraction
        // along it, so the distance rides in its length.
        JPH_Vec3 ray = ToJolt(direction * maxDistance);

        JPH_ObjectLayerFilter* filter = JPH_ObjectLayerFilter_Create((void*)(nint)groupMask);
        QueryBodies query = new QueryBodies
        {
            SkipTriggers = skipTriggers,
            HasIgnore = ignoreUserData.HasValue,
            IgnoreUserData = ignoreUserData.GetValueOrDefault(),
        };
        RayCollected collected = new RayCollected();
        GCHandle queryHandle = GCHandle.Alloc(query);
        GCHandle collectedHandle = GCHandle.Alloc(collected);
        JPH_BodyFilter* bodies = JPH_BodyFilter_Create(UserWord(queryHandle));
        try
        {
            // Convex shapes hollow and back faces ignored: a ray from inside a body leaves it
            // unseen, and hits from outside are as before.
            JPH_RayCastSettings settings = default;
            settings.backFaceModeTriangles = JPH_BackFaceMode.JPH_BackFaceMode_IgnoreBackFaces;
            settings.backFaceModeConvex = JPH_BackFaceMode.JPH_BackFaceMode_IgnoreBackFaces;
            settings.treatConvexAsSolid = 0;

            _ = JPH_NarrowPhaseQuery_CastRay3(JPH_PhysicsSystem_GetNarrowPhaseQuery(m_system),
                &origin, &ray, &settings, JPH_CollisionCollectorType.JPH_CollisionCollectorType_ClosestHit,
                &CollectRay, UserWord(collectedHandle), null, filter, bodies, null);
        }
        finally
        {
            JPH_BodyFilter_Destroy(bodies);
            JPH_ObjectLayerFilter_Destroy(filter);
            collectedHandle.Free();
            queryHandle.Free();
        }

        if (!collected.Found)
        {
            return false;
        }

        JPH_RayCastResult hit = collected.Hit;
        outHit.Body = new BodyId(hit.bodyID);
        outHit.Fraction = hit.fraction;
        outHit.Position = from + (direction * (maxDistance * hit.fraction));
        outHit.UserData = UserData(outHit.Body);

        JPH_BodyLockInterface* locks = JPH_PhysicsSystem_GetBodyLockInterface(m_system);
        JPH_BodyLockRead bodyLock = default;
        JPH_BodyLockInterface_LockRead(locks, hit.bodyID, &bodyLock);
        try
        {
            if (bodyLock.body is not null)
            {
                JPH_Vec3 point = ToJolt(outHit.Position);
                JPH_Vec3 normal = default;
                JPH_Body_GetWorldSpaceSurfaceNormal(bodyLock.body, hit.subShapeID2, &point,
                    &normal);
                outHit.Normal = FromJolt(normal);

                // The material slot the cooker stored, which only a triangle mesh carries. The
                // leaf is what holds it: a compound's sub shape id has to be walked down first.
                //
                // Read off the body ALREADY LOCKED above, never through the body interface: that
                // would take a second shared lock on the same body, which is undefined on a shared
                // mutex and deadlocks outright if a writer is waiting between the two.
                JPH_Shape* shape = JPH_Body_GetShape(bodyLock.body);
                if (shape is not null)
                {
                    uint remainder = 0;
                    JPH_Shape* leaf = JPH_Shape_GetLeafShape(shape, hit.subShapeID2, &remainder);
                    if ((leaf is not null)
                        && (JPH_Shape_GetSubType(leaf) == JPH_ShapeSubType.JPH_ShapeSubType_Mesh))
                    {
                        outHit.Surface = JPH_MeshShape_GetTriangleUserData((JPH_MeshShape*)leaf,
                            remainder);
                    }
                }
            }
        }
        finally
        {
            JPH_BodyLockInterface_UnlockRead(locks, &bodyLock);
        }

        return true;
    }

    /// The bodies whose shapes contain the point, triggers included. FILLED rather than appended,
    /// so a reused list never mixes two queries' results.
    public void QueryPoint(Float3 point, List<BodyId> outBodies, uint groupMask = 0xFFFFFFFF)
    {
        ArgumentNullException.ThrowIfNull(outBodies);

        outBodies.Clear();

        JPH_Vec3 position = ToJolt(point);
        JPH_ObjectLayerFilter* filter = JPH_ObjectLayerFilter_Create((void*)(nint)groupMask);
        GCHandle handle = GCHandle.Alloc(outBodies);
        try
        {
            _ = JPH_NarrowPhaseQuery_CollidePoint2(JPH_PhysicsSystem_GetNarrowPhaseQuery(m_system),
                &position, JPH_CollisionCollectorType.JPH_CollisionCollectorType_AllHit,
                &CollectPoint, UserWord(handle), null, filter, null, null);
        }
        finally
        {
            handle.Free();
            JPH_ObjectLayerFilter_Destroy(filter);
        }
    }

    /// The bodies overlapping the shape where it is placed, triggers included.
    ///
    /// Each body appears ONCE: a compound reports a hit per sub shape, and a caller counting bodies
    /// would count one body several times. FILLED rather than appended.
    public void ShapeOverlap(QueryShape shape, Float3 position, Quaternion rotation,
        List<BodyId> outBodies, uint groupMask = 0xFFFFFFFF)
    {
        ArgumentNullException.ThrowIfNull(outBodies);

        outBodies.Clear();

        if (!TryBuildQueryShape(shape, out JPH_Shape* volume))
        {
            return;
        }

        JPH_ObjectLayerFilter* filter = JPH_ObjectLayerFilter_Create((void*)(nint)groupMask);
        GCHandle handle = GCHandle.Alloc(outBodies);
        try
        {
            JPH_Quat rotationValue = ToJolt(rotation);
            JPH_Vec3 positionValue = ToJolt(position);
            JPH_Mat4 transform = default;
            JPH_Mat4_RotationTranslation(&transform, &rotationValue, &positionValue);

            JPH_CollideShapeSettings settings = default;
            JPH_CollideShapeSettings_Init(&settings);
            JPH_Vec3 scale = new JPH_Vec3 { x = 1.0f, y = 1.0f, z = 1.0f };
            JPH_Vec3 baseOffset = default;

            _ = JPH_NarrowPhaseQuery_CollideShape2(JPH_PhysicsSystem_GetNarrowPhaseQuery(m_system),
                volume, &scale, &transform, &settings, &baseOffset,
                JPH_CollisionCollectorType.JPH_CollisionCollectorType_AllHit, &CollectOverlap,
                UserWord(handle), null, filter, null, null);
        }
        finally
        {
            handle.Free();
            JPH_ObjectLayerFilter_Destroy(filter);
            JPH_Shape_Destroy(volume);
        }
    }

    /// Sweeps the shape from a placement along a direction and reports the CLOSEST hit, which is a
    /// ray cast with a volume. The fraction is the sweep's. Like a ray, it passes out of the bodies
    /// it starts in, and over `ignoreUserData`'s.
    public bool ShapeCast(QueryShape shape, Float3 from, Quaternion rotation, Float3 direction,
        float maxDistance, out RayHit outHit, uint groupMask = 0xFFFFFFFF,
        ulong? ignoreUserData = null)
    {
        outHit = new RayHit();

        if (!TryBuildQueryShape(shape, out JPH_Shape* volume))
        {
            return false;
        }

        JPH_ObjectLayerFilter* filter = JPH_ObjectLayerFilter_Create((void*)(nint)groupMask);
        try
        {
            JPH_Quat rotationValue = ToJolt(rotation);
            JPH_Vec3 fromValue = ToJolt(from);
            JPH_Mat4 transform = default;
            JPH_Mat4_RotationTranslation(&transform, &rotationValue, &fromValue);
            JPH_Vec3 sweep = ToJolt(direction * maxDistance);
            JPH_Vec3 baseOffset = default;

            // The bodies the shape overlaps where it starts are passed over, as a ray leaves the
            // body it starts in.
            List<BodyId> starting = [];
            GCHandle startingHandle = GCHandle.Alloc(starting);
            try
            {
                JPH_CollideShapeSettings overlapSettings = default;
                JPH_CollideShapeSettings_Init(&overlapSettings);
                JPH_Vec3 scale = new JPH_Vec3 { x = 1.0f, y = 1.0f, z = 1.0f };
                _ = JPH_NarrowPhaseQuery_CollideShape2(
                    JPH_PhysicsSystem_GetNarrowPhaseQuery(m_system), volume, &scale, &transform,
                    &overlapSettings, &baseOffset,
                    JPH_CollisionCollectorType.JPH_CollisionCollectorType_AllHit, &CollectOverlap,
                    UserWord(startingHandle), null, filter, null, null);
            }
            finally
            {
                startingHandle.Free();
            }

            QueryBodies query = new QueryBodies
            {
                HasIgnore = ignoreUserData.HasValue,
                IgnoreUserData = ignoreUserData.GetValueOrDefault(),
            };
            foreach (BodyId body in starting)
            {
                query.StartsInside.Add(body.Value);
            }

            ShapeCastCollected collected = new ShapeCastCollected();
            GCHandle queryHandle = GCHandle.Alloc(query);
            GCHandle collectedHandle = GCHandle.Alloc(collected);
            JPH_BodyFilter* bodies = JPH_BodyFilter_Create(UserWord(queryHandle));
            try
            {
                JPH_ShapeCastSettings settings = default;
                JPH_ShapeCastSettings_Init(&settings);

                _ = JPH_NarrowPhaseQuery_CastShape2(
                    JPH_PhysicsSystem_GetNarrowPhaseQuery(m_system), volume, &transform, &sweep,
                    &settings, &baseOffset,
                    JPH_CollisionCollectorType.JPH_CollisionCollectorType_ClosestHit, &CollectCast,
                    UserWord(collectedHandle), null, filter, bodies, null);
            }
            finally
            {
                JPH_BodyFilter_Destroy(bodies);
                collectedHandle.Free();
                queryHandle.Free();
            }

            if (!collected.Found)
            {
                return false;
            }

            JPH_ShapeCastResult closest = collected.Hit;
            outHit.Body = new BodyId(closest.bodyID2);
            outHit.Fraction = closest.fraction;
            outHit.Position = FromJolt(closest.contactPointOn2);

            // The penetration axis points from the query shape INTO the body it hit, so the
            // outward surface normal is its negation. A touch with no penetration has no axis to
            // negate.
            Float3 axis = FromJolt(closest.penetrationAxis);
            outHit.Normal = (LengthSquared(axis) > 1.0e-12f)
                ? -Normalized(axis)
                : new Float3(0, 0, 0);
            outHit.UserData = UserData(outHit.Body);
            return true;
        }
        finally
        {
            JPH_ObjectLayerFilter_Destroy(filter);
            JPH_Shape_Destroy(volume);
        }
    }
}
