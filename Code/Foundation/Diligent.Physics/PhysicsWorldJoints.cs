using System.Runtime.CompilerServices;
using Diligent.Core;
using JoltC;

using static Diligent.Core.Math;
using static JoltC.JoltCNative;

namespace Diligent.Physics;

/// Joints: the five constraint kinds and their velocity motors.
public sealed unsafe partial class PhysicsWorld
{
    // ==================== joints ====================

    public JointId CreateJoint(JointDesc desc)
    {
        if (!desc.BodyA.IsValid)
        {
            return JointId.Invalid;
        }

        // The NO LOCK interface: joints are created on the caller's thread outside a step, which
        // is the same contract a body's creation has.
        JPH_BodyLockInterface* bodies = JPH_PhysicsSystem_GetBodyLockInterfaceNoLock(m_system);

        JPH_BodyLockRead lockA = default;
        JPH_BodyLockInterface_LockRead(bodies, desc.BodyA.Value, &lockA);
        JPH_BodyLockRead lockB = default;
        if (desc.BodyB.IsValid)
        {
            JPH_BodyLockInterface_LockRead(bodies, desc.BodyB.Value, &lockB);
        }

        try
        {
            JPH_Body* bodyA = lockA.body;

            // An invalid second body anchors the joint to the WORLD, which the backend models as a
            // body that never moves.
            JPH_Body* bodyB = desc.BodyB.IsValid ? lockB.body : JPH_Body_GetFixedToWorldBody();
            if ((bodyA is null) || (bodyB is null))
            {
                return JointId.Invalid;
            }

            JPH_Constraint* joint = BuildJoint(desc, bodyA, bodyB);
            if (joint is null)
            {
                return JointId.Invalid;
            }

            JPH_PhysicsSystem_AddConstraint(m_system, joint);

            JointSlot slot = new JointSlot
            {
                Joint = joint,
                BodyA = desc.BodyA.Value,
                BodyB = desc.BodyB.IsValid ? desc.BodyB.Value : BodyId.Invalid,
            };
            JointId id = m_joints.Allocate(slot);
            if (!id.IsValid)
            {
                JPH_PhysicsSystem_RemoveConstraint(m_system, joint);
                JPH_Constraint_Destroy(joint);
            }

            return id;
        }
        finally
        {
            if (desc.BodyB.IsValid)
            {
                JPH_BodyLockInterface_UnlockRead(bodies, &lockB);
            }

            JPH_BodyLockInterface_UnlockRead(bodies, &lockA);
        }
    }

