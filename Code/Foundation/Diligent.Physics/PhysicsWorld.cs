using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using JoltC;

using static Diligent.Core.Math;
using static JoltC.JoltCNative;

namespace Diligent.Physics;

/// The Jolt world: the `jolt` backend's IPhysicsWorld (see IPhysicsWorld for each call). None of
/// Jolt's types appear in this surface: a body is a handle, and the shapes, queries and events all
/// speak our own vocabulary. The per body user word carries the scene entity's reverse map.
///
/// ONE WORLD PER SCENE, stepped from the fixed update lane.
///
/// DISPOSABLE where the Beef had a destructor: the backend's objects are unmanaged, and a
/// finalizer is the wrong thread to free them from.
public sealed unsafe partial class PhysicsWorld : IPhysicsWorld
{
    public string BackendId => JoltPhysics.BackendId;

    private readonly PhysicsWorldSettings m_settings = new PhysicsWorldSettings();

    /// The lock the Beef spelled as a Monitor. The contacts buffered during a step: the backend's
    /// WORKER THREADS append to them, so everything that touches them holds this; the fixed step
    /// driver drains it after.
    private readonly object m_contactLock = new object();

    private readonly List<ContactEvent> m_contacts = [];

    /// Each touching body pair's contact, by PairKey; under the contact lock.
    private readonly Dictionary<ulong, ContactPair> m_contactPairs = [];

    /// Pairs whose last sub-shape contact went this step, settled after it.
    private readonly List<ulong> m_endedPairs = [];

    /// Pairs kept through their bodies' sleep.
    private readonly List<ulong> m_asleepPairs = [];

    private readonly HandlePool<JointTag, JointSlot> m_joints = new();

    /// The shapes it prepared for bodies to share (CreateShape), a reference each.
    private readonly HandlePool<ShapeTag, ShapeSlot> m_shapes = new();
    private int m_shapeCount;

    private readonly HandlePool<CharacterTag, CharacterSlot> m_characters = new();

    /// This world as a pointer the backend can hand back to a static callback. A GCHandle where
    /// the Beef took a raw object pointer: the callbacks are unmanaged entry points and so cannot
    /// be instance methods, and the world has to travel as the user word.
    private GCHandle m_self;

    private JPH_BroadPhaseLayerInterface* m_broadPhaseLayers;
    private JPH_ObjectLayerPairFilter* m_pairFilter;
    private JPH_ObjectVsBroadPhaseLayerFilter* m_objectVsBroadPhase;
    private readonly JPH_PhysicsSystem* m_system;

    /// Shared by every world (PhysicsJobPool).
    private readonly JPH_JobSystem* m_jobSystem;

    /// Characters block each other: each is checked against the rest as it moves.
    private readonly JPH_CharacterVsCharacterCollision* m_characterCollision;

    private readonly JPH_ContactListener* m_contactListener;

    /// Budgets met, each said once: a body past MaxBodies, and the step's own caches.
    private bool m_saidBodyLimit;

    private JPH_PhysicsUpdateError m_saidUpdateErrors =
        JPH_PhysicsUpdateError.JPH_PhysicsUpdateError_None;

    private bool m_disposed;

    // ==================== bring up ====================

    public PhysicsWorld(PhysicsWorldSettings? settings = null)
    {
        // Its OWN copy, so the caller may keep, change or free what it passed.
        if (settings is not null)
        {
            m_settings.CopyFrom(settings);
        }

        JoltRuntime.Acquire();
        InstallCallbacks();
        m_characterCollision = JPH_CharacterVsCharacterCollision_CreateSimple();

        BuildLayerTables();

        JPH_PhysicsSystemSettings systemSettings = new JPH_PhysicsSystemSettings
        {
            maxBodies = m_settings.MaxBodies,
            numBodyMutexes = 0,
            maxBodyPairs = m_settings.MaxBodyPairs,
            maxContactConstraints = m_settings.MaxContactConstraints,
            broadPhaseLayerInterface = m_broadPhaseLayers,
            objectLayerPairFilter = m_pairFilter,
            objectVsBroadPhaseLayerFilter = m_objectVsBroadPhase,
        };
        m_system = JPH_PhysicsSystem_Create(&systemSettings);

        m_jobSystem = PhysicsJobPool.Acquire();

        JPH_Vec3 gravity = ToJolt(m_settings.Gravity);
        JPH_PhysicsSystem_SetGravity(m_system, &gravity);

        m_self = GCHandle.Alloc(this);
        m_contactListener = JPH_ContactListener_Create((void*)GCHandle.ToIntPtr(m_self));
        JPH_PhysicsSystem_SetContactListener(m_system, m_contactListener);
    }

    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;

