using Diligent.Core;
using Diligent.Core.Logging;
using JoltC;

using static Diligent.Core.Math;
using static JoltC.JoltCNative;

namespace Diligent.Physics;

/// Bodies: making them, moving them and reading them back.
///
/// The Beef held the whole world in one file. C# splits it across partial declarations rather than
/// growing a single sixteen hundred line unit; the seams are the Beef's own section comments.
public sealed unsafe partial class PhysicsWorld
{
    // ==================== bodies ====================

    public BodyId CreateBody(BodyDesc desc)
    {
        if (desc is null)
        {
            return new BodyId();
        }

        JPH_Shape* shape = BuildShape(desc, m_shapes, out bool ownsShape);
        if (shape is null)
        {
            return new BodyId();
        }

        try
        {
            // A trigger IS the Trigger layer, whatever the desc's layer says: a sensor on the
            // Dynamic layer would take part in the solve.
            PhysicsLayer layer = desc.IsTrigger ? PhysicsLayer.Trigger : desc.Layer;

            // The backend's own rule, MustBeStatic: a mesh, a heightfield, a plane, and any
            // compound or decorated shape holding one derive no mass, and mass properties are set
            // for EVERY non static body, kinematic as much as dynamic, so a moving one asserts on
            // the invalid mass in a checked build and gets a body with no inertia in a release
            // one. A data error, not a crash: such a body is static whatever was asked, and the
            // scene system names the entity.
            MotionKind kind = (JPH_Shape_MustBeStatic(shape) != 0) ? MotionKind.Static : desc.Motion;
            JPH_MotionType motion = (kind == MotionKind.Static)
                ? JPH_MotionType.JPH_MotionType_Static
                : (kind == MotionKind.Kinematic)
                    ? JPH_MotionType.JPH_MotionType_Kinematic
                    : JPH_MotionType.JPH_MotionType_Dynamic;

            JPH_Vec3 position = ToJolt(desc.Position);
            JPH_Quat rotation = ToJolt(desc.Rotation);
            JPH_BodyCreationSettings* settings = JPH_BodyCreationSettings_Create3(shape, &position,
                &rotation, motion, PhysicsLayers.From(layer, desc.Group));
            if (settings is null)
            {
                return new BodyId();
            }

            try
            {
                JPH_BodyCreationSettings_SetFriction(settings, desc.Friction);
                JPH_BodyCreationSettings_SetRestitution(settings, desc.Restitution);
                JPH_BodyCreationSettings_SetLinearDamping(settings, desc.LinearDamping);
                JPH_BodyCreationSettings_SetAngularDamping(settings, desc.AngularDamping);
                JPH_BodyCreationSettings_SetIsSensor(settings, (byte)(desc.IsTrigger ? 1 : 0));
                JPH_BodyCreationSettings_SetUserData(settings, desc.UserData);
                JPH_BodyCreationSettings_SetOverrideMassProperties(settings,
                    JPH_OverrideMassProperties
                        .JPH_OverrideMassProperties_CalculateMassAndInertia);

                if (kind == MotionKind.Dynamic)
                {
                    ApplyDynamicMass(desc, shape, settings);
                }

                JPH_Activation activation = (kind == MotionKind.Static)
                    ? JPH_Activation.JPH_Activation_DontActivate
                    : JPH_Activation.JPH_Activation_Activate;
                uint id = JPH_BodyInterface_CreateAndAddBody(Bodies, settings, activation);
                if ((id == JoltInvalidBody) && !m_saidBodyLimit
                    && (JPH_PhysicsSystem_GetNumBodies(m_system) >= m_settings.MaxBodies))
                {
                    GlobalLogger.Log(LogLevel.Error,
                        $"Physics: the world holds its most bodies ({m_settings.MaxBodies}, PhysicsWorldSettings.MaxBodies): no more are made");
                    m_saidBodyLimit = true;
                }

                return FromJolt(id);
            }
            finally
            {
                JPH_BodyCreationSettings_Destroy(settings);
            }
        }
        finally
        {
            if (ownsShape)
            {
                JPH_Shape_Destroy(shape);
            }
        }
    }