    private static JPH_Constraint* BuildJoint(JointDesc desc, JPH_Body* bodyA, JPH_Body* bodyB)
    {
        JPH_Vec3 anchor = ToJolt(desc.Anchor);
        float axisLength = Length(desc.Axis);
        JPH_Vec3 axis = ToJolt((axisLength > 1.0e-12f)
            ? Normalized(desc.Axis)
            : new Float3(0, 1, 0));

        // A minimum ABOVE the maximum is the unlimited spelling, so the limits are only written
        // when they actually bound something.
        bool limited = desc.LimitMin <= desc.LimitMax;

        switch (desc.Kind)
        {
            case JointKind.Fixed:
            {
                JPH_FixedConstraintSettings settings = default;
                JPH_FixedConstraintSettings_Init(&settings);
                settings.space = JPH_ConstraintSpace.JPH_ConstraintSpace_WorldSpace;
                settings.autoDetectPoint = 1;
                return (JPH_Constraint*)JPH_FixedConstraint_Create(&settings, bodyA, bodyB);
            }

            case JointKind.Point:
            {
                JPH_PointConstraintSettings settings = default;
                JPH_PointConstraintSettings_Init(&settings);
                settings.space = JPH_ConstraintSpace.JPH_ConstraintSpace_WorldSpace;
                settings.point1 = anchor;
                settings.point2 = anchor;
                return (JPH_Constraint*)JPH_PointConstraint_Create(&settings, bodyA, bodyB);
            }

            case JointKind.Hinge:
            {
                JPH_HingeConstraintSettings settings = default;
                JPH_HingeConstraintSettings_Init(&settings);
                settings.space = JPH_ConstraintSpace.JPH_ConstraintSpace_WorldSpace;
                settings.point1 = anchor;
                settings.point2 = anchor;
                settings.hingeAxis1 = axis;
                settings.hingeAxis2 = axis;
                JPH_Vec3 normal = ToJolt(PerpendicularTo(FromJolt(axis)));
                settings.normalAxis1 = normal;
                settings.normalAxis2 = normal;
                if (limited)
                {
                    settings.limitsMin = desc.LimitMin;
                    settings.limitsMax = desc.LimitMax;
                }

                settings.motorSettings.minTorqueLimit = -desc.MotorLimit;
                settings.motorSettings.maxTorqueLimit = desc.MotorLimit;
                JPH_HingeConstraint* hinge = JPH_HingeConstraint_Create(&settings, bodyA, bodyB);
                if ((hinge is not null) && desc.MotorEnabled)
                {
                    JPH_HingeConstraint_SetTargetAngularVelocity(hinge, desc.MotorTargetVelocity);
                    JPH_HingeConstraint_SetMotorState(hinge,
                        JPH_MotorState.JPH_MotorState_Velocity);
                }

                return (JPH_Constraint*)hinge;
            }

            case JointKind.Slider:
            {
                JPH_SliderConstraintSettings settings = default;
                JPH_SliderConstraintSettings_Init(&settings);
                settings.space = JPH_ConstraintSpace.JPH_ConstraintSpace_WorldSpace;
                settings.autoDetectPoint = 1;
                JPH_Vec3 axisValue = axis;
                JPH_SliderConstraintSettings_SetSliderAxis(&settings, &axisValue);
                if (limited)
                {
                    settings.limitsMin = desc.LimitMin;
                    settings.limitsMax = desc.LimitMax;
                }

                settings.motorSettings.minForceLimit = -desc.MotorLimit;
                settings.motorSettings.maxForceLimit = desc.MotorLimit;
                JPH_SliderConstraint* slider = JPH_SliderConstraint_Create(&settings, bodyA,
                    bodyB);
                if ((slider is not null) && desc.MotorEnabled)
                {
                    JPH_SliderConstraint_SetTargetVelocity(slider, desc.MotorTargetVelocity);
                    JPH_SliderConstraint_SetMotorState(slider,
                        JPH_MotorState.JPH_MotorState_Velocity);
                }

                return (JPH_Constraint*)slider;
            }

            case JointKind.Distance:
            {
                JPH_DistanceConstraintSettings settings = default;
                JPH_DistanceConstraintSettings_Init(&settings);
                settings.space = JPH_ConstraintSpace.JPH_ConstraintSpace_WorldSpace;

                // Rope semantics: from each body's own centre, or from the anchor for the end
                // attached to the world.
                JPH_Vec3 centreA = default;
                JPH_Body_GetCenterOfMassPosition(bodyA, &centreA);
                settings.point1 = centreA;
                if (desc.BodyB.IsValid)
                {
                    JPH_Vec3 centreB = default;
                    JPH_Body_GetCenterOfMassPosition(bodyB, &centreB);
                    settings.point2 = centreB;
                }
                else
                {
                    settings.point2 = anchor;
                }

                settings.minDistance = desc.MinDistance;
                settings.maxDistance = desc.MaxDistance;
                return (JPH_Constraint*)JPH_DistanceConstraint_Create(&settings, bodyA, bodyB);
            }

            default:
                return null;
        }
    }