        m_joints.ForEach((id, slot) =>
        {
            JPH_PhysicsSystem_RemoveConstraint(m_system, slot.Joint);
            JPH_Constraint_Destroy(slot.Joint);
        });
        m_characters.ForEach((id, slot) => DestroyCharacterSlot(slot));
        m_shapes.ForEach((id, slot) => JPH_Shape_Destroy(slot.Shape));
        if (m_characterCollision is not null)
        {
            JPH_CharacterVsCharacterCollision_Destroy(m_characterCollision);
        }

        if (m_system is not null)
        {
            JPH_PhysicsSystem_SetContactListener(m_system, null);
            JPH_PhysicsSystem_Destroy(m_system);
        }

        if (m_contactListener is not null)
        {
            JPH_ContactListener_Destroy(m_contactListener);
        }

        if (m_jobSystem is not null)
        {
            PhysicsJobPool.Release();
        }

        // Freed only after the listener is gone, so no worker thread can still reach the world
        // through it.
        if (m_self.IsAllocated)
        {
            m_self.Free();
        }

        // The Beef's pools freed their pages in a destructor; here Dispose is what hands back the
        // pool id, of which there are only 255 per handle type.
        m_joints.Dispose();
        m_shapes.Dispose();
        m_characters.Dispose();

        JoltRuntime.Release();
    }

    /// A joint's slot.
    ///
    /// The two body ids ride the slot so a teardown can wake the SURVIVING bodies by id: the
    /// constraint's own body pointers dangle when a connected body was destroyed first.
    private struct JointSlot
    {
        public JPH_Constraint* Joint;
        public uint BodyA;

        /// Invalid is an attachment to the world.
        public uint BodyB;
    }

    /// A shared shape's slot: a struct around the pointer, since a pointer cannot be a type
    /// argument.
    private struct ShapeSlot
    {
        public JPH_Shape* Shape;
    }

    private struct CharacterSlot
    {
        public JPH_CharacterVirtual* Character;

        /// Authored per character, so they ride the slot rather than being the world's.
        public float StepUp;
        public float StepDown;

        /// The triggers it stood inside after its last sweep, owned by the slot: a character is a
        /// swept capsule, not a body in the solver, so the contact listener never sees it enter
        /// one; UpdateCharacter compares these and raises TriggerEnter and TriggerExit itself.
        public List<BodyId> Sensors;
    }

    /// The layer tables the broad phase and the pair filter are driven by.
    ///
    /// The backend takes these as TABLES rather than as functions, so the rules are evaluated once
    /// here for every pair instead of once per query. That is why the encoding is dense, and it is
    /// also why the group matrix is read at construction: a world's matrix is fixed for its life.
    private void BuildLayerTables()
    {
        m_broadPhaseLayers = JPH_BroadPhaseLayerInterfaceTable_Create(PhysicsLayers.Count,
            PhysicsLayers.BroadPhaseCount);
        for (uint layer = 0; layer < PhysicsLayers.Count; layer++)
        {
            // Only the statics sit in the static half, which is what keeps the broad phase from
            // re-walking immovable geometry every step.
            uint broadPhase = (PhysicsLayers.Semantic(layer) == PhysicsLayer.Static)
                ? PhysicsLayers.BroadPhaseStatic
                : PhysicsLayers.BroadPhaseMoving;
            JPH_BroadPhaseLayerInterfaceTable_MapObjectToBroadPhaseLayer(m_broadPhaseLayers,
                layer, (byte)broadPhase);
        }

        m_pairFilter = JPH_ObjectLayerPairFilterTable_Create(PhysicsLayers.Count);
        for (uint a = 0; a < PhysicsLayers.Count; a++)
        {
            for (uint b = a; b < PhysicsLayers.Count; b++)
            {
                if (Collides(a, b))
                {
                    JPH_ObjectLayerPairFilterTable_EnableCollision(m_pairFilter, a, b);
                }
                else
                {
                    JPH_ObjectLayerPairFilterTable_DisableCollision(m_pairFilter, a, b);
                }
            }
        }

        m_objectVsBroadPhase = JPH_ObjectVsBroadPhaseLayerFilterTable_Create(m_broadPhaseLayers,
            PhysicsLayers.BroadPhaseCount, m_pairFilter, PhysicsLayers.Count);
    }

    /// The semantic rules first, then the group matrix BOTH WAYS: a matrix that disagrees with
    /// itself refuses the pair rather than deciding by which body was asked about first.
    private bool Collides(uint a, uint b)
    {
        if (!PhysicsLayers.SemanticCollides(PhysicsLayers.Semantic(a), PhysicsLayers.Semantic(b)))
        {
            return false;
        }

        uint groupA = PhysicsLayers.Group(a);
        uint groupB = PhysicsLayers.Group(b);
        Span<uint> matrix = m_settings.GroupCollides;
        return ((matrix[(int)groupA] & (1u << (int)groupB)) != 0)
            && ((matrix[(int)groupB] & (1u << (int)groupA)) != 0);
    }

    // ==================== conversions ====================

    private static JPH_Vec3 ToJolt(Float3 v) => new JPH_Vec3 { x = v.X, y = v.Y, z = v.Z };

    private static JPH_Quat ToJolt(Quaternion q) =>
        new JPH_Quat { x = q.X, y = q.Y, z = q.Z, w = q.W };

    private static Float3 FromJolt(JPH_Vec3 v) => new Float3(v.x, v.y, v.z);

    private static Quaternion FromJolt(JPH_Quat q) => new Quaternion(q.x, q.y, q.z, q.w);

    // ==================== the world ====================

    public void SetGravity(Float3 gravity)
    {
        JPH_Vec3 value = ToJolt(gravity);
        JPH_PhysicsSystem_SetGravity(m_system, &value);
    }

    public Float3 Gravity
    {
        get
        {
            JPH_Vec3 value = default;
            JPH_PhysicsSystem_GetGravity(m_system, &value);
            return FromJolt(value);
        }
    }

    /// One fixed step. The contacts buffered during it are drained afterwards.
    public void Step(float deltaTime, int collisionSteps = 1)
    {
        JPH_PhysicsUpdateError errors = JPH_PhysicsSystem_Update(m_system, deltaTime,
            collisionSteps, m_jobSystem);
        ReportUpdateErrors(errors);
        FinishContacts();
    }

    /// Whether the body is simulating: false once it has come to rest and fallen asleep (and for a
    /// static body or one that does not exist).
    public bool IsBodyActive(BodyId id) => JPH_BodyInterface_IsActive(Bodies, ToJolt(id)) != 0;

    /// A cache that ran out drops contacts for the step, and bodies pass through each other: each
    /// is said once per world, naming the setting to raise.
    private void ReportUpdateErrors(JPH_PhysicsUpdateError errors)
    {
        int fresh = (int)errors & ~(int)m_saidUpdateErrors;
        if (fresh == 0)
        {
            return;
        }

        m_saidUpdateErrors = (JPH_PhysicsUpdateError)((int)m_saidUpdateErrors | fresh);
        if ((fresh & (int)JPH_PhysicsUpdateError.JPH_PhysicsUpdateError_BodyPairCacheFull) != 0)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Physics: too many touching body pairs this step (PhysicsWorldSettings.MaxBodyPairs): some contacts were dropped");
        }

        if ((fresh & (int)JPH_PhysicsUpdateError.JPH_PhysicsUpdateError_ContactConstraintsFull) != 0)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Physics: too many contacts this step (PhysicsWorldSettings.MaxContactConstraints): some were dropped");
        }

        if ((fresh & (int)JPH_PhysicsUpdateError.JPH_PhysicsUpdateError_ManifoldCacheFull) != 0)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Physics: the contact cache ran out this step: some contacts were dropped");
        }
    }

    public int BodyCount => (int)JPH_PhysicsSystem_GetNumBodies(m_system);

    private JPH_BodyInterface* Bodies => JPH_PhysicsSystem_GetBodyInterface(m_system);

    // ==================== shapes ====================

    /// A convex shape is built at unit density, so a shape several bodies share is never changed
    /// for one of them: CreateBody scales the mass to the body's own density.
    private static void MakeUnitDensity(JPH_Shape* shape)
    {
        if ((shape is not null)
            && (JPH_Shape_GetType(shape) == JPH_ShapeType.JPH_ShapeType_Convex))
        {
            JPH_ConvexShape_SetDensity((JPH_ConvexShape*)shape, 1.0f);
        }
    }

    /// Builds one shape. Null when it cannot be built, which a caller reads as a body that does
    /// not exist rather than one that exists and collides with nothing. `shapes` resolves a
    /// shared cooked shape (null where there is no world: the shape is then built from its data).
    ///
    /// THE CALLER OWNS what comes back when `outOwned` is true; otherwise it is a shared shape the
    /// pool keeps, which whatever takes it adds its own reference to.
    private static JPH_Shape* BuildOne(ShapeDesc desc, HandlePool<ShapeTag, ShapeSlot>? shapes,
        out bool outOwned)
    {
        outOwned = true;
        JPH_Shape* shape = null;
        switch (desc.Kind)
        {
            case ShapeKind.Box:
            {
                // The backend asserts the half extent is at least the convex radius, so a thin box
                // (an imported model's placeholder body box is 0.01) gets a smaller radius, as a
                // query box does; one with no extent is no shape at all.
                float minExtent = Min(desc.HalfExtents.X,
                    Min(desc.HalfExtents.Y, desc.HalfExtents.Z));
                if (!(minExtent > 0.0f))
                {
                    return null;
                }

                JPH_Vec3 halfExtents = ToJolt(desc.HalfExtents);
                shape = (JPH_Shape*)JPH_BoxShape_Create(&halfExtents,
                    Min(JoltCConstants.JPH_DEFAULT_CONVEX_RADIUS, minExtent * 0.5f));
                break;
            }

            case ShapeKind.Sphere:
                shape = (JPH_Shape*)JPH_SphereShape_Create(desc.Radius);
                break;

            case ShapeKind.Capsule:
                shape = (JPH_Shape*)JPH_CapsuleShape_Create(desc.HalfHeight, desc.Radius);
                break;

            case ShapeKind.Cooked:
                if (desc.Shape.IsValid && (shapes is not null))
                {
                    shape = shapes.TryGet(desc.Shape, out ShapeSlot shared) ? shared.Shape : null;
                    outOwned = false;
                }
                else
                {
                    shape = ShapeCooking.Build(desc.Geometry, desc.Cache.Span);
                }

                break;

            case ShapeKind.Plane:
            {
                Float3 normal = Normalized(desc.PlaneNormal);
                JPH_Plane plane = new JPH_Plane
                {
                    normal = ToJolt(normal),
                    distance = desc.PlaneDistance,
                };
                shape = (JPH_Shape*)JPH_PlaneShape_Create(&plane, null, desc.PlaneHalfExtent);
                break;
            }

            case ShapeKind.Heightfield:
                shape = BuildHeightfield(desc);
                break;

            default:
                return null;
        }

        if (shape is null)
        {
            return null;
        }

        if (outOwned)
        {
            MakeUnitDensity(shape);
        }

        if ((desc.Scale.X != 1.0f) || (desc.Scale.Y != 1.0f) || (desc.Scale.Z != 1.0f))
        {
            JPH_Vec3 scale = ToJolt(desc.Scale);
            JPH_Shape* scaled = (JPH_Shape*)JPH_ScaledShape_Create(shape, &scale);

            // The wrapper took its own reference, so ours goes back.
            if (outOwned)
            {
                JPH_Shape_Destroy(shape);
            }

            shape = scaled;
            outOwned = true;
        }

        return shape;
    }

    /// A heightfield from a square grid of world Y heights.
    ///
    /// The backend maps sample (x, z) to offset plus scale times (x, height, z), so the footprint
    /// is centred on the shape's origin by offsetting it half the world size and scaling by the
    /// spacing between samples. The count is passed through UNPADDED: the backend rounds it up to
    /// its own block size and fills the padding with no collision values, and hand padding it
    /// would move the footprint.
    private static JPH_Shape* BuildHeightfield(ShapeDesc desc)
    {
        uint n = desc.HeightSampleCount;
        if ((n < 2) || (desc.HeightSamples.Length < (int)n * (int)n))
        {
            return null;
        }

        JPH_Vec3 offset = new JPH_Vec3
        {
            x = -desc.HeightWorldSize.X * 0.5f,
            y = 0.0f,
            z = -desc.HeightWorldSize.Y * 0.5f,
        };
        JPH_Vec3 scale = new JPH_Vec3
        {
            x = desc.HeightWorldSize.X / (float)(n - 1),
            y = 1.0f,
            z = desc.HeightWorldSize.Y / (float)(n - 1),
        };

        // Pinned for the call only: the settings copy the samples into the shape it builds, and
        // nothing of ours is retained past CreateShape.
        using System.Buffers.MemoryHandle pin = desc.HeightSamples.Pin();
        JPH_HeightFieldShapeSettings* settings = JPH_HeightFieldShapeSettings_Create(
            (float*)pin.Pointer, &offset, &scale, n, null);
        if (settings is null)
        {
            return null;
        }

        try
        {
            return (JPH_Shape*)JPH_HeightFieldShapeSettings_CreateShape(settings);
        }
        finally
        {
            JPH_ShapeSettings_Destroy((JPH_ShapeSettings*)settings);
        }
    }

    /// One shape with NO PLACEMENT of its own is used as it is; anything else becomes a compound,
    /// since a compound of one still costs a level of indirection on every query through it.
    ///
    /// A placement is a rotation as much as an offset: a lone shape carrying only a rotation used
    /// bare would drop it silently, and a bar authored on its side would collide upright.
    ///
    /// THE CALLER OWNS what comes back when `outOwned` is true (BuildOne).
    private static JPH_Shape* BuildShape(BodyDesc desc, HandlePool<ShapeTag, ShapeSlot>? shapes,
        out bool outOwned)
    {
        outOwned = true;
        if (desc.Shapes.Count == 0)
        {
            return null;
        }

        if ((desc.Shapes.Count == 1) && IsUnplaced(desc.Shapes[0]))
        {
            return BuildOne(desc.Shapes[0], shapes, out outOwned);
        }

        JPH_StaticCompoundShapeSettings* compound = JPH_StaticCompoundShapeSettings_Create();
        if (compound is null)
        {
            return null;
        }

        try
        {
            // A child that fails takes the whole body with it: a compound silently missing a limb
            // collides wrongly rather than visibly.
            foreach (ShapeDesc child in desc.Shapes)
            {
                JPH_Shape* shape = BuildOne(child, shapes, out bool owned);
                if (shape is null)
                {
                    return null;
                }

                JPH_Vec3 position = ToJolt(child.LocalPosition);
                JPH_Quat rotation = ToJolt(child.LocalRotation);
                JPH_CompoundShapeSettings_AddShape2((JPH_CompoundShapeSettings*)compound,
                    &position, &rotation, shape, 0);

                // The compound took its own reference.
                if (owned)
                {
                    JPH_Shape_Destroy(shape);
                }
            }

            return (JPH_Shape*)JPH_StaticCompoundShape_Create(compound);
        }
        finally
        {
            JPH_ShapeSettings_Destroy((JPH_ShapeSettings*)compound);
        }
    }

    /// Whether a shape sits at its body's own origin, unrotated.
    private static bool IsUnplaced(ShapeDesc desc) =>
        (desc.LocalPosition.X == 0.0f) && (desc.LocalPosition.Y == 0.0f)
        && (desc.LocalPosition.Z == 0.0f)
        && (desc.LocalRotation.X == 0.0f) && (desc.LocalRotation.Y == 0.0f)
        && (desc.LocalRotation.Z == 0.0f) && (desc.LocalRotation.W == 1.0f);

    /// The mass and inertia of a solid box of the size and density, the backend's own formula: the
    /// inertia is diagonal, mass over twelve times the squared sizes of the other two axes.
    private static JPH_MassProperties SolidBoxMassProperties(Float3 size, float density)
    {
        JPH_MassProperties properties = default;
        properties.mass = size.X * size.Y * size.Z * density;
        float scale = properties.mass / 12.0f;
        properties.inertia.column[0].x = scale * ((size.Y * size.Y) + (size.Z * size.Z));
        properties.inertia.column[1].y = scale * ((size.X * size.X) + (size.Z * size.Z));
        properties.inertia.column[2].z = scale * ((size.X * size.X) + (size.Y * size.Y));
        properties.inertia.column[3].w = 1.0f;
        return properties;
    }

    // ==================== shapes shared by bodies ====================

    /// Prepares a Cooked `desc`'s data (its geometry, from the cache when it loads) once, for
    /// bodies to share through ShapeDesc.Shape; its scale and placement are each body's own. The
    /// data is only read during the call. Invalid for another kind, or data that builds nothing.
    public ShapeHandle CreateShape(ShapeDesc desc)
    {
        if (desc.Kind != ShapeKind.Cooked)
        {
            return new ShapeHandle();
        }

        JPH_Shape* shape = ShapeCooking.Build(desc.Geometry, desc.Cache.Span);
        if (shape is null)
        {
            return new ShapeHandle();
        }

        MakeUnitDensity(shape); // before any body shares it
        ShapeHandle id = m_shapes.Allocate(new ShapeSlot { Shape = shape });
        if (!id.IsValid)
        {
            JPH_Shape_Destroy(shape);
            return new ShapeHandle();
        }

        m_shapeCount++;
        return id;
    }

    /// Lets the shape go: a body made with it keeps it until the body is destroyed (it holds its
    /// own reference), and no new body may name it.
    public void DestroyShape(ShapeHandle id)
    {
        if (m_shapes.Free(id, out ShapeSlot slot))
        {
            JPH_Shape_Destroy(slot.Shape);
            m_shapeCount--;
        }
    }

    public int ShapeCount => m_shapeCount;
}