    /// A dynamic body's mass, which is the one case with anything to decide.
    private static void ApplyDynamicMass(BodyDesc desc, JPH_Shape* shape,
        JPH_BodyCreationSettings* settings)
    {
        if (desc.ContinuousCollision)
        {
            JPH_BodyCreationSettings_SetMotionQuality(settings,
                JPH_MotionQuality.JPH_MotionQuality_LinearCast);
        }

        // A convex shape degenerate to zero volume, a hull cooked from a flat quad, derives no
        // mass and would trip the same assert; a zero scale is refused at shape creation, so the
        // flat hull is the reachable case. It still collides, so it gets the mass and inertia of a
        // solid box filling its local bounds, a centimetre thick at least, density derived or
        // scaled to the explicit mass, and keeps simulating; the warning points at the data.
        JPH_MassProperties derived = default;
        JPH_Shape_GetMassProperties(shape, &derived);
        float density = (desc.Density > 0.0f) ? desc.Density : 1000.0f;
        bool shapeDerivesMass = (derived.mass > 0.0f) && !float.IsInfinity(derived.mass);
        if (shapeDerivesMass)
        {
            // Its convex leaves are at unit density, so the derived mass is the volume: scaling to
            // volume times density scales the inertia with it, as a shape at that density would
            // give.
            JPH_MassProperties scaled = derived;
            JPH_MassProperties_ScaleToMass(&scaled, derived.mass * density);
            JPH_BodyCreationSettings_SetOverrideMassProperties(settings,
                JPH_OverrideMassProperties.JPH_OverrideMassProperties_MassAndInertiaProvided);
            JPH_BodyCreationSettings_SetMassPropertiesOverride(settings, &scaled);
        }

        if (!shapeDerivesMass)
        {
            JPH_AABox bounds = default;
            JPH_Shape_GetLocalBounds(shape, &bounds);
            Float3 size = new Float3(
                Max(bounds.max.x - bounds.min.x, 0.01f),
                Max(bounds.max.y - bounds.min.y, 0.01f),
                Max(bounds.max.z - bounds.min.z, 0.01f));
            JPH_MassProperties solid = SolidBoxMassProperties(size, density);
            if (desc.MassOverride > 0.0f)
            {
                JPH_MassProperties_ScaleToMass(&solid, desc.MassOverride);
            }

            JPH_BodyCreationSettings_SetOverrideMassProperties(settings,
                JPH_OverrideMassProperties.JPH_OverrideMassProperties_MassAndInertiaProvided);
            JPH_BodyCreationSettings_SetMassPropertiesOverride(settings, &solid);
            GlobalLogger.Log(LogLevel.Warning,
                $"Physics: a dynamic body's convex shape derives no mass (zero volume); using its bounds as a solid box ({solid.mass} kg)");
        }
        else if (desc.MassOverride > 0.0f)
        {
            // The INERTIA stays density derived; only the scalar mass is overridden, so a prop
            // that shoves hard still tumbles like its shape.
            JPH_BodyCreationSettings_SetOverrideMassProperties(settings,
                JPH_OverrideMassProperties.JPH_OverrideMassProperties_CalculateInertia);
            JPH_MassProperties mass = default;
            JPH_BodyCreationSettings_GetMassPropertiesOverride(settings, &mass);
            mass.mass = desc.MassOverride;
            JPH_BodyCreationSettings_SetMassPropertiesOverride(settings, &mass);
        }
    }

    public void DestroyBody(BodyId id)
    {
        if (!id.IsValid)
        {
            return;
        }

        JPH_BodyInterface* bodies = Bodies;
        JPH_BodyInterface_RemoveBody(bodies, ToJolt(id));
        JPH_BodyInterface_DestroyBody(bodies, ToJolt(id));
    }

    /// The body's real mass in kilograms: the density derived value, or the override when one was
    /// set. Nought for a static, a kinematic or a body that is not there.
    public float BodyMass(BodyId id)
    {
        if (!id.IsValid)
        {
            return 0.0f;
        }

        JPH_BodyLockInterface* locks = JPH_PhysicsSystem_GetBodyLockInterface(m_system);
        JPH_BodyLockRead bodyLock = default;
        JPH_BodyLockInterface_LockRead(locks, ToJolt(id), &bodyLock);
        try
        {
            if ((bodyLock.body is null) || (JPH_Body_IsDynamic(bodyLock.body) == 0))
            {
                return 0.0f;
            }

            JPH_MotionProperties* properties = JPH_Body_GetMotionProperties(bodyLock.body);
            if (properties is null)
            {
                return 0.0f;
            }

            float inverseMass = JPH_MotionProperties_GetInverseMassUnchecked(properties);
            return (inverseMass > 0.0f) ? (1.0f / inverseMass) : 0.0f;
        }
        finally
        {
            JPH_BodyLockInterface_UnlockRead(locks, &bodyLock);
        }
    }