    public void DestroyJoint(JointId id)
    {
        if (!m_joints.Free(id, out JointSlot slot))
        {
            return;
        }

        // The connected bodies are WOKEN: one held asleep by the joint must answer to gravity
        // again once it is released, and removing the constraint alone leaves it sleeping.
        WakeJointBodies(slot);

        JPH_PhysicsSystem_RemoveConstraint(m_system, slot.Joint);
        JPH_Constraint_Destroy(slot.Joint);
    }

    /// Whether the joint holds `body`, at either end. False for a joint or body that is not there.
    public bool JointHolds(JointId id, BodyId body)
    {
        ref JointSlot slot = ref m_joints.Get(id);
        if (Unsafe.IsNullRef(ref slot) || !body.IsValid)
        {
            return false;
        }

        return (slot.BodyA == body.Value) || (slot.BodyB == body.Value);
    }

    /// Drives the velocity motor on a hinge or a slider, and does nothing on any other kind. The
    /// target is radians per second for a hinge and metres per second for a slider.
    public void SetJointMotor(JointId id, bool enabled, float targetVelocity)
    {
        ref JointSlot slot = ref m_joints.Get(id);
        if (Unsafe.IsNullRef(ref slot))
        {
            return;
        }

        JPH_Constraint* joint = slot.Joint;

        JPH_MotorState state = enabled
            ? JPH_MotorState.JPH_MotorState_Velocity
            : JPH_MotorState.JPH_MotorState_Off;
        switch (JPH_Constraint_GetSubType(joint))
        {
            case JPH_ConstraintSubType.JPH_ConstraintSubType_Hinge:
                JPH_HingeConstraint_SetTargetAngularVelocity((JPH_HingeConstraint*)joint,
                    targetVelocity);
                JPH_HingeConstraint_SetMotorState((JPH_HingeConstraint*)joint, state);
                break;

            case JPH_ConstraintSubType.JPH_ConstraintSubType_Slider:
                JPH_SliderConstraint_SetTargetVelocity((JPH_SliderConstraint*)joint,
                    targetVelocity);
                JPH_SliderConstraint_SetMotorState((JPH_SliderConstraint*)joint, state);
                break;

            default:
                // No motor on this kind.
                return;
        }

        // A motor with real drive keeps its bodies AWAKE. One that fell asleep while the target
        // was nought, or before the motor was enabled, would otherwise ignore the constraint and a
        // live edit would do nothing. Only while actually driving, so a settled motor can still
        // sleep.
        //
        // BY ID off the slot, never through the constraint's own body pointers: those dangle once
        // a connected body is destroyed before the joint, and this is called every fixed step. The
        // same reason DestroyJoint wakes by id.
        if (enabled && (targetVelocity != 0.0f))
        {
            WakeJointBodies(slot);
        }
    }

    /// Wakes a joint's surviving bodies. A dead id is refused by the interface rather than
    /// followed, which is the whole point of going through it.
    private void WakeJointBodies(JointSlot slot)
    {
        JPH_BodyInterface* bodies = Bodies;
        foreach (uint bodyId in (uint[])[slot.BodyA, slot.BodyB])
        {
            if ((bodyId != BodyId.Invalid) && (JPH_BodyInterface_IsAdded(bodies, bodyId) != 0)
                && (JPH_BodyInterface_GetMotionType(bodies, bodyId)
                    != JPH_MotionType.JPH_MotionType_Static))
            {
                JPH_BodyInterface_ActivateBody(bodies, bodyId);
            }
        }
    }

    /// A unit vector at right angles to the one given, which is the hinge's reference for its own
    /// limits. Any perpendicular will do; the axis' smallest component picks one that is
    /// numerically well conditioned.
    private static Float3 PerpendicularTo(Float3 axis)
    {
        float ax = Abs(axis.X);
        float ay = Abs(axis.Y);
        float az = Abs(axis.Z);
        Float3 other = ((ax <= ay) && (ax <= az))
            ? new Float3(1, 0, 0)
            : (ay <= az) ? new Float3(0, 1, 0) : new Float3(0, 0, 1);
        return Normalized(Cross(axis, other));
    }
}