    public void GetBodyTransform(BodyId id, out Float3 outPosition, out Quaternion outRotation)
    {
        JPH_Vec3 position = default;
        JPH_Quat rotation = default;
        JPH_BodyInterface_GetPositionAndRotation(Bodies, ToJolt(id), &position, &rotation);
        outPosition = FromJolt(position);
        outRotation = FromJolt(rotation);
    }

    /// A TELEPORT: it snaps the body and leaves its velocities alone. A dynamic body mid simulation
    /// moves this way rather than by a per frame scene write, which is what keeps the transform's
    /// ownership in one place.
    public void SetBodyTransform(BodyId id, Float3 position, Quaternion rotation)
    {
        JPH_Vec3 p = ToJolt(position);
        JPH_Quat r = ToJolt(rotation);
        JPH_BodyInterface_SetPositionAndRotation(Bodies, ToJolt(id), &p, &r,
            JPH_Activation.JPH_Activation_Activate);
    }

    /// A velocity correct kinematic move over the step, so what it pushes is pushed at the speed it
    /// is actually travelling. Refused for a body that is not kinematic (one asked kinematic over a
    /// static only shape was made static).
    public void MoveKinematic(BodyId id, Float3 position, Quaternion rotation, float deltaTime)
    {
        // The backend moves a static body through null motion properties: a kinematic asked over a
        // static only shape is static here, and moving it crashed.
        if (MotionOf(id) != MotionKind.Kinematic)
        {
            return;
        }

        JPH_Vec3 p = ToJolt(position);
        JPH_Quat r = ToJolt(rotation);
        JPH_BodyInterface_MoveKinematic(Bodies, ToJolt(id), &p, &r, deltaTime);
    }

    public void SetLinearVelocity(BodyId id, Float3 velocity)
    {
        JPH_Vec3 value = ToJolt(velocity);
        JPH_BodyInterface_SetLinearVelocity(Bodies, ToJolt(id), &value);
    }

    public Float3 LinearVelocity(BodyId id)
    {
        JPH_Vec3 value = default;
        JPH_BodyInterface_GetLinearVelocity(Bodies, ToJolt(id), &value);
        return FromJolt(value);
    }

    public void AddImpulse(BodyId id, Float3 impulse)
    {
        JPH_Vec3 value = ToJolt(impulse);
        JPH_BodyInterface_AddImpulse(Bodies, ToJolt(id), &value);
    }

    public void AddForce(BodyId id, Float3 force)
    {
        JPH_Vec3 value = ToJolt(force);
        JPH_BodyInterface_AddForce(Bodies, ToJolt(id), &value);
    }

    public bool IsActive(BodyId id) => JPH_BodyInterface_IsActive(Bodies, ToJolt(id)) != 0;

    /// Whether the body was made with continuous collision (BodyDesc.ContinuousCollision).
    public bool IsContinuous(BodyId id) =>
        JPH_BodyInterface_GetMotionQuality(Bodies, ToJolt(id))
            == JPH_MotionQuality.JPH_MotionQuality_LinearCast;

    /// How the body moves as it was made, which can differ from what was asked: a moving body over
    /// a mesh, plane or heightfield shape is static (CreateBody). Static for an invalid id.
    public MotionKind MotionOf(BodyId id)
    {
        JPH_BodyInterface* bodies = Bodies;
        if (!id.IsValid || (JPH_BodyInterface_IsAdded(bodies, ToJolt(id)) == 0))
        {
            return MotionKind.Static;
        }

        return JPH_BodyInterface_GetMotionType(bodies, ToJolt(id)) switch
        {
            JPH_MotionType.JPH_MotionType_Kinematic => MotionKind.Kinematic,
            JPH_MotionType.JPH_MotionType_Dynamic => MotionKind.Dynamic,
            _ => MotionKind.Static,
        };
    }

    public ulong UserData(BodyId id) => JPH_BodyInterface_GetUserData(Bodies, ToJolt(id));
}
