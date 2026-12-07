// GENERATED from every .bf in ../joltc-Beef/src by generate.py beside this project,
// which checks on its way out that every Beef declaration arrived (`generate.py --audit`
// re-runs that check and writes nothing). Do NOT edit by hand: fix the generator and
// run it again, so the next joltc bump is one command rather than a hand patch.
//
// joltc - the C API for Jolt Physics.
//
// Source: https://github.com/amerkoleci/joltc over https://github.com/jrouwe/JoltPhysics
// License: MIT (joltc/LICENSE)
//
// THE ONE MAPPING TO KNOW: joltc.h uses both `JPH_Bool`, a uint32_t typedef that is four
// bytes, and a bare C++ `bool`, which is one. The Beef mirrored that because its own
// `bool` is a byte. C#'s `bool` is not blittable and marshals as a four byte Win32 BOOL,
// so a bare `bool` is a `byte` here and `JPH_Bool` stays a `uint`. Getting those two the
// same width would shift every field after one in a struct.

// THE BEEF'S TYPEALIASES, substituted inline because a C# `global using` is per
// assembly and a project referencing this one cannot see it. They were transparent in
// the Beef too, so nothing about the signatures changed; only the names are gone:
//
//   JPH_BodyID               uint
//   JPH_Bool                 uint
//   JPH_BroadPhaseLayer      byte
//   JPH_CharacterID          uint
//   JPH_CollisionGroupID     uint
//   JPH_CollisionSubGroupID  uint
//   JPH_Color                uint
//   JPH_ObjectLayer          uint
//   JPH_RMat4                JPH_Mat4
//   JPH_RVec3                JPH_Vec3
//   JPH_SubShapeID           uint
//
// and the callbacks, each one unmanaged function pointer:
//
//   JPH_AssertFailureFunc
//   JPH_CastRayCollectorCallback
//   JPH_CastRayResultCallback
//   JPH_CastShapeCollectorCallback
//   JPH_CastShapeResultCallback
//   JPH_CollidePointCollectorCallback
//   JPH_CollidePointResultCallback
//   JPH_CollideShapeBodyCollectorCallback
//   JPH_CollideShapeBodyResultCallback
//   JPH_CollideShapeCollectorCallback
//   JPH_CollideShapeResultCallback
//   JPH_JobFunction
//   JPH_QueueJobCallback
//   JPH_QueueJobsCallback
//   JPH_RayCastBodyCollectorCallback
//   JPH_RayCastBodyResultCallback
//   JPH_TireMaxImpulseCallback
//   JPH_TraceFunc

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace JoltC;

public static class JoltCConstants
{
    /// float cDefaultCollisionTolerance = 1.0e-4f
    public const float JPH_DEFAULT_COLLISION_TOLERANCE = 1.0e-4f;

    /// float cDefaultPenetrationTolerance = 1.0e-4f
    public const float JPH_DEFAULT_PENETRATION_TOLERANCE = 1.0e-4f;

    /// float cDefaultConvexRadius = 0.05f
    public const float JPH_DEFAULT_CONVEX_RADIUS = 0.05f;

    /// float cCapsuleProjectionSlop = 0.02f
    public const float JPH_CAPSULE_PROJECTION_SLOP = 0.02f;

    /// int32 cMaxPhysicsJobs = 2048
    public const int JPH_MAX_PHYSICS_JOBS = 2048;

    /// int32 cMaxPhysicsBarriers = 8
    public const int JPH_MAX_PHYSICS_BARRIERS = 8;

    public const uint JPH_INVALID_COLLISION_GROUP_ID = ~0U;

    public const uint JPH_INVALID_COLLISION_SUBGROUP_ID = ~0U;

    /// To avoid collision with JPH_PI
    public const float JPH_M_PI = 3.14159265358979323846f;
}

// ---- the opaque handles -------------------------------------------------------------
//
// Each is an empty struct used only through a pointer, exactly as the Beef's forward
// declarations were, so a shape cannot be passed where a body belongs.

/// Opaque.
public struct JPH_BroadPhaseLayerInterface;

/// Opaque.
public struct JPH_ObjectVsBroadPhaseLayerFilter;

/// Opaque.
public struct JPH_ObjectLayerPairFilter;

/// Opaque.
public struct JPH_BroadPhaseLayerFilter;

/// Opaque.
public struct JPH_ObjectLayerFilter;

/// Opaque.
public struct JPH_BodyFilter;

/// Opaque.
public struct JPH_ShapeFilter;

/// Opaque.
public struct JPH_SimShapeFilter;

/// Opaque.
public struct JPH_PhysicsStepListener;

/// Opaque.
public struct JPH_PhysicsSystem;

/// Opaque.
public struct JPH_PhysicsMaterial;

/// Opaque.
public struct JPH_LinearCurve;

/// Opaque.
public struct JPH_ShapeSettings;

/// Opaque.
public struct JPH_ConvexShapeSettings;

/// Opaque.
public struct JPH_SphereShapeSettings;

/// Opaque.
public struct JPH_BoxShapeSettings;

/// Opaque.
public struct JPH_PlaneShapeSettings;

/// Opaque.
public struct JPH_TriangleShapeSettings;

/// Opaque.
public struct JPH_CapsuleShapeSettings;

/// Opaque.
public struct JPH_TaperedCapsuleShapeSettings;

/// Opaque.
public struct JPH_CylinderShapeSettings;

/// Opaque.
public struct JPH_TaperedCylinderShapeSettings;

/// Opaque.
public struct JPH_ConvexHullShapeSettings;

/// Opaque.
public struct JPH_CompoundShapeSettings;

/// Opaque.
public struct JPH_StaticCompoundShapeSettings;

/// Opaque.
public struct JPH_MutableCompoundShapeSettings;

/// Opaque.
public struct JPH_MeshShapeSettings;

/// Opaque.
public struct JPH_HeightFieldShapeSettings;

/// Opaque.
public struct JPH_RotatedTranslatedShapeSettings;

/// Opaque.
public struct JPH_ScaledShapeSettings;

/// Opaque.
public struct JPH_OffsetCenterOfMassShapeSettings;

/// Opaque.
public struct JPH_EmptyShapeSettings;

/// Opaque.
public struct JPH_Shape;

/// Opaque.
public struct JPH_ConvexShape;

/// Opaque.
public struct JPH_SphereShape;

/// Opaque.
public struct JPH_BoxShape;

/// Opaque.
public struct JPH_PlaneShape;

/// Opaque.
public struct JPH_CapsuleShape;

/// Opaque.
public struct JPH_CylinderShape;

/// Opaque.
public struct JPH_TaperedCylinderShape;

/// Opaque.
public struct JPH_TriangleShape;

/// Opaque.
public struct JPH_TaperedCapsuleShape;

/// Opaque.
public struct JPH_ConvexHullShape;

/// Opaque.
public struct JPH_CompoundShape;

/// Opaque.
public struct JPH_StaticCompoundShape;

/// Opaque.
public struct JPH_MutableCompoundShape;

/// Opaque.
public struct JPH_MeshShape;

/// Opaque.
public struct JPH_HeightFieldShape;

/// Opaque.
public struct JPH_DecoratedShape;

/// Opaque.
public struct JPH_RotatedTranslatedShape;

/// Opaque.
public struct JPH_ScaledShape;

/// Opaque.
public struct JPH_OffsetCenterOfMassShape;

/// Opaque.
public struct JPH_EmptyShape;

/// Opaque.
public struct JPH_BodyCreationSettings;

/// Opaque.
public struct JPH_SoftBodyCreationSettings;

/// Opaque.
public struct JPH_BodyInterface;

/// Opaque.
public struct JPH_BodyLockInterface;

/// Opaque.
public struct JPH_BroadPhaseQuery;

/// Opaque.
public struct JPH_NarrowPhaseQuery;

/// Opaque.
public struct JPH_MotionProperties;

/// Opaque.
public struct JPH_Body;

/// Opaque.
public struct JPH_ContactListener;

/// Opaque.
public struct JPH_ContactManifold;

/// Opaque.
public struct JPH_GroupFilter;

/// Opaque.
public struct JPH_GroupFilterTable;

/// Opaque.
public struct JPH_BodyActivationListener;

/// Opaque.
public struct JPH_BodyDrawFilter;

/// Opaque.
public struct JPH_SharedMutex;

/// Opaque.
public struct JPH_DebugRenderer;

/// Opaque.
public struct JPH_Constraint;

/// Opaque.
public struct JPH_TwoBodyConstraint;

/// Opaque.
public struct JPH_FixedConstraint;

/// Opaque.
public struct JPH_DistanceConstraint;

/// Opaque.
public struct JPH_PointConstraint;

/// Opaque.
public struct JPH_HingeConstraint;

/// Opaque.
public struct JPH_SliderConstraint;

/// Opaque.
public struct JPH_ConeConstraint;

/// Opaque.
public struct JPH_SwingTwistConstraint;

/// Opaque.
public struct JPH_SixDOFConstraint;

/// Opaque.
public struct JPH_GearConstraint;

/// Opaque.
public struct JPH_CharacterBase;

/// Opaque.
public struct JPH_Character;

/// Opaque.
public struct JPH_CharacterVirtual;

/// Opaque.
public struct JPH_CharacterContactListener;

/// Opaque.
public struct JPH_CharacterVsCharacterCollision;

/// Opaque.
public struct JPH_Skeleton;

/// Opaque.
public struct JPH_SkeletonPose;

/// Opaque.
public struct JPH_SkeletalAnimation;

/// Opaque.
public struct JPH_SkeletonMapper;

/// Opaque.
public struct JPH_RagdollSettings;

/// Opaque.
public struct JPH_Ragdoll;

/// Opaque.
public struct JPH_BodyLockMultiRead;

/// Opaque.
public struct JPH_BodyLockMultiWrite;

/// Opaque.
public struct JPH_JobSystem;

/// Opaque.
public struct JPH_WheelSettings;

/// Opaque.
public struct JPH_WheelSettingsWV;

/// Opaque.
public struct JPH_WheelSettingsTV;

/// Opaque.
public struct JPH_Wheel;

/// Opaque.
public struct JPH_WheelWV;

/// Opaque.
public struct JPH_WheelTV;

/// Opaque.
public struct JPH_VehicleEngine;

/// Opaque.
public struct JPH_VehicleTransmission;

/// Opaque.
public struct JPH_VehicleTransmissionSettings;

/// Opaque.
public struct JPH_VehicleCollisionTester;

/// Opaque.
public struct JPH_VehicleCollisionTesterRay;

/// Opaque.
public struct JPH_VehicleCollisionTesterCastSphere;

/// Opaque.
public struct JPH_VehicleCollisionTesterCastCylinder;

/// Opaque.
public struct JPH_VehicleConstraint;

/// Opaque.
public struct JPH_VehicleControllerSettings;

/// Opaque.
public struct JPH_WheeledVehicleControllerSettings;

/// Opaque.
public struct JPH_MotorcycleControllerSettings;

/// Opaque.
public struct JPH_TrackedVehicleControllerSettings;

/// Opaque.
public struct JPH_WheeledVehicleController;

/// Opaque.
public struct JPH_MotorcycleController;

/// Opaque.
public struct JPH_TrackedVehicleController;

/// Opaque.
public struct JPH_VehicleController;

/// Opaque.
public struct JPH_VehicleTrack;

/// Opaque.
public struct jcb_blob;

// ---- enums -------------------------------------------------------------------------

public enum JPH_PhysicsUpdateError
{
    JPH_PhysicsUpdateError_None = 0,
    JPH_PhysicsUpdateError_ManifoldCacheFull = 1 << 0,
    JPH_PhysicsUpdateError_BodyPairCacheFull = 1 << 1,
    JPH_PhysicsUpdateError_ContactConstraintsFull = 1 << 2,
    _JPH_PhysicsUpdateError_Count,
    _JPH_PhysicsUpdateError_Force32 = 0x7fffffff,
}

public enum JPH_BodyType
{
    JPH_BodyType_Rigid = 0,
    JPH_BodyType_Soft = 1,
    _JPH_BodyType_Count,
    _JPH_BodyType_Force32 = 0x7fffffff,
}

public enum JPH_MotionType
{
    JPH_MotionType_Static = 0,
    JPH_MotionType_Kinematic = 1,
    JPH_MotionType_Dynamic = 2,
    _JPH_MotionType_Count,
    _JPH_MotionType_Force32 = 0x7fffffff,
}

public enum JPH_Activation
{
    JPH_Activation_Activate = 0,
    JPH_Activation_DontActivate = 1,
    _JPH_Activation_Count,
    _JPH_Activation_Force32 = 0x7fffffff,
}

public enum JPH_ValidateResult
{
    JPH_ValidateResult_AcceptAllContactsForThisBodyPair = 0,
    JPH_ValidateResult_AcceptContact = 1,
    JPH_ValidateResult_RejectContact = 2,
    JPH_ValidateResult_RejectAllContactsForThisBodyPair = 3,
    _JPH_ValidateResult_Count,
    _JPH_ValidateResult_Force32 = 0x7fffffff,
}

public enum JPH_ShapeType
{
    JPH_ShapeType_Convex = 0,
    JPH_ShapeType_Compound = 1,
    JPH_ShapeType_Decorated = 2,
    JPH_ShapeType_Mesh = 3,
    JPH_ShapeType_HeightField = 4,
    JPH_ShapeType_SoftBody = 5,
    JPH_ShapeType_User1 = 6,
    JPH_ShapeType_User2 = 7,
    JPH_ShapeType_User3 = 8,
    JPH_ShapeType_User4 = 9,
    _JPH_ShapeType_Count,
    _JPH_ShapeType_Force32 = 0x7fffffff,
}

public enum JPH_ShapeSubType
{
    JPH_ShapeSubType_Sphere = 0,
    JPH_ShapeSubType_Box = 1,
    JPH_ShapeSubType_Triangle = 2,
    JPH_ShapeSubType_Capsule = 3,
    JPH_ShapeSubType_TaperedCapsule = 4,
    JPH_ShapeSubType_Cylinder = 5,
    JPH_ShapeSubType_ConvexHull = 6,
    JPH_ShapeSubType_StaticCompound = 7,
    JPH_ShapeSubType_MutableCompound = 8,
    JPH_ShapeSubType_RotatedTranslated = 9,
    JPH_ShapeSubType_Scaled = 10,
    JPH_ShapeSubType_OffsetCenterOfMass = 11,
    JPH_ShapeSubType_Mesh = 12,
    JPH_ShapeSubType_HeightField = 13,
    JPH_ShapeSubType_SoftBody = 14,
    _JPH_ShapeSubType_Count,
    _JPH_ShapeSubType_Force32 = 0x7fffffff,
}

public enum JPH_ConstraintType
{
    JPH_ConstraintType_Constraint = 0,
    JPH_ConstraintType_TwoBodyConstraint = 1,
    _JPH_ConstraintType_Count,
    _JPH_ConstraintType_Force32 = 0x7fffffff,
}

public enum JPH_ConstraintSubType
{
    JPH_ConstraintSubType_Fixed = 0,
    JPH_ConstraintSubType_Point = 1,
    JPH_ConstraintSubType_Hinge = 2,
    JPH_ConstraintSubType_Slider = 3,
    JPH_ConstraintSubType_Distance = 4,
    JPH_ConstraintSubType_Cone = 5,
    JPH_ConstraintSubType_SwingTwist = 6,
    JPH_ConstraintSubType_SixDOF = 7,
    JPH_ConstraintSubType_Path = 8,
    JPH_ConstraintSubType_Vehicle = 9,
    JPH_ConstraintSubType_RackAndPinion = 10,
    JPH_ConstraintSubType_Gear = 11,
    JPH_ConstraintSubType_Pulley = 12,
    JPH_ConstraintSubType_User1 = 13,
    JPH_ConstraintSubType_User2 = 14,
    JPH_ConstraintSubType_User3 = 15,
    JPH_ConstraintSubType_User4 = 16,
    _JPH_ConstraintSubType_Count,
    _JPH_ConstraintSubType_Force32 = 0x7fffffff,
}

public enum JPH_ConstraintSpace
{
    JPH_ConstraintSpace_LocalToBodyCOM = 0,
    JPH_ConstraintSpace_WorldSpace = 1,
    _JPH_ConstraintSpace_Count,
    _JPH_ConstraintSpace_Force32 = 0x7fffffff,
}

public enum JPH_MotionQuality
{
    JPH_MotionQuality_Discrete = 0,
    JPH_MotionQuality_LinearCast = 1,
    _JPH_MotionQuality_Count,
    _JPH_MotionQuality_Force32 = 0x7fffffff,
}

public enum JPH_OverrideMassProperties
{
    JPH_OverrideMassProperties_CalculateMassAndInertia,
    JPH_OverrideMassProperties_CalculateInertia,
    JPH_OverrideMassProperties_MassAndInertiaProvided,
    _JPH_JPH_OverrideMassProperties_Count,
    _JPH_JPH_OverrideMassProperties_Force32 = 0x7FFFFFFF,
}

public enum JPH_AllowedDOFs
{
    JPH_AllowedDOFs_All = 0b111111,
    JPH_AllowedDOFs_TranslationX = 0b000001,
    JPH_AllowedDOFs_TranslationY = 0b000010,
    JPH_AllowedDOFs_TranslationZ = 0b000100,
    JPH_AllowedDOFs_RotationX = 0b001000,
    JPH_AllowedDOFs_RotationY = 0b010000,
    JPH_AllowedDOFs_RotationZ = 0b100000,
    JPH_AllowedDOFs_Plane2D = JPH_AllowedDOFs_TranslationX | JPH_AllowedDOFs_TranslationY | JPH_AllowedDOFs_RotationZ,
    _JPH_AllowedDOFs_Count,
    _JPH_AllowedDOFs_Force32 = 0x7FFFFFFF,
}

public enum JPH_GroundState
{
    JPH_GroundState_OnGround = 0,
    JPH_GroundState_OnSteepGround = 1,
    JPH_GroundState_NotSupported = 2,
    JPH_GroundState_InAir = 3,
    _JPH_GroundState_Count,
    _JPH_GroundState_Force32 = 0x7FFFFFFF,
}

public enum JPH_BackFaceMode
{
    JPH_BackFaceMode_IgnoreBackFaces,
    JPH_BackFaceMode_CollideWithBackFaces,
    _JPH_BackFaceMode_Count,
    _JPH_BackFaceMode_Force32 = 0x7FFFFFFF,
}

public enum JPH_ActiveEdgeMode
{
    JPH_ActiveEdgeMode_CollideOnlyWithActive,
    JPH_ActiveEdgeMode_CollideWithAll,
    _JPH_ActiveEdgeMode_Count,
    _JPH_ActiveEdgeMode_Force32 = 0x7FFFFFFF,
}

public enum JPH_CollectFacesMode
{
    JPH_CollectFacesMode_CollectFaces,
    JPH_CollectFacesMode_NoFaces,
    _JPH_CollectFacesMode_Count,
    _JPH_CollectFacesMode_Force32 = 0x7FFFFFFF,
}

public enum JPH_MotorState
{
    JPH_MotorState_Off = 0,
    JPH_MotorState_Velocity = 1,
    JPH_MotorState_Position = 2,
    _JPH_MotorState_Count,
    _JPH_MotorState_Force32 = 0x7FFFFFFF,
}

public enum JPH_CollisionCollectorType
{
    JPH_CollisionCollectorType_AllHit = 0,
    JPH_CollisionCollectorType_AllHitSorted = 1,
    JPH_CollisionCollectorType_ClosestHit = 2,
    JPH_CollisionCollectorType_AnyHit = 3,
    _JPH_CollisionCollectorType_Count,
    _JPH_CollisionCollectorType_Force32 = 0x7FFFFFFF,
}

public enum JPH_SwingType
{
    JPH_SwingType_Cone,
    JPH_SwingType_Pyramid,
    _JPH_SwingType_Count,
    _JPH_SwingType_Force32 = 0x7FFFFFFF,
}

public enum JPH_SixDOFConstraintAxis
{
    JPH_SixDOFConstraintAxis_TranslationX,
    JPH_SixDOFConstraintAxis_TranslationY,
    JPH_SixDOFConstraintAxis_TranslationZ,
    JPH_SixDOFConstraintAxis_RotationX,
    JPH_SixDOFConstraintAxis_RotationY,
    JPH_SixDOFConstraintAxis_RotationZ,
    _JPH_SixDOFConstraintAxis_Num,
    _JPH_SixDOFConstraintAxis_NumTranslation = JPH_SixDOFConstraintAxis_TranslationZ + 1,
    _JPH_SixDOFConstraintAxis_Force32 = 0x7FFFFFFF,
}

public enum JPH_SpringMode
{
    JPH_SpringMode_FrequencyAndDamping = 0,
    JPH_SpringMode_StiffnessAndDamping = 1,
    _JPH_SpringMode_Count,
    _JPH_SpringMode_Force32 = 0x7FFFFFFF,
}

/// Defines how to color soft body constraints
public enum JPH_SoftBodyConstraintColor
{
    JPH_SoftBodyConstraintColor_ConstraintType,  // Draw different types of constraints in different colors
    JPH_SoftBodyConstraintColor_ConstraintGroup,  // Draw constraints in the same group in the same color, non-parallel group will be red
    JPH_SoftBodyConstraintColor_ConstraintOrder,  // Draw constraints in the same group in the same color, non-parallel group will be red, and order within each group will be indicated with gradient
    _JPH_SoftBodyConstraintColor_Count,
    _JPH_SoftBodyConstraintColor_Force32 = 0x7FFFFFFF,
}

public enum JPH_BodyManager_ShapeColor
{
    JPH_BodyManager_ShapeColor_InstanceColor,  // < Random color per instance
    JPH_BodyManager_ShapeColor_ShapeTypeColor,  // < Convex = green, scaled = yellow, compound = orange, mesh = red
    JPH_BodyManager_ShapeColor_MotionTypeColor,  // < Static = grey, keyframed = green, dynamic = random color per instance
    JPH_BodyManager_ShapeColor_SleepColor,  // < Static = grey, keyframed = green, dynamic = yellow, sleeping = red
    JPH_BodyManager_ShapeColor_IslandColor,  // < Static = grey, active = random color per island, sleeping = light grey
    JPH_BodyManager_ShapeColor_MaterialColor,  // < Color as defined by the PhysicsMaterial of the shape
    _JPH_BodyManager_ShapeColor_Count,
    _JPH_BodyManager_ShapeColor_Force32 = 0x7FFFFFFF,
}

public enum JPH_DebugRenderer_CastShadow
{
    JPH_DebugRenderer_CastShadow_On = 0,  // < This shape should cast a shadow
    JPH_DebugRenderer_CastShadow_Off = 1,  // < This shape should not cast a shadow
    _JPH_DebugRenderer_CastShadow_Count,
    _JPH_DebugRenderer_CastShadow_Force32 = 0x7FFFFFFF,
}

public enum JPH_DebugRenderer_DrawMode
{
    JPH_DebugRenderer_DrawMode_Solid = 0,  // < Draw as a solid shape
    JPH_DebugRenderer_DrawMode_Wireframe = 1,  // < Draw as wireframe
    _JPH_DebugRenderer_DrawMode_Count,
    _JPH_DebugRenderer_DrawMode_Force32 = 0x7FFFFFFF,
}

public enum JPH_Mesh_Shape_BuildQuality
{
    JPH_Mesh_Shape_BuildQuality_FavorRuntimePerformance = 0,
    JPH_Mesh_Shape_BuildQuality_FavorBuildSpeed = 1,
    _JPH_Mesh_Shape_BuildQuality_Count,
    _JPH_Mesh_Shape_BuildQuality_Force32 = 0x7FFFFFFF,
}

public enum JPH_TransmissionMode
{
    JPH_TransmissionMode_Auto = 0,
    JPH_TransmissionMode_Manual = 1,
    _JPH_TransmissionMode_Count,
    _JPH_TransmissionMode_Force32 = 0x7FFFFFFF,
}

public enum JPH_TrackSide
{
    JPH_TrackSide_Left = 0,
    JPH_TrackSide_Right = 1,
}

// ---- inline arrays -----------------------------------------------------------------
//
// Beef's `T[N]` FIELD is inline storage, and C#'s counterpart is an [InlineArray], one
// type per width. Same reasoning as the matrices in Core/Math, recorded in the
// divergences: the bytes stay contiguous and `field[i]` reads as the Beef wrote it.
//
// A `T[N]` PARAMETER is a different thing and is not here: in C it decays to a
// pointer, which is what the header writes and what those signatures take.

[InlineArray(6)]
public struct InlineJPH_MotorSettingsx6
{
    private JPH_MotorSettings m_element0;
}

[InlineArray(3)]
public struct InlineJPH_SpringSettingsx3
{
    private JPH_SpringSettings m_element0;
}

[InlineArray(32)]
public struct InlineJPH_Vec3x32
{
    private JPH_Vec3 m_element0;
}

[InlineArray(4)]
public struct InlineJPH_Vec4x4
{
    private JPH_Vec4 m_element0;
}

[InlineArray(6)]
public struct Inlinefloatx6
{
    private float m_element0;
}

// ---- the structs that carry a layout ------------------------------------------------

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_Vec3
{
    public float x;
    public float y;
    public float z;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_Vec4
{
    public float x;
    public float y;
    public float z;
    public float w;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_Quat
{
    public float x;
    public float y;
    public float z;
    public float w;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_Plane
{
    public JPH_Vec3 normal;
    public float distance;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_Mat4
{
    public InlineJPH_Vec4x4 column;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_Point
{
    public float x;
    public float y;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_AABox
{
    public JPH_Vec3 min;
    public JPH_Vec3 max;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_Triangle
{
    public JPH_Vec3 v1;
    public JPH_Vec3 v2;
    public JPH_Vec3 v3;
    public uint materialIndex;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_IndexedTriangleNoMaterial
{
    public uint i1;
    public uint i2;
    public uint i3;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_IndexedTriangle
{
    public uint i1;
    public uint i2;
    public uint i3;
    public uint materialIndex;
    public uint userData;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_MassProperties
{
    public float mass;
    public JPH_Mat4 inertia;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_ContactSettings
{
    public float combinedFriction;
    public float combinedRestitution;
    public float invMassScale1;
    public float invInertiaScale1;
    public float invMassScale2;
    public float invInertiaScale2;
    public uint isSensor;
    public JPH_Vec3 relativeLinearSurfaceVelocity;
    public JPH_Vec3 relativeAngularSurfaceVelocity;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_CollideSettingsBase
{
    public JPH_ActiveEdgeMode activeEdgeMode;
    public JPH_CollectFacesMode collectFacesMode;
    public float collisionTolerance;
    public float penetrationTolerance;
    public JPH_Vec3 activeEdgeMovementDirection;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_CollideShapeSettings
{
    public JPH_CollideSettingsBase @base;
    public float maxSeparationDistance;
    public JPH_BackFaceMode backFaceMode;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_ShapeCastSettings
{
    public JPH_CollideSettingsBase @base;
    public JPH_BackFaceMode backFaceModeTriangles;
    public JPH_BackFaceMode backFaceModeConvex;
    public byte useShrunkenShapeAndConvexRadius;
    public byte returnDeepestPoint;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_RayCastSettings
{
    public JPH_BackFaceMode backFaceModeTriangles;
    public JPH_BackFaceMode backFaceModeConvex;
    public byte treatConvexAsSolid;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_SpringSettings
{
    public JPH_SpringMode mode;
    public float frequencyOrStiffness;
    public float damping;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_MotorSettings
{
    public JPH_SpringSettings springSettings;
    public float minForceLimit;
    public float maxForceLimit;
    public float minTorqueLimit;
    public float maxTorqueLimit;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_SubShapeIDPair
{
    public uint Body1ID;
    public uint subShapeID1;
    public uint Body2ID;
    public uint subShapeID2;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_BroadPhaseCastResult
{
    public uint bodyID;
    public float fraction;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_RayCastResult
{
    public uint bodyID;
    public float fraction;
    public uint subShapeID2;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_CollidePointResult
{
    public uint bodyID;
    public uint subShapeID2;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_CollideShapeResult
{
    public JPH_Vec3 contactPointOn1;
    public JPH_Vec3 contactPointOn2;
    public JPH_Vec3 penetrationAxis;
    public float penetrationDepth;
    public uint subShapeID1;
    public uint subShapeID2;
    public uint bodyID2;
    public uint shape1FaceCount;
    public JPH_Vec3* shape1Faces;
    public uint shape2FaceCount;
    public JPH_Vec3* shape2Faces;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_ShapeCastResult
{
    public JPH_Vec3 contactPointOn1;
    public JPH_Vec3 contactPointOn2;
    public JPH_Vec3 penetrationAxis;
    public float penetrationDepth;
    public uint subShapeID1;
    public uint subShapeID2;
    public uint bodyID2;
    public float fraction;
    public byte isBackFaceHit;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_DrawSettings
{
    /// Draw the GetSupport() function, used for convex collision detection
    public byte drawGetSupportFunction;

    /// When drawing the support function, also draw which direction mapped to a specific support point
    public byte drawSupportDirection;

    /// Draw the faces that were found colliding during collision detection
    public byte drawGetSupportingFace;

    /// Draw the shapes of all bodies
    public byte drawShape;

    /// When mDrawShape is true and this is true, the shapes will be drawn in wireframe instead of solid.
    public byte drawShapeWireframe;

    /// Coloring scheme to use for shapes
    public JPH_BodyManager_ShapeColor drawShapeColor;

    /// Draw a bounding box per body
    public byte drawBoundingBox;

    /// Draw the center of mass for each body
    public byte drawCenterOfMassTransform;

    /// Draw the world transform (which may differ from its center of mass) of each body
    public byte drawWorldTransform;

    /// Draw the velocity vector for each body
    public byte drawVelocity;

    /// Draw the mass and inertia (as the box equivalent) for each body
    public byte drawMassAndInertia;

    /// Draw stats regarding the sleeping algorithm of each body
    public byte drawSleepStats;

    /// Draw the vertices of soft bodies
    public byte drawSoftBodyVertices;

    /// Draw the velocities of the vertices of soft bodies
    public byte drawSoftBodyVertexVelocities;

    /// Draw the edge constraints of soft bodies
    public byte drawSoftBodyEdgeConstraints;

    /// Draw the bend constraints of soft bodies
    public byte drawSoftBodyBendConstraints;

    /// Draw the volume constraints of soft bodies
    public byte drawSoftBodyVolumeConstraints;

    /// Draw the skin constraints of soft bodies
    public byte drawSoftBodySkinConstraints;

    /// Draw the LRA constraints of soft bodies
    public byte drawSoftBodyLRAConstraints;

    /// Draw the predicted bounds of soft bodies
    public byte drawSoftBodyPredictedBounds;

    /// Coloring scheme to use for soft body constraints
    public JPH_SoftBodyConstraintColor drawSoftBodyConstraintColor;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_SupportingFace
{
    public uint count;
    public InlineJPH_Vec3x32 vertices;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_CollisionGroup
{
    public JPH_GroupFilter* groupFilter;
    public uint groupID;
    public uint subGroupID;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_CollisionEstimationResultImpulse
{
    public float contactImpulse;
    public float frictionImpulse1;
    public float frictionImpulse2;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_CollisionEstimationResult
{
    public JPH_Vec3 linearVelocity1;
    public JPH_Vec3 angularVelocity1;
    public JPH_Vec3 linearVelocity2;
    public JPH_Vec3 angularVelocity2;
    public JPH_Vec3 tangent1;
    public JPH_Vec3 tangent2;
    public uint impulseCount;
    public JPH_CollisionEstimationResultImpulse* impulses;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_ConstraintSettings
{
    public byte enabled;
    public uint constraintPriority;
    public uint numVelocityStepsOverride;
    public uint numPositionStepsOverride;
    public float drawConstraintSize;
    public ulong userData;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_FixedConstraintSettings
{
    public JPH_ConstraintSettings @base;
    public JPH_ConstraintSpace space;
    public byte autoDetectPoint;
    public JPH_Vec3 point1;
    public JPH_Vec3 axisX1;
    public JPH_Vec3 axisY1;
    public JPH_Vec3 point2;
    public JPH_Vec3 axisX2;
    public JPH_Vec3 axisY2;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_DistanceConstraintSettings
{
    public JPH_ConstraintSettings @base;
    public JPH_ConstraintSpace space;
    public JPH_Vec3 point1;
    public JPH_Vec3 point2;
    public float minDistance;
    public float maxDistance;
    public JPH_SpringSettings limitsSpringSettings;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_PointConstraintSettings
{
    public JPH_ConstraintSettings @base;
    public JPH_ConstraintSpace space;
    public JPH_Vec3 point1;
    public JPH_Vec3 point2;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_HingeConstraintSettings
{
    public JPH_ConstraintSettings @base;
    public JPH_ConstraintSpace space;
    public JPH_Vec3 point1;
    public JPH_Vec3 hingeAxis1;
    public JPH_Vec3 normalAxis1;
    public JPH_Vec3 point2;
    public JPH_Vec3 hingeAxis2;
    public JPH_Vec3 normalAxis2;
    public float limitsMin;
    public float limitsMax;
    public JPH_SpringSettings limitsSpringSettings;
    public float maxFrictionTorque;
    public JPH_MotorSettings motorSettings;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_SliderConstraintSettings
{
    public JPH_ConstraintSettings @base;
    public JPH_ConstraintSpace space;
    public byte autoDetectPoint;
    public JPH_Vec3 point1;
    public JPH_Vec3 sliderAxis1;
    public JPH_Vec3 normalAxis1;
    public JPH_Vec3 point2;
    public JPH_Vec3 sliderAxis2;
    public JPH_Vec3 normalAxis2;
    public float limitsMin;
    public float limitsMax;
    public JPH_SpringSettings limitsSpringSettings;
    public float maxFrictionForce;
    public JPH_MotorSettings motorSettings;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_ConeConstraintSettings
{
    public JPH_ConstraintSettings @base;
    public JPH_ConstraintSpace space;
    public JPH_Vec3 point1;
    public JPH_Vec3 twistAxis1;
    public JPH_Vec3 point2;
    public JPH_Vec3 twistAxis2;
    public float halfConeAngle;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_SwingTwistConstraintSettings
{
    public JPH_ConstraintSettings @base;
    public JPH_ConstraintSpace space;
    public JPH_Vec3 position1;
    public JPH_Vec3 twistAxis1;
    public JPH_Vec3 planeAxis1;
    public JPH_Vec3 position2;
    public JPH_Vec3 twistAxis2;
    public JPH_Vec3 planeAxis2;
    public JPH_SwingType swingType;
    public float normalHalfConeAngle;
    public float planeHalfConeAngle;
    public float twistMinAngle;
    public float twistMaxAngle;
    public float maxFrictionTorque;
    public JPH_MotorSettings swingMotorSettings;
    public JPH_MotorSettings twistMotorSettings;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_SixDOFConstraintSettings
{
    public JPH_ConstraintSettings @base;
    public JPH_ConstraintSpace space;
    public JPH_Vec3 position1;
    public JPH_Vec3 axisX1;
    public JPH_Vec3 axisY1;
    public JPH_Vec3 position2;
    public JPH_Vec3 axisX2;
    public JPH_Vec3 axisY2;
    public Inlinefloatx6 maxFriction;
    public JPH_SwingType swingType;
    public Inlinefloatx6 limitMin;
    public Inlinefloatx6 limitMax;
    public InlineJPH_SpringSettingsx3 limitsSpringSettings;
    public InlineJPH_MotorSettingsx6 motorSettings;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_GearConstraintSettings
{
    public JPH_ConstraintSettings @base;
    public JPH_ConstraintSpace space;
    public JPH_Vec3 hingeAxis1;
    public JPH_Vec3 hingeAxis2;
    public float ratio;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_BodyLockRead
{
    public JPH_BodyLockInterface* lockInterface;
    public JPH_SharedMutex* mutex;
    public JPH_Body* body;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_BodyLockWrite
{
    public JPH_BodyLockInterface* lockInterface;
    public JPH_SharedMutex* mutex;
    public JPH_Body* body;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_ExtendedUpdateSettings
{
    public JPH_Vec3 stickToFloorStepDown;
    public JPH_Vec3 walkStairsStepUp;
    public float walkStairsMinStepForward;
    public float walkStairsStepForwardTest;
    public float walkStairsCosAngleForwardContact;
    public JPH_Vec3 walkStairsStepDownExtra;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_CharacterBaseSettings
{
    public JPH_Vec3 up;
    public JPH_Plane supportingVolume;
    public float maxSlopeAngle;
    public byte enhancedInternalEdgeRemoval;
    public JPH_Shape* shape;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_CharacterSettings
{
    public JPH_CharacterBaseSettings @base;
    public uint layer;
    public float mass;
    public float friction;
    public float gravityFactor;
    public JPH_AllowedDOFs allowedDOFs;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_CharacterVirtualSettings
{
    public JPH_CharacterBaseSettings @base;
    public uint ID;
    public float mass;
    public float maxStrength;
    public JPH_Vec3 shapeOffset;
    public JPH_BackFaceMode backFaceMode;
    public float predictiveContactDistance;
    public uint maxCollisionIterations;
    public uint maxConstraintIterations;
    public float minTimeRemaining;
    public float collisionTolerance;
    public float characterPadding;
    public uint maxNumHits;
    public float hitReductionCosMaxAngle;
    public float penetrationRecoverySpeed;
    public JPH_Shape* innerBodyShape;
    public uint innerBodyIDOverride;
    public uint innerBodyLayer;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_CharacterContactSettings
{
    public byte canPushCharacter;
    public byte canReceiveImpulses;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_CharacterVirtualContact
{
    public ulong hash;
    public uint bodyB;
    public uint characterIDB;
    public uint subShapeIDB;
    public JPH_Vec3 position;
    public JPH_Vec3 linearVelocity;
    public JPH_Vec3 contactNormal;
    public JPH_Vec3 surfaceNormal;
    public float distance;
    public float fraction;
    public JPH_MotionType motionTypeB;
    public byte isSensorB;
    public JPH_CharacterVirtual* characterB;
    public ulong userData;
    public JPH_PhysicsMaterial* material;
    public byte hadCollision;
    public byte wasDiscarded;
    public byte canPushCharacter;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JobSystemThreadPoolConfig
{
    public uint maxJobs;
    public uint maxBarriers;
    public int numThreads;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_JobSystemConfig
{
    public void* context;
    public delegate* unmanaged[Cdecl]<void*, delegate* unmanaged[Cdecl]<void*, void>, void*, void> queueJob;
    public delegate* unmanaged[Cdecl]<void*, delegate* unmanaged[Cdecl]<void*, void>, void**, uint, void> queueJobs;
    public uint maxConcurrency;
    public uint maxBarriers;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_PhysicsSystemSettings
{
    public uint maxBodies;
    public uint numBodyMutexes;
    public uint maxBodyPairs;
    public uint maxContactConstraints;
    public uint _padding;
    public JPH_BroadPhaseLayerInterface* broadPhaseLayerInterface;
    public JPH_ObjectLayerPairFilter* objectLayerPairFilter;
    public JPH_ObjectVsBroadPhaseLayerFilter* objectVsBroadPhaseLayerFilter;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_PhysicsSettings
{
    public int maxInFlightBodyPairs;
    public int stepListenersBatchSize;
    public int stepListenerBatchesPerJob;
    public float baumgarte;
    public float speculativeContactDistance;
    public float penetrationSlop;
    public float linearCastThreshold;
    public float linearCastMaxPenetration;
    public float manifoldTolerance;
    public float maxPenetrationDistance;
    public float bodyPairCacheMaxDeltaPositionSq;
    public float bodyPairCacheCosMaxDeltaRotationDiv2;
    public float contactNormalCosMaxDeltaRotation;
    public float contactPointPreserveLambdaMaxDistSq;
    public uint numVelocitySteps;
    public uint numPositionSteps;
    public float minVelocityForRestitution;
    public float timeBeforeSleep;
    public float pointVelocitySleepThreshold;
    public byte deterministicSimulation;
    public byte constraintWarmStart;
    public byte useBodyPairContactCache;
    public byte useManifoldReduction;
    public byte useLargeIslandSplitter;
    public byte allowSleeping;
    public byte checkActiveEdges;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_PhysicsStepListenerContext
{
    public float deltaTime;
    public uint isFirstStep;
    public uint isLastStep;
    public JPH_PhysicsSystem* physicsSystem;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_PhysicsStepListener_Procs
{
    public delegate* unmanaged[Cdecl]<void*, JPH_PhysicsStepListenerContext*, void> OnStep;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_BroadPhaseLayerFilter_Procs
{
    public delegate* unmanaged[Cdecl]<void*, byte, byte> ShouldCollide;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_ObjectLayerFilter_Procs
{
    public delegate* unmanaged[Cdecl]<void*, uint, byte> ShouldCollide;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_BodyFilter_Procs
{
    public delegate* unmanaged[Cdecl]<void*, uint, byte> ShouldCollide;
    public delegate* unmanaged[Cdecl]<void*, JPH_Body*, byte> ShouldCollideLocked;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_ShapeFilter_Procs
{
    public delegate* unmanaged[Cdecl]<void*, JPH_Shape*, uint*, byte> ShouldCollide;
    public delegate* unmanaged[Cdecl]<void*, JPH_Shape*, uint*, JPH_Shape*, uint*, byte> ShouldCollide2;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_SimShapeFilter_Procs
{
    public delegate* unmanaged[Cdecl]<void*, JPH_Body*, JPH_Shape*, uint*, JPH_Body*, JPH_Shape*, uint*, byte> ShouldCollide;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_ContactListener_Procs
{
    public delegate* unmanaged[Cdecl]<void*, JPH_Body*, JPH_Body*, JPH_Vec3*, JPH_CollideShapeResult*, JPH_ValidateResult> OnContactValidate;
    public delegate* unmanaged[Cdecl]<void*, JPH_Body*, JPH_Body*, JPH_ContactManifold*, JPH_ContactSettings*, void> OnContactAdded;
    public delegate* unmanaged[Cdecl]<void*, JPH_Body*, JPH_Body*, JPH_ContactManifold*, JPH_ContactSettings*, void> OnContactPersisted;
    public delegate* unmanaged[Cdecl]<void*, JPH_SubShapeIDPair*, void> OnContactRemoved;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_BodyActivationListener_Procs
{
    public delegate* unmanaged[Cdecl]<void*, uint, ulong, void> OnBodyActivated;
    public delegate* unmanaged[Cdecl]<void*, uint, ulong, void> OnBodyDeactivated;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_BodyDrawFilter_Procs
{
    public delegate* unmanaged[Cdecl]<void*, JPH_Body*, byte> ShouldDraw;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_CharacterContactListener_Procs
{
    public delegate* unmanaged[Cdecl]<void*, JPH_CharacterVirtual*, JPH_Body*, JPH_Vec3*, JPH_Vec3*, void> OnAdjustBodyVelocity;
    public delegate* unmanaged[Cdecl]<void*, JPH_CharacterVirtual*, uint, uint, byte> OnContactValidate;
    public delegate* unmanaged[Cdecl]<void*, JPH_CharacterVirtual*, JPH_CharacterVirtual*, uint, byte> OnCharacterContactValidate;
    public delegate* unmanaged[Cdecl]<void*, JPH_CharacterVirtual*, uint, uint, JPH_Vec3*, JPH_Vec3*, JPH_CharacterContactSettings*, void> OnContactAdded;
    public delegate* unmanaged[Cdecl]<void*, JPH_CharacterVirtual*, uint, uint, JPH_Vec3*, JPH_Vec3*, JPH_CharacterContactSettings*, void> OnContactPersisted;
    public delegate* unmanaged[Cdecl]<void*, JPH_CharacterVirtual*, uint, uint, void> OnContactRemoved;
    public delegate* unmanaged[Cdecl]<void*, JPH_CharacterVirtual*, JPH_CharacterVirtual*, uint, JPH_Vec3*, JPH_Vec3*, JPH_CharacterContactSettings*, void> OnCharacterContactAdded;
    public delegate* unmanaged[Cdecl]<void*, JPH_CharacterVirtual*, JPH_CharacterVirtual*, uint, JPH_Vec3*, JPH_Vec3*, JPH_CharacterContactSettings*, void> OnCharacterContactPersisted;
    public delegate* unmanaged[Cdecl]<void*, JPH_CharacterVirtual*, uint, uint, void> OnCharacterContactRemoved;
    public delegate* unmanaged[Cdecl]<void*, JPH_CharacterVirtual*, uint, uint, JPH_Vec3*, JPH_Vec3*, JPH_Vec3*, JPH_PhysicsMaterial*, JPH_Vec3*, JPH_Vec3*, void> OnContactSolve;
    public delegate* unmanaged[Cdecl]<void*, JPH_CharacterVirtual*, JPH_CharacterVirtual*, uint, JPH_Vec3*, JPH_Vec3*, JPH_Vec3*, JPH_PhysicsMaterial*, JPH_Vec3*, JPH_Vec3*, void> OnCharacterContactSolve;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_CharacterVsCharacterCollision_Procs
{
    public delegate* unmanaged[Cdecl]<void*, JPH_CharacterVirtual*, JPH_Mat4*, JPH_CollideShapeSettings*, JPH_Vec3*, void> CollideCharacter;
    public delegate* unmanaged[Cdecl]<void*, JPH_CharacterVirtual*, JPH_Mat4*, JPH_Vec3*, JPH_ShapeCastSettings*, JPH_Vec3*, void> CastCharacter;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_DebugRenderer_Procs
{
    public delegate* unmanaged[Cdecl]<void*, JPH_Vec3*, JPH_Vec3*, uint, void> DrawLine;
    public delegate* unmanaged[Cdecl]<void*, JPH_Vec3*, JPH_Vec3*, JPH_Vec3*, uint, JPH_DebugRenderer_CastShadow, void> DrawTriangle;
    public delegate* unmanaged[Cdecl]<void*, JPH_Vec3*, byte*, uint, float, void> DrawText3D;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_SkeletonJoint
{
    public byte* name;
    public byte* parentName;
    public int parentJointIndex;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_VehicleAntiRollBar
{
    public int leftWheel;
    public int rightWheel;
    public float stiffness;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_VehicleConstraintSettings
{
    public JPH_ConstraintSettings @base;
    public JPH_Vec3 up;
    public JPH_Vec3 forward;
    public float maxPitchRollAngle;
    public uint wheelsCount;
    public JPH_WheelSettings** wheels;
    public uint antiRollBarsCount;
    public JPH_VehicleAntiRollBar* antiRollBars;
    public JPH_VehicleControllerSettings* controller;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_VehicleEngineSettings
{
    public float maxTorque;
    public float minRPM;
    public float maxRPM;
    public JPH_LinearCurve* normalizedTorque;
    public float inertia;
    public float angularDamping;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_VehicleDifferentialSettings
{
    public int leftWheel;
    public int rightWheel;
    public float differentialRatio;
    public float leftRightSplit;
    public float limitedSlipRatio;
    public float engineTorqueRatio;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct JPH_VehicleTrackSettings
{
    public uint drivenWheel;
    public uint* wheels;
    public uint wheelsCount;
    public float inertia;
    public float angularDamping;
    public float maxBrakeTorque;
    public float differentialRatio;
}

// ---- the entry points --------------------------------------------------------------

public static unsafe partial class JoltCNative
{
    private const string LibraryName = "joltc";

    [LibraryImport(LibraryName)]
    public static partial JPH_JobSystem* JPH_JobSystemThreadPool_Create(JobSystemThreadPoolConfig* config);

    [LibraryImport(LibraryName)]
    public static partial JPH_JobSystem* JPH_JobSystemCallback_Create(JPH_JobSystemConfig* config);

    [LibraryImport(LibraryName)]
    public static partial void JPH_JobSystem_Destroy(JPH_JobSystem* jobSystem);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Init();

    [LibraryImport(LibraryName)]
    public static partial void JPH_Shutdown();

    [LibraryImport(LibraryName)]
    public static partial void JPH_SetTraceHandler(delegate* unmanaged[Cdecl]<byte*, void> handler);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SetAssertFailureHandler(delegate* unmanaged[Cdecl]<byte*, byte*, byte*, uint, byte> handler);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CollideShapeResult_FreeMembers(JPH_CollideShapeResult* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CollisionEstimationResult_FreeMembers(JPH_CollisionEstimationResult* result);

    [LibraryImport(LibraryName)]
    public static partial JPH_BroadPhaseLayerInterface* JPH_BroadPhaseLayerInterfaceMask_Create(uint numBroadPhaseLayers);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BroadPhaseLayerInterfaceMask_ConfigureLayer(JPH_BroadPhaseLayerInterface* bpInterface, byte broadPhaseLayer, uint groupsToInclude, uint groupsToExclude);

    [LibraryImport(LibraryName)]
    public static partial JPH_BroadPhaseLayerInterface* JPH_BroadPhaseLayerInterfaceTable_Create(uint numObjectLayers, uint numBroadPhaseLayers);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BroadPhaseLayerInterfaceTable_MapObjectToBroadPhaseLayer(JPH_BroadPhaseLayerInterface* bpInterface, uint objectLayer, byte broadPhaseLayer);

    [LibraryImport(LibraryName)]
    public static partial JPH_ObjectLayerPairFilter* JPH_ObjectLayerPairFilterMask_Create();

    [LibraryImport(LibraryName)]
    public static partial uint JPH_ObjectLayerPairFilterMask_GetObjectLayer(uint group, uint mask);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_ObjectLayerPairFilterMask_GetGroup(uint layer);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_ObjectLayerPairFilterMask_GetMask(uint layer);

    [LibraryImport(LibraryName)]
    public static partial JPH_ObjectLayerPairFilter* JPH_ObjectLayerPairFilterTable_Create(uint numObjectLayers);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ObjectLayerPairFilterTable_DisableCollision(JPH_ObjectLayerPairFilter* objectFilter, uint layer1, uint layer2);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ObjectLayerPairFilterTable_EnableCollision(JPH_ObjectLayerPairFilter* objectFilter, uint layer1, uint layer2);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_ObjectLayerPairFilterTable_ShouldCollide(JPH_ObjectLayerPairFilter* objectFilter, uint layer1, uint layer2);

    [LibraryImport(LibraryName)]
    public static partial JPH_ObjectVsBroadPhaseLayerFilter* JPH_ObjectVsBroadPhaseLayerFilterMask_Create(JPH_BroadPhaseLayerInterface* broadPhaseLayerInterface);

    [LibraryImport(LibraryName)]
    public static partial JPH_ObjectVsBroadPhaseLayerFilter* JPH_ObjectVsBroadPhaseLayerFilterTable_Create(JPH_BroadPhaseLayerInterface* broadPhaseLayerInterface, uint numBroadPhaseLayers, JPH_ObjectLayerPairFilter* objectLayerPairFilter, uint numObjectLayers);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DrawSettings_InitDefault(JPH_DrawSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_PhysicsSystem* JPH_PhysicsSystem_Create(JPH_PhysicsSystemSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_Destroy(JPH_PhysicsSystem* system);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_SetPhysicsSettings(JPH_PhysicsSystem* system, JPH_PhysicsSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_GetPhysicsSettings(JPH_PhysicsSystem* system, JPH_PhysicsSettings* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_OptimizeBroadPhase(JPH_PhysicsSystem* system);

    [LibraryImport(LibraryName)]
    public static partial JPH_PhysicsUpdateError JPH_PhysicsSystem_Update(JPH_PhysicsSystem* system, float deltaTime, int collisionSteps, JPH_JobSystem* jobSystem);

    [LibraryImport(LibraryName)]
    public static partial JPH_BodyInterface* JPH_PhysicsSystem_GetBodyInterface(JPH_PhysicsSystem* system);

    [LibraryImport(LibraryName)]
    public static partial JPH_BodyInterface* JPH_PhysicsSystem_GetBodyInterfaceNoLock(JPH_PhysicsSystem* system);

    [LibraryImport(LibraryName)]
    public static partial JPH_BodyLockInterface* JPH_PhysicsSystem_GetBodyLockInterface(JPH_PhysicsSystem* system);

    [LibraryImport(LibraryName)]
    public static partial JPH_BodyLockInterface* JPH_PhysicsSystem_GetBodyLockInterfaceNoLock(JPH_PhysicsSystem* system);

    [LibraryImport(LibraryName)]
    public static partial JPH_BroadPhaseQuery* JPH_PhysicsSystem_GetBroadPhaseQuery(JPH_PhysicsSystem* system);

    [LibraryImport(LibraryName)]
    public static partial JPH_NarrowPhaseQuery* JPH_PhysicsSystem_GetNarrowPhaseQuery(JPH_PhysicsSystem* system);

    [LibraryImport(LibraryName)]
    public static partial JPH_NarrowPhaseQuery* JPH_PhysicsSystem_GetNarrowPhaseQueryNoLock(JPH_PhysicsSystem* system);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_SetContactListener(JPH_PhysicsSystem* system, JPH_ContactListener* listener);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_SetBodyActivationListener(JPH_PhysicsSystem* system, JPH_BodyActivationListener* listener);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_SetSimShapeFilter(JPH_PhysicsSystem* system, JPH_SimShapeFilter* filter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_PhysicsSystem_WereBodiesInContact(JPH_PhysicsSystem* system, uint body1, uint body2);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_PhysicsSystem_GetNumBodies(JPH_PhysicsSystem* system);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_PhysicsSystem_GetNumActiveBodies(JPH_PhysicsSystem* system, JPH_BodyType type);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_PhysicsSystem_GetMaxBodies(JPH_PhysicsSystem* system);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_PhysicsSystem_GetNumConstraints(JPH_PhysicsSystem* system);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_SetGravity(JPH_PhysicsSystem* system, JPH_Vec3* value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_GetGravity(JPH_PhysicsSystem* system, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_AddConstraint(JPH_PhysicsSystem* system, JPH_Constraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_RemoveConstraint(JPH_PhysicsSystem* system, JPH_Constraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_AddConstraints(JPH_PhysicsSystem* system, JPH_Constraint** constraints, uint count);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_RemoveConstraints(JPH_PhysicsSystem* system, JPH_Constraint** constraints, uint count);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_AddStepListener(JPH_PhysicsSystem* system, JPH_PhysicsStepListener* listener);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_RemoveStepListener(JPH_PhysicsSystem* system, JPH_PhysicsStepListener* listener);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_GetBodies(JPH_PhysicsSystem* system, uint* ids, uint count);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_GetConstraints(JPH_PhysicsSystem* system, JPH_Constraint** constraints, uint count);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_ActivateBodiesInAABox(JPH_PhysicsSystem* system, JPH_AABox* box, uint layer);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_DrawBodies(JPH_PhysicsSystem* system, JPH_DrawSettings* settings, JPH_DebugRenderer* renderer, JPH_BodyDrawFilter* bodyFilter);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_DrawConstraints(JPH_PhysicsSystem* system, JPH_DebugRenderer* renderer);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_DrawConstraintLimits(JPH_PhysicsSystem* system, JPH_DebugRenderer* renderer);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsSystem_DrawConstraintReferenceFrame(JPH_PhysicsSystem* system, JPH_DebugRenderer* renderer);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsStepListener_SetProcs(JPH_PhysicsStepListener_Procs* procs);

    [LibraryImport(LibraryName)]
    public static partial JPH_PhysicsStepListener* JPH_PhysicsStepListener_Create(void* userData);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsStepListener_Destroy(JPH_PhysicsStepListener* listener);

    [LibraryImport(LibraryName)]
    public static partial float JPH_Math_Sin(float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_Math_Cos(float value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_FromTo(JPH_Vec3* from, JPH_Vec3* to, JPH_Quat* quat);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_GetAxisAngle(JPH_Quat* quat, JPH_Vec3* outAxis, float* outAngle);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_GetEulerAngles(JPH_Quat* quat, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_RotateAxisX(JPH_Quat* quat, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_RotateAxisY(JPH_Quat* quat, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_RotateAxisZ(JPH_Quat* quat, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_Inversed(JPH_Quat* quat, JPH_Quat* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_GetPerpendicular(JPH_Quat* quat, JPH_Quat* result);

    [LibraryImport(LibraryName)]
    public static partial float JPH_Quat_GetRotationAngle(JPH_Quat* quat, JPH_Vec3* axis);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_FromEulerAngles(JPH_Vec3* angles, JPH_Quat* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_Add(JPH_Quat* q1, JPH_Quat* q2, JPH_Quat* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_Subtract(JPH_Quat* q1, JPH_Quat* q2, JPH_Quat* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_Multiply(JPH_Quat* q1, JPH_Quat* q2, JPH_Quat* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_MultiplyScalar(JPH_Quat* q, float scalar, JPH_Quat* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_DivideScalar(JPH_Quat* q, float scalar, JPH_Quat* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_Dot(JPH_Quat* q1, JPH_Quat* q2, float* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_Conjugated(JPH_Quat* quat, JPH_Quat* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_GetTwist(JPH_Quat* quat, JPH_Vec3* axis, JPH_Quat* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_GetSwingTwist(JPH_Quat* quat, JPH_Quat* outSwing, JPH_Quat* outTwist);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_Lerp(JPH_Quat* from, JPH_Quat* to, float fraction, JPH_Quat* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_Slerp(JPH_Quat* from, JPH_Quat* to, float fraction, JPH_Quat* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_Rotate(JPH_Quat* quat, JPH_Vec3* vec, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Quat_InverseRotate(JPH_Quat* quat, JPH_Vec3* vec, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Vec3_AxisX(JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Vec3_AxisY(JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Vec3_AxisZ(JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Vec3_IsClose(JPH_Vec3* v1, JPH_Vec3* v2, float maxDistSq);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Vec3_IsNearZero(JPH_Vec3* v, float maxDistSq);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Vec3_IsNormalized(JPH_Vec3* v, float tolerance);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Vec3_IsNaN(JPH_Vec3* v);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Vec3_Negate(JPH_Vec3* v, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Vec3_Normalized(JPH_Vec3* v, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Vec3_Cross(JPH_Vec3* v1, JPH_Vec3* v2, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Vec3_Abs(JPH_Vec3* v, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial float JPH_Vec3_Length(JPH_Vec3* v);

    [LibraryImport(LibraryName)]
    public static partial float JPH_Vec3_LengthSquared(JPH_Vec3* v);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Vec3_DotProduct(JPH_Vec3* v1, JPH_Vec3* v2, float* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Vec3_Normalize(JPH_Vec3* v, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Vec3_Add(JPH_Vec3* v1, JPH_Vec3* v2, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Vec3_Subtract(JPH_Vec3* v1, JPH_Vec3* v2, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Vec3_Multiply(JPH_Vec3* v1, JPH_Vec3* v2, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Vec3_MultiplyScalar(JPH_Vec3* v, float scalar, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Vec3_MultiplyMatrix(JPH_Mat4* left, JPH_Vec3* right, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Vec3_Divide(JPH_Vec3* v1, JPH_Vec3* v2, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Vec3_DivideScalar(JPH_Vec3* v, float scalar, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Mat4_Add(JPH_Mat4* m1, JPH_Mat4* m2, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Mat4_Subtract(JPH_Mat4* m1, JPH_Mat4* m2, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Mat4_Multiply(JPH_Mat4* m1, JPH_Mat4* m2, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Mat4_MultiplyScalar(JPH_Mat4* m, float scalar, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Mat4_Zero(JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Mat4_Identity(JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Mat4_Rotation(JPH_Mat4* result, JPH_Quat* rotation);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Mat4_Rotation2(JPH_Mat4* result, JPH_Vec3* axis, float angle);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Mat4_Translation(JPH_Mat4* result, JPH_Vec3* translation);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Mat4_RotationTranslation(JPH_Mat4* result, JPH_Quat* rotation, JPH_Vec3* translation);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Mat4_InverseRotationTranslation(JPH_Mat4* result, JPH_Quat* rotation, JPH_Vec3* translation);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Mat4_Scale(JPH_Mat4* result, JPH_Vec3* scale);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Mat4_Transposed(JPH_Mat4* m, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Mat4_Inversed(JPH_Mat4* matrix, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Mat4_GetAxisX(JPH_Mat4* matrix, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Mat4_GetAxisY(JPH_Mat4* matrix, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Mat4_GetAxisZ(JPH_Mat4* matrix, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Mat4_GetTranslation(JPH_Mat4* matrix, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Mat4_GetQuaternion(JPH_Mat4* matrix, JPH_Quat* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RMat4_Zero(JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RMat4_Identity(JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RMat4_Rotation(JPH_Mat4* result, JPH_Quat* rotation);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RMat4_Translation(JPH_Mat4* result, JPH_Vec3* translation);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RMat4_RotationTranslation(JPH_Mat4* result, JPH_Quat* rotation, JPH_Vec3* translation);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RMat4_InverseRotationTranslation(JPH_Mat4* result, JPH_Quat* rotation, JPH_Vec3* translation);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RMat4_Scale(JPH_Mat4* result, JPH_Vec3* scale);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RMat4_Inversed(JPH_Mat4* m, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial JPH_PhysicsMaterial* JPH_PhysicsMaterial_Create(byte* name, uint color);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PhysicsMaterial_Destroy(JPH_PhysicsMaterial* material);

    [LibraryImport(LibraryName)]
    public static partial byte* JPH_PhysicsMaterial_GetDebugName(JPH_PhysicsMaterial* material);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_PhysicsMaterial_GetDebugColor(JPH_PhysicsMaterial* material);

    [LibraryImport(LibraryName)]
    public static partial void JPH_GroupFilter_Destroy(JPH_GroupFilter* groupFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_GroupFilter_CanCollide(JPH_GroupFilter* groupFilter, JPH_CollisionGroup* group1, JPH_CollisionGroup* group2);

    [LibraryImport(LibraryName)]
    public static partial JPH_GroupFilterTable* JPH_GroupFilterTable_Create(uint numSubGroups);

    [LibraryImport(LibraryName)]
    public static partial void JPH_GroupFilterTable_DisableCollision(JPH_GroupFilterTable* table, uint subGroup1, uint subGroup2);

    [LibraryImport(LibraryName)]
    public static partial void JPH_GroupFilterTable_EnableCollision(JPH_GroupFilterTable* table, uint subGroup1, uint subGroup2);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_GroupFilterTable_IsCollisionEnabled(JPH_GroupFilterTable* table, uint subGroup1, uint subGroup2);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ShapeSettings_Destroy(JPH_ShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial ulong JPH_ShapeSettings_GetUserData(JPH_ShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ShapeSettings_SetUserData(JPH_ShapeSettings* settings, ulong userData);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Shape_Draw(JPH_Shape* shape, JPH_DebugRenderer* renderer, JPH_Mat4* centerOfMassTransform, JPH_Vec3* scale, uint color, byte useMaterialColors, byte drawWireframe);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Shape_Destroy(JPH_Shape* shape);

    [LibraryImport(LibraryName)]
    public static partial JPH_ShapeType JPH_Shape_GetType(JPH_Shape* shape);

    [LibraryImport(LibraryName)]
    public static partial JPH_ShapeSubType JPH_Shape_GetSubType(JPH_Shape* shape);

    [LibraryImport(LibraryName)]
    public static partial ulong JPH_Shape_GetUserData(JPH_Shape* shape);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Shape_SetUserData(JPH_Shape* shape, ulong userData);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Shape_MustBeStatic(JPH_Shape* shape);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Shape_GetCenterOfMass(JPH_Shape* shape, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Shape_GetLocalBounds(JPH_Shape* shape, JPH_AABox* result);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_Shape_GetSubShapeIDBitsRecursive(JPH_Shape* shape);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Shape_GetWorldSpaceBounds(JPH_Shape* shape, JPH_Mat4* centerOfMassTransform, JPH_Vec3* scale, JPH_AABox* result);

    [LibraryImport(LibraryName)]
    public static partial float JPH_Shape_GetInnerRadius(JPH_Shape* shape);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Shape_GetMassProperties(JPH_Shape* shape, JPH_MassProperties* result);

    [LibraryImport(LibraryName)]
    public static partial JPH_Shape* JPH_Shape_GetLeafShape(JPH_Shape* shape, uint subShapeID, uint* remainder);

    [LibraryImport(LibraryName)]
    public static partial JPH_PhysicsMaterial* JPH_Shape_GetMaterial(JPH_Shape* shape, uint subShapeID);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Shape_GetSurfaceNormal(JPH_Shape* shape, uint subShapeID, JPH_Vec3* localPosition, JPH_Vec3* normal);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Shape_GetSupportingFace(JPH_Shape* shape, uint subShapeID, JPH_Vec3* direction, JPH_Vec3* scale, JPH_Mat4* centerOfMassTransform, JPH_SupportingFace* outVertices);

    [LibraryImport(LibraryName)]
    public static partial float JPH_Shape_GetVolume(JPH_Shape* shape);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Shape_IsValidScale(JPH_Shape* shape, JPH_Vec3* scale);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Shape_MakeScaleValid(JPH_Shape* shape, JPH_Vec3* scale, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial JPH_Shape* JPH_Shape_ScaleShape(JPH_Shape* shape, JPH_Vec3* scale);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Shape_CastRay(JPH_Shape* shape, JPH_Vec3* origin, JPH_Vec3* direction, JPH_RayCastResult* hit);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Shape_CastRay2(JPH_Shape* shape, JPH_Vec3* origin, JPH_Vec3* direction, JPH_RayCastSettings* rayCastSettings, JPH_CollisionCollectorType collectorType, delegate* unmanaged[Cdecl]<void*, JPH_RayCastResult*, void> callback, void* userData, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Shape_CollidePoint(JPH_Shape* shape, JPH_Vec3* point, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Shape_CollidePoint2(JPH_Shape* shape, JPH_Vec3* point, JPH_CollisionCollectorType collectorType, delegate* unmanaged[Cdecl]<void*, JPH_CollidePointResult*, void> callback, void* userData, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial float JPH_ConvexShapeSettings_GetDensity(JPH_ConvexShapeSettings* shape);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ConvexShapeSettings_SetDensity(JPH_ConvexShapeSettings* shape, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_ConvexShape_GetDensity(JPH_ConvexShape* shape);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ConvexShape_SetDensity(JPH_ConvexShape* shape, float inDensity);

    [LibraryImport(LibraryName)]
    public static partial JPH_BoxShapeSettings* JPH_BoxShapeSettings_Create(JPH_Vec3* halfExtent, float convexRadius);

    [LibraryImport(LibraryName)]
    public static partial JPH_BoxShape* JPH_BoxShapeSettings_CreateShape(JPH_BoxShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_BoxShape* JPH_BoxShape_Create(JPH_Vec3* halfExtent, float convexRadius);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BoxShape_GetHalfExtent(JPH_BoxShape* shape, JPH_Vec3* halfExtent);

    [LibraryImport(LibraryName)]
    public static partial float JPH_BoxShape_GetConvexRadius(JPH_BoxShape* shape);

    [LibraryImport(LibraryName)]
    public static partial JPH_SphereShapeSettings* JPH_SphereShapeSettings_Create(float radius);

    [LibraryImport(LibraryName)]
    public static partial JPH_SphereShape* JPH_SphereShapeSettings_CreateShape(JPH_SphereShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial float JPH_SphereShapeSettings_GetRadius(JPH_SphereShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SphereShapeSettings_SetRadius(JPH_SphereShapeSettings* settings, float radius);

    [LibraryImport(LibraryName)]
    public static partial JPH_SphereShape* JPH_SphereShape_Create(float radius);

    [LibraryImport(LibraryName)]
    public static partial float JPH_SphereShape_GetRadius(JPH_SphereShape* shape);

    [LibraryImport(LibraryName)]
    public static partial JPH_PlaneShapeSettings* JPH_PlaneShapeSettings_Create(JPH_Plane* plane, JPH_PhysicsMaterial* material, float halfExtent);

    [LibraryImport(LibraryName)]
    public static partial JPH_PlaneShape* JPH_PlaneShapeSettings_CreateShape(JPH_PlaneShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_PlaneShape* JPH_PlaneShape_Create(JPH_Plane* plane, JPH_PhysicsMaterial* material, float halfExtent);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PlaneShape_GetPlane(JPH_PlaneShape* shape, JPH_Plane* result);

    [LibraryImport(LibraryName)]
    public static partial float JPH_PlaneShape_GetHalfExtent(JPH_PlaneShape* shape);

    [LibraryImport(LibraryName)]
    public static partial JPH_TriangleShapeSettings* JPH_TriangleShapeSettings_Create(JPH_Vec3* v1, JPH_Vec3* v2, JPH_Vec3* v3, float convexRadius);

    [LibraryImport(LibraryName)]
    public static partial JPH_TriangleShape* JPH_TriangleShapeSettings_CreateShape(JPH_TriangleShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_TriangleShape* JPH_TriangleShape_Create(JPH_Vec3* v1, JPH_Vec3* v2, JPH_Vec3* v3, float convexRadius);

    [LibraryImport(LibraryName)]
    public static partial float JPH_TriangleShape_GetConvexRadius(JPH_TriangleShape* shape);

    [LibraryImport(LibraryName)]
    public static partial void JPH_TriangleShape_GetVertex1(JPH_TriangleShape* shape, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_TriangleShape_GetVertex2(JPH_TriangleShape* shape, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_TriangleShape_GetVertex3(JPH_TriangleShape* shape, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial JPH_CapsuleShapeSettings* JPH_CapsuleShapeSettings_Create(float halfHeightOfCylinder, float radius);

    [LibraryImport(LibraryName)]
    public static partial JPH_CapsuleShape* JPH_CapsuleShapeSettings_CreateShape(JPH_CapsuleShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_CapsuleShape* JPH_CapsuleShape_Create(float halfHeightOfCylinder, float radius);

    [LibraryImport(LibraryName)]
    public static partial float JPH_CapsuleShape_GetRadius(JPH_CapsuleShape* shape);

    [LibraryImport(LibraryName)]
    public static partial float JPH_CapsuleShape_GetHalfHeightOfCylinder(JPH_CapsuleShape* shape);

    [LibraryImport(LibraryName)]
    public static partial JPH_CylinderShapeSettings* JPH_CylinderShapeSettings_Create(float halfHeight, float radius, float convexRadius);

    [LibraryImport(LibraryName)]
    public static partial JPH_CylinderShape* JPH_CylinderShapeSettings_CreateShape(JPH_CylinderShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_CylinderShape* JPH_CylinderShape_Create(float halfHeight, float radius);

    [LibraryImport(LibraryName)]
    public static partial float JPH_CylinderShape_GetRadius(JPH_CylinderShape* shape);

    [LibraryImport(LibraryName)]
    public static partial float JPH_CylinderShape_GetHalfHeight(JPH_CylinderShape* shape);

    [LibraryImport(LibraryName)]
    public static partial JPH_TaperedCylinderShapeSettings* JPH_TaperedCylinderShapeSettings_Create(float halfHeightOfTaperedCylinder, float topRadius, float bottomRadius, float convexRadius, JPH_PhysicsMaterial* material);

    [LibraryImport(LibraryName)]
    public static partial JPH_TaperedCylinderShape* JPH_TaperedCylinderShapeSettings_CreateShape(JPH_TaperedCylinderShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial float JPH_TaperedCylinderShape_GetTopRadius(JPH_TaperedCylinderShape* shape);

    [LibraryImport(LibraryName)]
    public static partial float JPH_TaperedCylinderShape_GetBottomRadius(JPH_TaperedCylinderShape* shape);

    [LibraryImport(LibraryName)]
    public static partial float JPH_TaperedCylinderShape_GetConvexRadius(JPH_TaperedCylinderShape* shape);

    [LibraryImport(LibraryName)]
    public static partial float JPH_TaperedCylinderShape_GetHalfHeight(JPH_TaperedCylinderShape* shape);

    [LibraryImport(LibraryName)]
    public static partial JPH_ConvexHullShapeSettings* JPH_ConvexHullShapeSettings_Create(JPH_Vec3* points, uint pointsCount, float maxConvexRadius);

    [LibraryImport(LibraryName)]
    public static partial JPH_ConvexHullShape* JPH_ConvexHullShapeSettings_CreateShape(JPH_ConvexHullShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_ConvexHullShape_GetNumPoints(JPH_ConvexHullShape* shape);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ConvexHullShape_GetPoint(JPH_ConvexHullShape* shape, uint index, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_ConvexHullShape_GetNumFaces(JPH_ConvexHullShape* shape);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_ConvexHullShape_GetNumVerticesInFace(JPH_ConvexHullShape* shape, uint faceIndex);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_ConvexHullShape_GetFaceVertices(JPH_ConvexHullShape* shape, uint faceIndex, uint maxVertices, uint* vertices);

    [LibraryImport(LibraryName)]
    public static partial JPH_MeshShapeSettings* JPH_MeshShapeSettings_Create(JPH_Triangle* triangles, uint triangleCount);

    [LibraryImport(LibraryName)]
    public static partial JPH_MeshShapeSettings* JPH_MeshShapeSettings_Create2(JPH_Vec3* vertices, uint verticesCount, JPH_IndexedTriangle* triangles, uint triangleCount);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_MeshShapeSettings_GetMaxTrianglesPerLeaf(JPH_MeshShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MeshShapeSettings_SetMaxTrianglesPerLeaf(JPH_MeshShapeSettings* settings, uint value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_MeshShapeSettings_GetActiveEdgeCosThresholdAngle(JPH_MeshShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MeshShapeSettings_SetActiveEdgeCosThresholdAngle(JPH_MeshShapeSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_MeshShapeSettings_GetPerTriangleUserData(JPH_MeshShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MeshShapeSettings_SetPerTriangleUserData(JPH_MeshShapeSettings* settings, byte value);

    [LibraryImport(LibraryName)]
    public static partial JPH_Mesh_Shape_BuildQuality JPH_MeshShapeSettings_GetBuildQuality(JPH_MeshShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MeshShapeSettings_SetBuildQuality(JPH_MeshShapeSettings* settings, JPH_Mesh_Shape_BuildQuality value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MeshShapeSettings_Sanitize(JPH_MeshShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_MeshShape* JPH_MeshShapeSettings_CreateShape(JPH_MeshShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_MeshShape_GetTriangleUserData(JPH_MeshShape* shape, uint id);

    [LibraryImport(LibraryName)]
    public static partial JPH_HeightFieldShapeSettings* JPH_HeightFieldShapeSettings_Create(float* samples, JPH_Vec3* offset, JPH_Vec3* scale, uint sampleCount, byte* materialIndices);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HeightFieldShapeSettings_DetermineMinAndMaxSample(JPH_HeightFieldShapeSettings* settings, float* pOutMinValue, float* pOutMaxValue, float* pOutQuantizationScale);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_HeightFieldShapeSettings_CalculateBitsPerSampleForError(JPH_HeightFieldShapeSettings* settings, float maxError);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HeightFieldShapeSettings_GetOffset(JPH_HeightFieldShapeSettings* shape, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HeightFieldShapeSettings_SetOffset(JPH_HeightFieldShapeSettings* settings, JPH_Vec3* value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HeightFieldShapeSettings_GetScale(JPH_HeightFieldShapeSettings* shape, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HeightFieldShapeSettings_SetScale(JPH_HeightFieldShapeSettings* settings, JPH_Vec3* value);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_HeightFieldShapeSettings_GetSampleCount(JPH_HeightFieldShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HeightFieldShapeSettings_SetSampleCount(JPH_HeightFieldShapeSettings* settings, uint value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_HeightFieldShapeSettings_GetMinHeightValue(JPH_HeightFieldShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HeightFieldShapeSettings_SetMinHeightValue(JPH_HeightFieldShapeSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_HeightFieldShapeSettings_GetMaxHeightValue(JPH_HeightFieldShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HeightFieldShapeSettings_SetMaxHeightValue(JPH_HeightFieldShapeSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_HeightFieldShapeSettings_GetBlockSize(JPH_HeightFieldShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HeightFieldShapeSettings_SetBlockSize(JPH_HeightFieldShapeSettings* settings, uint value);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_HeightFieldShapeSettings_GetBitsPerSample(JPH_HeightFieldShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HeightFieldShapeSettings_SetBitsPerSample(JPH_HeightFieldShapeSettings* settings, uint value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_HeightFieldShapeSettings_GetActiveEdgeCosThresholdAngle(JPH_HeightFieldShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HeightFieldShapeSettings_SetActiveEdgeCosThresholdAngle(JPH_HeightFieldShapeSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial JPH_HeightFieldShape* JPH_HeightFieldShapeSettings_CreateShape(JPH_HeightFieldShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_HeightFieldShape_GetSampleCount(JPH_HeightFieldShape* shape);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_HeightFieldShape_GetBlockSize(JPH_HeightFieldShape* shape);

    [LibraryImport(LibraryName)]
    public static partial JPH_PhysicsMaterial* JPH_HeightFieldShape_GetMaterial(JPH_HeightFieldShape* shape, uint x, uint y);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HeightFieldShape_GetPosition(JPH_HeightFieldShape* shape, uint x, uint y, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_HeightFieldShape_IsNoCollision(JPH_HeightFieldShape* shape, uint x, uint y);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_HeightFieldShape_ProjectOntoSurface(JPH_HeightFieldShape* shape, JPH_Vec3* localPosition, JPH_Vec3* outSurfacePosition, uint* outSubShapeID);

    [LibraryImport(LibraryName)]
    public static partial float JPH_HeightFieldShape_GetMinHeightValue(JPH_HeightFieldShape* shape);

    [LibraryImport(LibraryName)]
    public static partial float JPH_HeightFieldShape_GetMaxHeightValue(JPH_HeightFieldShape* shape);

    [LibraryImport(LibraryName)]
    public static partial JPH_TaperedCapsuleShapeSettings* JPH_TaperedCapsuleShapeSettings_Create(float halfHeightOfTaperedCylinder, float topRadius, float bottomRadius);

    [LibraryImport(LibraryName)]
    public static partial JPH_TaperedCapsuleShape* JPH_TaperedCapsuleShapeSettings_CreateShape(JPH_TaperedCapsuleShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial float JPH_TaperedCapsuleShape_GetTopRadius(JPH_TaperedCapsuleShape* shape);

    [LibraryImport(LibraryName)]
    public static partial float JPH_TaperedCapsuleShape_GetBottomRadius(JPH_TaperedCapsuleShape* shape);

    [LibraryImport(LibraryName)]
    public static partial float JPH_TaperedCapsuleShape_GetHalfHeight(JPH_TaperedCapsuleShape* shape);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CompoundShapeSettings_AddShape(JPH_CompoundShapeSettings* settings, JPH_Vec3* position, JPH_Quat* rotation, JPH_ShapeSettings* shapeSettings, uint userData);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CompoundShapeSettings_AddShape2(JPH_CompoundShapeSettings* settings, JPH_Vec3* position, JPH_Quat* rotation, JPH_Shape* shape, uint userData);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_CompoundShape_GetNumSubShapes(JPH_CompoundShape* shape);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CompoundShape_GetSubShape(JPH_CompoundShape* shape, uint index, JPH_Shape** subShape, JPH_Vec3* positionCOM, JPH_Quat* rotation, uint* userData);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_CompoundShape_GetSubShapeIndexFromID(JPH_CompoundShape* shape, uint id, uint* remainder);

    [LibraryImport(LibraryName)]
    public static partial JPH_StaticCompoundShapeSettings* JPH_StaticCompoundShapeSettings_Create();

    [LibraryImport(LibraryName)]
    public static partial JPH_StaticCompoundShape* JPH_StaticCompoundShape_Create(JPH_StaticCompoundShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_MutableCompoundShapeSettings* JPH_MutableCompoundShapeSettings_Create();

    [LibraryImport(LibraryName)]
    public static partial JPH_MutableCompoundShape* JPH_MutableCompoundShape_Create(JPH_MutableCompoundShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_MutableCompoundShape_AddShape(JPH_MutableCompoundShape* shape, JPH_Vec3* position, JPH_Quat* rotation, JPH_Shape* child, uint userData, uint index);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MutableCompoundShape_RemoveShape(JPH_MutableCompoundShape* shape, uint index);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MutableCompoundShape_ModifyShape(JPH_MutableCompoundShape* shape, uint index, JPH_Vec3* position, JPH_Quat* rotation);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MutableCompoundShape_ModifyShape2(JPH_MutableCompoundShape* shape, uint index, JPH_Vec3* position, JPH_Quat* rotation, JPH_Shape* newShape);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MutableCompoundShape_AdjustCenterOfMass(JPH_MutableCompoundShape* shape);

    [LibraryImport(LibraryName)]
    public static partial JPH_Shape* JPH_DecoratedShape_GetInnerShape(JPH_DecoratedShape* shape);

    [LibraryImport(LibraryName)]
    public static partial JPH_RotatedTranslatedShapeSettings* JPH_RotatedTranslatedShapeSettings_Create(JPH_Vec3* position, JPH_Quat* rotation, JPH_ShapeSettings* shapeSettings);

    [LibraryImport(LibraryName)]
    public static partial JPH_RotatedTranslatedShapeSettings* JPH_RotatedTranslatedShapeSettings_Create2(JPH_Vec3* position, JPH_Quat* rotation, JPH_Shape* shape);

    [LibraryImport(LibraryName)]
    public static partial JPH_RotatedTranslatedShape* JPH_RotatedTranslatedShapeSettings_CreateShape(JPH_RotatedTranslatedShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_RotatedTranslatedShape* JPH_RotatedTranslatedShape_Create(JPH_Vec3* position, JPH_Quat* rotation, JPH_Shape* shape);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RotatedTranslatedShape_GetPosition(JPH_RotatedTranslatedShape* shape, JPH_Vec3* position);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RotatedTranslatedShape_GetRotation(JPH_RotatedTranslatedShape* shape, JPH_Quat* rotation);

    [LibraryImport(LibraryName)]
    public static partial JPH_ScaledShapeSettings* JPH_ScaledShapeSettings_Create(JPH_ShapeSettings* shapeSettings, JPH_Vec3* scale);

    [LibraryImport(LibraryName)]
    public static partial JPH_ScaledShapeSettings* JPH_ScaledShapeSettings_Create2(JPH_Shape* shape, JPH_Vec3* scale);

    [LibraryImport(LibraryName)]
    public static partial JPH_ScaledShape* JPH_ScaledShapeSettings_CreateShape(JPH_ScaledShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_ScaledShape* JPH_ScaledShape_Create(JPH_Shape* shape, JPH_Vec3* scale);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ScaledShape_GetScale(JPH_ScaledShape* shape, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial JPH_OffsetCenterOfMassShapeSettings* JPH_OffsetCenterOfMassShapeSettings_Create(JPH_Vec3* offset, JPH_ShapeSettings* shapeSettings);

    [LibraryImport(LibraryName)]
    public static partial JPH_OffsetCenterOfMassShapeSettings* JPH_OffsetCenterOfMassShapeSettings_Create2(JPH_Vec3* offset, JPH_Shape* shape);

    [LibraryImport(LibraryName)]
    public static partial JPH_OffsetCenterOfMassShape* JPH_OffsetCenterOfMassShapeSettings_CreateShape(JPH_OffsetCenterOfMassShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_OffsetCenterOfMassShape* JPH_OffsetCenterOfMassShape_Create(JPH_Vec3* offset, JPH_Shape* shape);

    [LibraryImport(LibraryName)]
    public static partial void JPH_OffsetCenterOfMassShape_GetOffset(JPH_OffsetCenterOfMassShape* shape, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial JPH_EmptyShapeSettings* JPH_EmptyShapeSettings_Create(JPH_Vec3* centerOfMass);

    [LibraryImport(LibraryName)]
    public static partial JPH_EmptyShape* JPH_EmptyShapeSettings_CreateShape(JPH_EmptyShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_BodyCreationSettings* JPH_BodyCreationSettings_Create();

    [LibraryImport(LibraryName)]
    public static partial JPH_BodyCreationSettings* JPH_BodyCreationSettings_Create2(JPH_ShapeSettings* settings, JPH_Vec3* position, JPH_Quat* rotation, JPH_MotionType motionType, uint objectLayer);

    [LibraryImport(LibraryName)]
    public static partial JPH_BodyCreationSettings* JPH_BodyCreationSettings_Create3(JPH_Shape* shape, JPH_Vec3* position, JPH_Quat* rotation, JPH_MotionType motionType, uint objectLayer);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_Destroy(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_GetPosition(JPH_BodyCreationSettings* settings, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetPosition(JPH_BodyCreationSettings* settings, JPH_Vec3* value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_GetRotation(JPH_BodyCreationSettings* settings, JPH_Quat* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetRotation(JPH_BodyCreationSettings* settings, JPH_Quat* value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_GetLinearVelocity(JPH_BodyCreationSettings* settings, JPH_Vec3* velocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetLinearVelocity(JPH_BodyCreationSettings* settings, JPH_Vec3* velocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_GetAngularVelocity(JPH_BodyCreationSettings* settings, JPH_Vec3* velocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetAngularVelocity(JPH_BodyCreationSettings* settings, JPH_Vec3* velocity);

    [LibraryImport(LibraryName)]
    public static partial ulong JPH_BodyCreationSettings_GetUserData(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetUserData(JPH_BodyCreationSettings* settings, ulong value);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_BodyCreationSettings_GetObjectLayer(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetObjectLayer(JPH_BodyCreationSettings* settings, uint value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_GetCollisionGroup(JPH_BodyCreationSettings* settings, JPH_CollisionGroup* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetCollisionGroup(JPH_BodyCreationSettings* settings, JPH_CollisionGroup* value);

    [LibraryImport(LibraryName)]
    public static partial JPH_MotionType JPH_BodyCreationSettings_GetMotionType(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetMotionType(JPH_BodyCreationSettings* settings, JPH_MotionType value);

    [LibraryImport(LibraryName)]
    public static partial JPH_AllowedDOFs JPH_BodyCreationSettings_GetAllowedDOFs(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetAllowedDOFs(JPH_BodyCreationSettings* settings, JPH_AllowedDOFs value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_BodyCreationSettings_GetAllowDynamicOrKinematic(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetAllowDynamicOrKinematic(JPH_BodyCreationSettings* settings, byte value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_BodyCreationSettings_GetIsSensor(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetIsSensor(JPH_BodyCreationSettings* settings, byte value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_BodyCreationSettings_GetCollideKinematicVsNonDynamic(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetCollideKinematicVsNonDynamic(JPH_BodyCreationSettings* settings, byte value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_BodyCreationSettings_GetUseManifoldReduction(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetUseManifoldReduction(JPH_BodyCreationSettings* settings, byte value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_BodyCreationSettings_GetApplyGyroscopicForce(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetApplyGyroscopicForce(JPH_BodyCreationSettings* settings, byte value);

    [LibraryImport(LibraryName)]
    public static partial JPH_MotionQuality JPH_BodyCreationSettings_GetMotionQuality(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetMotionQuality(JPH_BodyCreationSettings* settings, JPH_MotionQuality value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_BodyCreationSettings_GetEnhancedInternalEdgeRemoval(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetEnhancedInternalEdgeRemoval(JPH_BodyCreationSettings* settings, byte value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_BodyCreationSettings_GetAllowSleeping(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetAllowSleeping(JPH_BodyCreationSettings* settings, byte value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_BodyCreationSettings_GetFriction(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetFriction(JPH_BodyCreationSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_BodyCreationSettings_GetRestitution(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetRestitution(JPH_BodyCreationSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_BodyCreationSettings_GetLinearDamping(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetLinearDamping(JPH_BodyCreationSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_BodyCreationSettings_GetAngularDamping(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetAngularDamping(JPH_BodyCreationSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_BodyCreationSettings_GetMaxLinearVelocity(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetMaxLinearVelocity(JPH_BodyCreationSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_BodyCreationSettings_GetMaxAngularVelocity(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetMaxAngularVelocity(JPH_BodyCreationSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_BodyCreationSettings_GetGravityFactor(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetGravityFactor(JPH_BodyCreationSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_BodyCreationSettings_GetNumVelocityStepsOverride(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetNumVelocityStepsOverride(JPH_BodyCreationSettings* settings, uint value);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_BodyCreationSettings_GetNumPositionStepsOverride(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetNumPositionStepsOverride(JPH_BodyCreationSettings* settings, uint value);

    [LibraryImport(LibraryName)]
    public static partial JPH_OverrideMassProperties JPH_BodyCreationSettings_GetOverrideMassProperties(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetOverrideMassProperties(JPH_BodyCreationSettings* settings, JPH_OverrideMassProperties value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_BodyCreationSettings_GetInertiaMultiplier(JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetInertiaMultiplier(JPH_BodyCreationSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_GetMassPropertiesOverride(JPH_BodyCreationSettings* settings, JPH_MassProperties* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyCreationSettings_SetMassPropertiesOverride(JPH_BodyCreationSettings* settings, JPH_MassProperties* massProperties);

    [LibraryImport(LibraryName)]
    public static partial JPH_SoftBodyCreationSettings* JPH_SoftBodyCreationSettings_Create();

    [LibraryImport(LibraryName)]
    public static partial void JPH_SoftBodyCreationSettings_Destroy(JPH_SoftBodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Constraint_Destroy(JPH_Constraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial JPH_ConstraintType JPH_Constraint_GetType(JPH_Constraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial JPH_ConstraintSubType JPH_Constraint_GetSubType(JPH_Constraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_Constraint_GetConstraintPriority(JPH_Constraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Constraint_SetConstraintPriority(JPH_Constraint* constraint, uint priority);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_Constraint_GetNumVelocityStepsOverride(JPH_Constraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Constraint_SetNumVelocityStepsOverride(JPH_Constraint* constraint, uint value);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_Constraint_GetNumPositionStepsOverride(JPH_Constraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Constraint_SetNumPositionStepsOverride(JPH_Constraint* constraint, uint value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Constraint_GetEnabled(JPH_Constraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Constraint_SetEnabled(JPH_Constraint* constraint, byte enabled);

    [LibraryImport(LibraryName)]
    public static partial ulong JPH_Constraint_GetUserData(JPH_Constraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Constraint_SetUserData(JPH_Constraint* constraint, ulong userData);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Constraint_NotifyShapeChanged(JPH_Constraint* constraint, uint bodyID, JPH_Vec3* deltaCOM);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Constraint_ResetWarmStart(JPH_Constraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Constraint_IsActive(JPH_Constraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Constraint_SetupVelocityConstraint(JPH_Constraint* constraint, float deltaTime);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Constraint_WarmStartVelocityConstraint(JPH_Constraint* constraint, float warmStartImpulseRatio);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Constraint_SolveVelocityConstraint(JPH_Constraint* constraint, float deltaTime);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Constraint_SolvePositionConstraint(JPH_Constraint* constraint, float deltaTime, float baumgarte);

    [LibraryImport(LibraryName)]
    public static partial JPH_Body* JPH_TwoBodyConstraint_GetBody1(JPH_TwoBodyConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial JPH_Body* JPH_TwoBodyConstraint_GetBody2(JPH_TwoBodyConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_TwoBodyConstraint_GetConstraintToBody1Matrix(JPH_TwoBodyConstraint* constraint, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_TwoBodyConstraint_GetConstraintToBody2Matrix(JPH_TwoBodyConstraint* constraint, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_FixedConstraintSettings_Init(JPH_FixedConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_FixedConstraint* JPH_FixedConstraint_Create(JPH_FixedConstraintSettings* settings, JPH_Body* body1, JPH_Body* body2);

    [LibraryImport(LibraryName)]
    public static partial void JPH_FixedConstraint_GetSettings(JPH_FixedConstraint* constraint, JPH_FixedConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_FixedConstraint_GetTotalLambdaPosition(JPH_FixedConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_FixedConstraint_GetTotalLambdaRotation(JPH_FixedConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DistanceConstraintSettings_Init(JPH_DistanceConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_DistanceConstraint* JPH_DistanceConstraint_Create(JPH_DistanceConstraintSettings* settings, JPH_Body* body1, JPH_Body* body2);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DistanceConstraint_GetSettings(JPH_DistanceConstraint* constraint, JPH_DistanceConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DistanceConstraint_SetDistance(JPH_DistanceConstraint* constraint, float minDistance, float maxDistance);

    [LibraryImport(LibraryName)]
    public static partial float JPH_DistanceConstraint_GetMinDistance(JPH_DistanceConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial float JPH_DistanceConstraint_GetMaxDistance(JPH_DistanceConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DistanceConstraint_GetLimitsSpringSettings(JPH_DistanceConstraint* constraint, JPH_SpringSettings* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DistanceConstraint_SetLimitsSpringSettings(JPH_DistanceConstraint* constraint, JPH_SpringSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial float JPH_DistanceConstraint_GetTotalLambdaPosition(JPH_DistanceConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PointConstraintSettings_Init(JPH_PointConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_PointConstraint* JPH_PointConstraint_Create(JPH_PointConstraintSettings* settings, JPH_Body* body1, JPH_Body* body2);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PointConstraint_GetSettings(JPH_PointConstraint* constraint, JPH_PointConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PointConstraint_SetPoint1(JPH_PointConstraint* constraint, JPH_ConstraintSpace space, JPH_Vec3* value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PointConstraint_SetPoint2(JPH_PointConstraint* constraint, JPH_ConstraintSpace space, JPH_Vec3* value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PointConstraint_GetLocalSpacePoint1(JPH_PointConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PointConstraint_GetLocalSpacePoint2(JPH_PointConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_PointConstraint_GetTotalLambdaPosition(JPH_PointConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HingeConstraintSettings_Init(JPH_HingeConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_HingeConstraint* JPH_HingeConstraint_Create(JPH_HingeConstraintSettings* settings, JPH_Body* body1, JPH_Body* body2);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HingeConstraint_GetSettings(JPH_HingeConstraint* constraint, JPH_HingeConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HingeConstraint_GetLocalSpacePoint1(JPH_HingeConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HingeConstraint_GetLocalSpacePoint2(JPH_HingeConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HingeConstraint_GetLocalSpaceHingeAxis1(JPH_HingeConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HingeConstraint_GetLocalSpaceHingeAxis2(JPH_HingeConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HingeConstraint_GetLocalSpaceNormalAxis1(JPH_HingeConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HingeConstraint_GetLocalSpaceNormalAxis2(JPH_HingeConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial float JPH_HingeConstraint_GetCurrentAngle(JPH_HingeConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HingeConstraint_SetMaxFrictionTorque(JPH_HingeConstraint* constraint, float frictionTorque);

    [LibraryImport(LibraryName)]
    public static partial float JPH_HingeConstraint_GetMaxFrictionTorque(JPH_HingeConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HingeConstraint_SetMotorSettings(JPH_HingeConstraint* constraint, JPH_MotorSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HingeConstraint_GetMotorSettings(JPH_HingeConstraint* constraint, JPH_MotorSettings* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HingeConstraint_SetMotorState(JPH_HingeConstraint* constraint, JPH_MotorState state);

    [LibraryImport(LibraryName)]
    public static partial JPH_MotorState JPH_HingeConstraint_GetMotorState(JPH_HingeConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HingeConstraint_SetTargetAngularVelocity(JPH_HingeConstraint* constraint, float angularVelocity);

    [LibraryImport(LibraryName)]
    public static partial float JPH_HingeConstraint_GetTargetAngularVelocity(JPH_HingeConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HingeConstraint_SetTargetAngle(JPH_HingeConstraint* constraint, float angle);

    [LibraryImport(LibraryName)]
    public static partial float JPH_HingeConstraint_GetTargetAngle(JPH_HingeConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HingeConstraint_SetLimits(JPH_HingeConstraint* constraint, float inLimitsMin, float inLimitsMax);

    [LibraryImport(LibraryName)]
    public static partial float JPH_HingeConstraint_GetLimitsMin(JPH_HingeConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial float JPH_HingeConstraint_GetLimitsMax(JPH_HingeConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_HingeConstraint_HasLimits(JPH_HingeConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HingeConstraint_GetLimitsSpringSettings(JPH_HingeConstraint* constraint, JPH_SpringSettings* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HingeConstraint_SetLimitsSpringSettings(JPH_HingeConstraint* constraint, JPH_SpringSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HingeConstraint_GetTotalLambdaPosition(JPH_HingeConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_HingeConstraint_GetTotalLambdaRotation(JPH_HingeConstraint* constraint, float* rotation);

    [LibraryImport(LibraryName)]
    public static partial float JPH_HingeConstraint_GetTotalLambdaRotationLimits(JPH_HingeConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial float JPH_HingeConstraint_GetTotalLambdaMotor(JPH_HingeConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SliderConstraintSettings_Init(JPH_SliderConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SliderConstraintSettings_SetSliderAxis(JPH_SliderConstraintSettings* settings, JPH_Vec3* axis);

    [LibraryImport(LibraryName)]
    public static partial JPH_SliderConstraint* JPH_SliderConstraint_Create(JPH_SliderConstraintSettings* settings, JPH_Body* body1, JPH_Body* body2);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SliderConstraint_GetSettings(JPH_SliderConstraint* constraint, JPH_SliderConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial float JPH_SliderConstraint_GetCurrentPosition(JPH_SliderConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SliderConstraint_SetMaxFrictionForce(JPH_SliderConstraint* constraint, float frictionForce);

    [LibraryImport(LibraryName)]
    public static partial float JPH_SliderConstraint_GetMaxFrictionForce(JPH_SliderConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SliderConstraint_SetMotorSettings(JPH_SliderConstraint* constraint, JPH_MotorSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SliderConstraint_GetMotorSettings(JPH_SliderConstraint* constraint, JPH_MotorSettings* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SliderConstraint_SetMotorState(JPH_SliderConstraint* constraint, JPH_MotorState state);

    [LibraryImport(LibraryName)]
    public static partial JPH_MotorState JPH_SliderConstraint_GetMotorState(JPH_SliderConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SliderConstraint_SetTargetVelocity(JPH_SliderConstraint* constraint, float velocity);

    [LibraryImport(LibraryName)]
    public static partial float JPH_SliderConstraint_GetTargetVelocity(JPH_SliderConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SliderConstraint_SetTargetPosition(JPH_SliderConstraint* constraint, float position);

    [LibraryImport(LibraryName)]
    public static partial float JPH_SliderConstraint_GetTargetPosition(JPH_SliderConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SliderConstraint_SetLimits(JPH_SliderConstraint* constraint, float inLimitsMin, float inLimitsMax);

    [LibraryImport(LibraryName)]
    public static partial float JPH_SliderConstraint_GetLimitsMin(JPH_SliderConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial float JPH_SliderConstraint_GetLimitsMax(JPH_SliderConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_SliderConstraint_HasLimits(JPH_SliderConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SliderConstraint_GetLimitsSpringSettings(JPH_SliderConstraint* constraint, JPH_SpringSettings* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SliderConstraint_SetLimitsSpringSettings(JPH_SliderConstraint* constraint, JPH_SpringSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SliderConstraint_GetTotalLambdaPosition(JPH_SliderConstraint* constraint, float* position);

    [LibraryImport(LibraryName)]
    public static partial float JPH_SliderConstraint_GetTotalLambdaPositionLimits(JPH_SliderConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SliderConstraint_GetTotalLambdaRotation(JPH_SliderConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial float JPH_SliderConstraint_GetTotalLambdaMotor(JPH_SliderConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ConeConstraintSettings_Init(JPH_ConeConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_ConeConstraint* JPH_ConeConstraint_Create(JPH_ConeConstraintSettings* settings, JPH_Body* body1, JPH_Body* body2);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ConeConstraint_GetSettings(JPH_ConeConstraint* constraint, JPH_ConeConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ConeConstraint_SetHalfConeAngle(JPH_ConeConstraint* constraint, float halfConeAngle);

    [LibraryImport(LibraryName)]
    public static partial float JPH_ConeConstraint_GetCosHalfConeAngle(JPH_ConeConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ConeConstraint_GetTotalLambdaPosition(JPH_ConeConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial float JPH_ConeConstraint_GetTotalLambdaRotation(JPH_ConeConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SwingTwistConstraintSettings_Init(JPH_SwingTwistConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_SwingTwistConstraint* JPH_SwingTwistConstraint_Create(JPH_SwingTwistConstraintSettings* settings, JPH_Body* body1, JPH_Body* body2);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SwingTwistConstraint_GetSettings(JPH_SwingTwistConstraint* constraint, JPH_SwingTwistConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial float JPH_SwingTwistConstraint_GetNormalHalfConeAngle(JPH_SwingTwistConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SwingTwistConstraint_GetTotalLambdaPosition(JPH_SwingTwistConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial float JPH_SwingTwistConstraint_GetTotalLambdaTwist(JPH_SwingTwistConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial float JPH_SwingTwistConstraint_GetTotalLambdaSwingY(JPH_SwingTwistConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial float JPH_SwingTwistConstraint_GetTotalLambdaSwingZ(JPH_SwingTwistConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SwingTwistConstraint_GetTotalLambdaMotor(JPH_SwingTwistConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraintSettings_Init(JPH_SixDOFConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraintSettings_MakeFreeAxis(JPH_SixDOFConstraintSettings* settings, JPH_SixDOFConstraintAxis axis);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_SixDOFConstraintSettings_IsFreeAxis(JPH_SixDOFConstraintSettings* settings, JPH_SixDOFConstraintAxis axis);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraintSettings_MakeFixedAxis(JPH_SixDOFConstraintSettings* settings, JPH_SixDOFConstraintAxis axis);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_SixDOFConstraintSettings_IsFixedAxis(JPH_SixDOFConstraintSettings* settings, JPH_SixDOFConstraintAxis axis);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraintSettings_SetLimitedAxis(JPH_SixDOFConstraintSettings* settings, JPH_SixDOFConstraintAxis axis, float min, float max);

    [LibraryImport(LibraryName)]
    public static partial JPH_SixDOFConstraint* JPH_SixDOFConstraint_Create(JPH_SixDOFConstraintSettings* settings, JPH_Body* body1, JPH_Body* body2);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_GetSettings(JPH_SixDOFConstraint* constraint, JPH_SixDOFConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial float JPH_SixDOFConstraint_GetLimitsMin(JPH_SixDOFConstraint* constraint, JPH_SixDOFConstraintAxis axis);

    [LibraryImport(LibraryName)]
    public static partial float JPH_SixDOFConstraint_GetLimitsMax(JPH_SixDOFConstraint* constraint, JPH_SixDOFConstraintAxis axis);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_GetTotalLambdaPosition(JPH_SixDOFConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_GetTotalLambdaRotation(JPH_SixDOFConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_GetTotalLambdaMotorTranslation(JPH_SixDOFConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_GetTotalLambdaMotorRotation(JPH_SixDOFConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_GetTranslationLimitsMin(JPH_SixDOFConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_GetTranslationLimitsMax(JPH_SixDOFConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_GetRotationLimitsMin(JPH_SixDOFConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_GetRotationLimitsMax(JPH_SixDOFConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_SixDOFConstraint_IsFixedAxis(JPH_SixDOFConstraint* constraint, JPH_SixDOFConstraintAxis axis);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_SixDOFConstraint_IsFreeAxis(JPH_SixDOFConstraint* constraint, JPH_SixDOFConstraintAxis axis);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_GetLimitsSpringSettings(JPH_SixDOFConstraint* constraint, JPH_SpringSettings* result, JPH_SixDOFConstraintAxis axis);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_SetLimitsSpringSettings(JPH_SixDOFConstraint* constraint, JPH_SpringSettings* settings, JPH_SixDOFConstraintAxis axis);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_SetMaxFriction(JPH_SixDOFConstraint* constraint, JPH_SixDOFConstraintAxis axis, float inFriction);

    [LibraryImport(LibraryName)]
    public static partial float JPH_SixDOFConstraint_GetMaxFriction(JPH_SixDOFConstraint* constraint, JPH_SixDOFConstraintAxis axis);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_GetRotationInConstraintSpace(JPH_SixDOFConstraint* constraint, JPH_Quat* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_GetMotorSettings(JPH_SixDOFConstraint* constraint, JPH_SixDOFConstraintAxis axis, JPH_MotorSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_SetMotorState(JPH_SixDOFConstraint* constraint, JPH_SixDOFConstraintAxis axis, JPH_MotorState state);

    [LibraryImport(LibraryName)]
    public static partial JPH_MotorState JPH_SixDOFConstraint_GetMotorState(JPH_SixDOFConstraint* constraint, JPH_SixDOFConstraintAxis axis);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_SetTargetVelocityCS(JPH_SixDOFConstraint* constraint, JPH_Vec3* inVelocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_GetTargetVelocityCS(JPH_SixDOFConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_SetTargetAngularVelocityCS(JPH_SixDOFConstraint* constraint, JPH_Vec3* inAngularVelocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_GetTargetAngularVelocityCS(JPH_SixDOFConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_SetTargetPositionCS(JPH_SixDOFConstraint* constraint, JPH_Vec3* inPosition);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_GetTargetPositionCS(JPH_SixDOFConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_SetTargetOrientationCS(JPH_SixDOFConstraint* constraint, JPH_Quat* inOrientation);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_GetTargetOrientationCS(JPH_SixDOFConstraint* constraint, JPH_Quat* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SixDOFConstraint_SetTargetOrientationBS(JPH_SixDOFConstraint* constraint, JPH_Quat* inOrientation);

    [LibraryImport(LibraryName)]
    public static partial void JPH_GearConstraintSettings_Init(JPH_GearConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_GearConstraint* JPH_GearConstraint_Create(JPH_GearConstraintSettings* settings, JPH_Body* body1, JPH_Body* body2);

    [LibraryImport(LibraryName)]
    public static partial void JPH_GearConstraint_GetSettings(JPH_GearConstraint* constraint, JPH_GearConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_GearConstraint_SetConstraints(JPH_GearConstraint* constraint, JPH_Constraint* gear1, JPH_Constraint* gear2);

    [LibraryImport(LibraryName)]
    public static partial float JPH_GearConstraint_GetTotalLambda(JPH_GearConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_DestroyBody(JPH_BodyInterface* bodyInterface, uint bodyID);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_BodyInterface_CreateAndAddBody(JPH_BodyInterface* bodyInterface, JPH_BodyCreationSettings* settings, JPH_Activation activationMode);

    [LibraryImport(LibraryName)]
    public static partial JPH_Body* JPH_BodyInterface_CreateBody(JPH_BodyInterface* bodyInterface, JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_Body* JPH_BodyInterface_CreateBodyWithID(JPH_BodyInterface* bodyInterface, uint bodyID, JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_Body* JPH_BodyInterface_CreateBodyWithoutID(JPH_BodyInterface* bodyInterface, JPH_BodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_DestroyBodyWithoutID(JPH_BodyInterface* bodyInterface, JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_BodyInterface_AssignBodyID(JPH_BodyInterface* bodyInterface, JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_BodyInterface_AssignBodyID2(JPH_BodyInterface* bodyInterface, JPH_Body* body, uint bodyID);

    [LibraryImport(LibraryName)]
    public static partial JPH_Body* JPH_BodyInterface_UnassignBodyID(JPH_BodyInterface* bodyInterface, uint bodyID);

    [LibraryImport(LibraryName)]
    public static partial JPH_Body* JPH_BodyInterface_CreateSoftBody(JPH_BodyInterface* bodyInterface, JPH_SoftBodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_Body* JPH_BodyInterface_CreateSoftBodyWithID(JPH_BodyInterface* bodyInterface, uint bodyID, JPH_SoftBodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_Body* JPH_BodyInterface_CreateSoftBodyWithoutID(JPH_BodyInterface* bodyInterface, JPH_SoftBodyCreationSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_BodyInterface_CreateAndAddSoftBody(JPH_BodyInterface* bodyInterface, JPH_SoftBodyCreationSettings* settings, JPH_Activation activationMode);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_AddBody(JPH_BodyInterface* bodyInterface, uint bodyID, JPH_Activation activationMode);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_RemoveBody(JPH_BodyInterface* bodyInterface, uint bodyID);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_RemoveAndDestroyBody(JPH_BodyInterface* bodyInterface, uint bodyID);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_BodyInterface_IsAdded(JPH_BodyInterface* bodyInterface, uint bodyID);

    [LibraryImport(LibraryName)]
    public static partial JPH_BodyType JPH_BodyInterface_GetBodyType(JPH_BodyInterface* bodyInterface, uint bodyID);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_SetLinearVelocity(JPH_BodyInterface* bodyInterface, uint bodyID, JPH_Vec3* velocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_GetLinearVelocity(JPH_BodyInterface* bodyInterface, uint bodyID, JPH_Vec3* velocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_GetCenterOfMassPosition(JPH_BodyInterface* bodyInterface, uint bodyID, JPH_Vec3* position);

    [LibraryImport(LibraryName)]
    public static partial JPH_MotionType JPH_BodyInterface_GetMotionType(JPH_BodyInterface* bodyInterface, uint bodyID);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_SetMotionType(JPH_BodyInterface* bodyInterface, uint bodyID, JPH_MotionType motionType, JPH_Activation activationMode);

    [LibraryImport(LibraryName)]
    public static partial float JPH_BodyInterface_GetRestitution(JPH_BodyInterface* bodyInterface, uint bodyID);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_SetRestitution(JPH_BodyInterface* bodyInterface, uint bodyID, float restitution);

    [LibraryImport(LibraryName)]
    public static partial float JPH_BodyInterface_GetFriction(JPH_BodyInterface* bodyInterface, uint bodyID);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_SetFriction(JPH_BodyInterface* bodyInterface, uint bodyID, float friction);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_SetPosition(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* position, JPH_Activation activationMode);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_GetPosition(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_SetRotation(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Quat* rotation, JPH_Activation activationMode);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_GetRotation(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Quat* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_SetPositionAndRotation(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* position, JPH_Quat* rotation, JPH_Activation activationMode);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_SetPositionAndRotationWhenChanged(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* position, JPH_Quat* rotation, JPH_Activation activationMode);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_GetPositionAndRotation(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* position, JPH_Quat* rotation);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_SetPositionRotationAndVelocity(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* position, JPH_Quat* rotation, JPH_Vec3* linearVelocity, JPH_Vec3* angularVelocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_GetCollisionGroup(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_CollisionGroup* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_SetCollisionGroup(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_CollisionGroup* group);

    [LibraryImport(LibraryName)]
    public static partial JPH_Shape* JPH_BodyInterface_GetShape(JPH_BodyInterface* bodyInterface, uint bodyId);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_SetShape(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Shape* shape, byte updateMassProperties, JPH_Activation activationMode);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_NotifyShapeChanged(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* previousCenterOfMass, byte updateMassProperties, JPH_Activation activationMode);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_ActivateBody(JPH_BodyInterface* bodyInterface, uint bodyId);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_ActivateBodies(JPH_BodyInterface* bodyInterface, uint* bodyIDs, uint count);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_ActivateBodiesInAABox(JPH_BodyInterface* bodyInterface, JPH_AABox* box, JPH_BroadPhaseLayerFilter* broadPhaseLayerFilter, JPH_ObjectLayerFilter* objectLayerFilter);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_DeactivateBody(JPH_BodyInterface* bodyInterface, uint bodyId);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_DeactivateBodies(JPH_BodyInterface* bodyInterface, uint* bodyIDs, uint count);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_BodyInterface_IsActive(JPH_BodyInterface* bodyInterface, uint bodyID);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_ResetSleepTimer(JPH_BodyInterface* bodyInterface, uint bodyID);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_BodyInterface_GetObjectLayer(JPH_BodyInterface* bodyInterface, uint bodyId);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_SetObjectLayer(JPH_BodyInterface* bodyInterface, uint bodyId, uint layer);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_GetWorldTransform(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_GetCenterOfMassTransform(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_MoveKinematic(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* targetPosition, JPH_Quat* targetRotation, float deltaTime);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_BodyInterface_ApplyBuoyancyImpulse(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* surfacePosition, JPH_Vec3* surfaceNormal, float buoyancy, float linearDrag, float angularDrag, JPH_Vec3* fluidVelocity, JPH_Vec3* gravity, float deltaTime);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_SetLinearAndAngularVelocity(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* linearVelocity, JPH_Vec3* angularVelocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_GetLinearAndAngularVelocity(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* linearVelocity, JPH_Vec3* angularVelocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_AddLinearVelocity(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* linearVelocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_AddLinearAndAngularVelocity(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* linearVelocity, JPH_Vec3* angularVelocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_SetAngularVelocity(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* angularVelocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_GetAngularVelocity(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* angularVelocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_GetPointVelocity(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* point, JPH_Vec3* velocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_AddForce(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* force);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_AddForce2(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* force, JPH_Vec3* point);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_AddTorque(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* torque);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_AddForceAndTorque(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* force, JPH_Vec3* torque);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_AddImpulse(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* impulse);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_AddImpulse2(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* impulse, JPH_Vec3* point);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_AddAngularImpulse(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Vec3* angularImpulse);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_SetMotionQuality(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_MotionQuality quality);

    [LibraryImport(LibraryName)]
    public static partial JPH_MotionQuality JPH_BodyInterface_GetMotionQuality(JPH_BodyInterface* bodyInterface, uint bodyId);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_GetInverseInertia(JPH_BodyInterface* bodyInterface, uint bodyId, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_SetGravityFactor(JPH_BodyInterface* bodyInterface, uint bodyId, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_BodyInterface_GetGravityFactor(JPH_BodyInterface* bodyInterface, uint bodyId);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_SetUseManifoldReduction(JPH_BodyInterface* bodyInterface, uint bodyId, byte value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_BodyInterface_GetUseManifoldReduction(JPH_BodyInterface* bodyInterface, uint bodyId);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_SetUserData(JPH_BodyInterface* bodyInterface, uint bodyId, ulong inUserData);

    [LibraryImport(LibraryName)]
    public static partial ulong JPH_BodyInterface_GetUserData(JPH_BodyInterface* bodyInterface, uint bodyId);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_SetIsSensor(JPH_BodyInterface* bodyInterface, uint bodyId, byte value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_BodyInterface_IsSensor(JPH_BodyInterface* bodyInterface, uint bodyId);

    [LibraryImport(LibraryName)]
    public static partial JPH_PhysicsMaterial* JPH_BodyInterface_GetMaterial(JPH_BodyInterface* bodyInterface, uint bodyId, uint subShapeID);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyInterface_InvalidateContactCache(JPH_BodyInterface* bodyInterface, uint bodyId);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyLockInterface_LockRead(JPH_BodyLockInterface* lockInterface, uint bodyID, JPH_BodyLockRead* outLock);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyLockInterface_UnlockRead(JPH_BodyLockInterface* lockInterface, JPH_BodyLockRead* ioLock);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyLockInterface_LockWrite(JPH_BodyLockInterface* lockInterface, uint bodyID, JPH_BodyLockWrite* outLock);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyLockInterface_UnlockWrite(JPH_BodyLockInterface* lockInterface, JPH_BodyLockWrite* ioLock);

    [LibraryImport(LibraryName)]
    public static partial JPH_BodyLockMultiRead* JPH_BodyLockInterface_LockMultiRead(JPH_BodyLockInterface* lockInterface, uint* bodyIDs, uint count);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyLockMultiRead_Destroy(JPH_BodyLockMultiRead* ioLock);

    [LibraryImport(LibraryName)]
    public static partial JPH_Body* JPH_BodyLockMultiRead_GetBody(JPH_BodyLockMultiRead* ioLock, uint bodyIndex);

    [LibraryImport(LibraryName)]
    public static partial JPH_BodyLockMultiWrite* JPH_BodyLockInterface_LockMultiWrite(JPH_BodyLockInterface* lockInterface, uint* bodyIDs, uint count);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyLockMultiWrite_Destroy(JPH_BodyLockMultiWrite* ioLock);

    [LibraryImport(LibraryName)]
    public static partial JPH_Body* JPH_BodyLockMultiWrite_GetBody(JPH_BodyLockMultiWrite* ioLock, uint bodyIndex);

    [LibraryImport(LibraryName)]
    public static partial JPH_AllowedDOFs JPH_MotionProperties_GetAllowedDOFs(JPH_MotionProperties* properties);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotionProperties_SetLinearDamping(JPH_MotionProperties* properties, float damping);

    [LibraryImport(LibraryName)]
    public static partial float JPH_MotionProperties_GetLinearDamping(JPH_MotionProperties* properties);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotionProperties_SetAngularDamping(JPH_MotionProperties* properties, float damping);

    [LibraryImport(LibraryName)]
    public static partial float JPH_MotionProperties_GetAngularDamping(JPH_MotionProperties* properties);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotionProperties_SetMassProperties(JPH_MotionProperties* properties, JPH_AllowedDOFs allowedDOFs, JPH_MassProperties* massProperties);

    [LibraryImport(LibraryName)]
    public static partial float JPH_MotionProperties_GetInverseMassUnchecked(JPH_MotionProperties* properties);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotionProperties_SetInverseMass(JPH_MotionProperties* properties, float inverseMass);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotionProperties_GetInverseInertiaDiagonal(JPH_MotionProperties* properties, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotionProperties_GetInertiaRotation(JPH_MotionProperties* properties, JPH_Quat* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotionProperties_SetInverseInertia(JPH_MotionProperties* properties, JPH_Vec3* diagonal, JPH_Quat* rot);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotionProperties_ScaleToMass(JPH_MotionProperties* properties, float mass);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RayCast_GetPointOnRay(JPH_Vec3* origin, JPH_Vec3* direction, float fraction, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RRayCast_GetPointOnRay(JPH_Vec3* origin, JPH_Vec3* direction, float fraction, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MassProperties_DecomposePrincipalMomentsOfInertia(JPH_MassProperties* properties, JPH_Mat4* rotation, JPH_Vec3* diagonal);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MassProperties_ScaleToMass(JPH_MassProperties* properties, float mass);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MassProperties_GetEquivalentSolidBoxSize(float mass, JPH_Vec3* inertiaDiagonal, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CollideShapeSettings_Init(JPH_CollideShapeSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ShapeCastSettings_Init(JPH_ShapeCastSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_BroadPhaseQuery_CastRay(JPH_BroadPhaseQuery* query, JPH_Vec3* origin, JPH_Vec3* direction, delegate* unmanaged[Cdecl]<void*, JPH_BroadPhaseCastResult*, float> callback, void* userData, JPH_BroadPhaseLayerFilter* broadPhaseLayerFilter, JPH_ObjectLayerFilter* objectLayerFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_BroadPhaseQuery_CastRay2(JPH_BroadPhaseQuery* query, JPH_Vec3* origin, JPH_Vec3* direction, JPH_CollisionCollectorType collectorType, delegate* unmanaged[Cdecl]<void*, JPH_BroadPhaseCastResult*, void> callback, void* userData, JPH_BroadPhaseLayerFilter* broadPhaseLayerFilter, JPH_ObjectLayerFilter* objectLayerFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_BroadPhaseQuery_CollideAABox(JPH_BroadPhaseQuery* query, JPH_AABox* box, delegate* unmanaged[Cdecl]<void*, uint, float> callback, void* userData, JPH_BroadPhaseLayerFilter* broadPhaseLayerFilter, JPH_ObjectLayerFilter* objectLayerFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_BroadPhaseQuery_CollideSphere(JPH_BroadPhaseQuery* query, JPH_Vec3* center, float radius, delegate* unmanaged[Cdecl]<void*, uint, float> callback, void* userData, JPH_BroadPhaseLayerFilter* broadPhaseLayerFilter, JPH_ObjectLayerFilter* objectLayerFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_BroadPhaseQuery_CollidePoint(JPH_BroadPhaseQuery* query, JPH_Vec3* point, delegate* unmanaged[Cdecl]<void*, uint, float> callback, void* userData, JPH_BroadPhaseLayerFilter* broadPhaseLayerFilter, JPH_ObjectLayerFilter* objectLayerFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_NarrowPhaseQuery_CastRay(JPH_NarrowPhaseQuery* query, JPH_Vec3* origin, JPH_Vec3* direction, JPH_RayCastResult* hit, JPH_BroadPhaseLayerFilter* broadPhaseLayerFilter, JPH_ObjectLayerFilter* objectLayerFilter, JPH_BodyFilter* bodyFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_NarrowPhaseQuery_CastRay2(JPH_NarrowPhaseQuery* query, JPH_Vec3* origin, JPH_Vec3* direction, JPH_RayCastSettings* rayCastSettings, delegate* unmanaged[Cdecl]<void*, JPH_RayCastResult*, float> callback, void* userData, JPH_BroadPhaseLayerFilter* broadPhaseLayerFilter, JPH_ObjectLayerFilter* objectLayerFilter, JPH_BodyFilter* bodyFilter, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_NarrowPhaseQuery_CastRay3(JPH_NarrowPhaseQuery* query, JPH_Vec3* origin, JPH_Vec3* direction, JPH_RayCastSettings* rayCastSettings, JPH_CollisionCollectorType collectorType, delegate* unmanaged[Cdecl]<void*, JPH_RayCastResult*, void> callback, void* userData, JPH_BroadPhaseLayerFilter* broadPhaseLayerFilter, JPH_ObjectLayerFilter* objectLayerFilter, JPH_BodyFilter* bodyFilter, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_NarrowPhaseQuery_CollidePoint(JPH_NarrowPhaseQuery* query, JPH_Vec3* point, delegate* unmanaged[Cdecl]<void*, JPH_CollidePointResult*, float> callback, void* userData, JPH_BroadPhaseLayerFilter* broadPhaseLayerFilter, JPH_ObjectLayerFilter* objectLayerFilter, JPH_BodyFilter* bodyFilter, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_NarrowPhaseQuery_CollidePoint2(JPH_NarrowPhaseQuery* query, JPH_Vec3* point, JPH_CollisionCollectorType collectorType, delegate* unmanaged[Cdecl]<void*, JPH_CollidePointResult*, void> callback, void* userData, JPH_BroadPhaseLayerFilter* broadPhaseLayerFilter, JPH_ObjectLayerFilter* objectLayerFilter, JPH_BodyFilter* bodyFilter, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_NarrowPhaseQuery_CollideShape(JPH_NarrowPhaseQuery* query, JPH_Shape* shape, JPH_Vec3* scale, JPH_Mat4* centerOfMassTransform, JPH_CollideShapeSettings* settings, JPH_Vec3* baseOffset, delegate* unmanaged[Cdecl]<void*, JPH_CollideShapeResult*, float> callback, void* userData, JPH_BroadPhaseLayerFilter* broadPhaseLayerFilter, JPH_ObjectLayerFilter* objectLayerFilter, JPH_BodyFilter* bodyFilter, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_NarrowPhaseQuery_CollideShape2(JPH_NarrowPhaseQuery* query, JPH_Shape* shape, JPH_Vec3* scale, JPH_Mat4* centerOfMassTransform, JPH_CollideShapeSettings* settings, JPH_Vec3* baseOffset, JPH_CollisionCollectorType collectorType, delegate* unmanaged[Cdecl]<void*, JPH_CollideShapeResult*, void> callback, void* userData, JPH_BroadPhaseLayerFilter* broadPhaseLayerFilter, JPH_ObjectLayerFilter* objectLayerFilter, JPH_BodyFilter* bodyFilter, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_NarrowPhaseQuery_CastShape(JPH_NarrowPhaseQuery* query, JPH_Shape* shape, JPH_Mat4* worldTransform, JPH_Vec3* direction, JPH_ShapeCastSettings* settings, JPH_Vec3* baseOffset, delegate* unmanaged[Cdecl]<void*, JPH_ShapeCastResult*, float> callback, void* userData, JPH_BroadPhaseLayerFilter* broadPhaseLayerFilter, JPH_ObjectLayerFilter* objectLayerFilter, JPH_BodyFilter* bodyFilter, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_NarrowPhaseQuery_CastShape2(JPH_NarrowPhaseQuery* query, JPH_Shape* shape, JPH_Mat4* worldTransform, JPH_Vec3* direction, JPH_ShapeCastSettings* settings, JPH_Vec3* baseOffset, JPH_CollisionCollectorType collectorType, delegate* unmanaged[Cdecl]<void*, JPH_ShapeCastResult*, void> callback, void* userData, JPH_BroadPhaseLayerFilter* broadPhaseLayerFilter, JPH_ObjectLayerFilter* objectLayerFilter, JPH_BodyFilter* bodyFilter, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_Body_GetID(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial JPH_BodyType JPH_Body_GetBodyType(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Body_IsRigidBody(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Body_IsSoftBody(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Body_IsActive(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Body_IsStatic(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Body_IsKinematic(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Body_IsDynamic(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Body_CanBeKinematicOrDynamic(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_SetIsSensor(JPH_Body* body, byte value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Body_IsSensor(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_SetCollideKinematicVsNonDynamic(JPH_Body* body, byte value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Body_GetCollideKinematicVsNonDynamic(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_SetUseManifoldReduction(JPH_Body* body, byte value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Body_GetUseManifoldReduction(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Body_GetUseManifoldReductionWithBody(JPH_Body* body, JPH_Body* other);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_SetApplyGyroscopicForce(JPH_Body* body, byte value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Body_GetApplyGyroscopicForce(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_SetEnhancedInternalEdgeRemoval(JPH_Body* body, byte value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Body_GetEnhancedInternalEdgeRemoval(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Body_GetEnhancedInternalEdgeRemovalWithBody(JPH_Body* body, JPH_Body* other);

    [LibraryImport(LibraryName)]
    public static partial JPH_MotionType JPH_Body_GetMotionType(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_SetMotionType(JPH_Body* body, JPH_MotionType motionType);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Body_GetBroadPhaseLayer(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_Body_GetObjectLayer(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_GetCollisionGroup(JPH_Body* body, JPH_CollisionGroup* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_SetCollisionGroup(JPH_Body* body, JPH_CollisionGroup* value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Body_GetAllowSleeping(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_SetAllowSleeping(JPH_Body* body, byte allowSleeping);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_ResetSleepTimer(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial float JPH_Body_GetFriction(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_SetFriction(JPH_Body* body, float friction);

    [LibraryImport(LibraryName)]
    public static partial float JPH_Body_GetRestitution(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_SetRestitution(JPH_Body* body, float restitution);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_GetLinearVelocity(JPH_Body* body, JPH_Vec3* velocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_SetLinearVelocity(JPH_Body* body, JPH_Vec3* velocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_SetLinearVelocityClamped(JPH_Body* body, JPH_Vec3* velocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_GetAngularVelocity(JPH_Body* body, JPH_Vec3* velocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_SetAngularVelocity(JPH_Body* body, JPH_Vec3* velocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_SetAngularVelocityClamped(JPH_Body* body, JPH_Vec3* velocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_GetPointVelocityCOM(JPH_Body* body, JPH_Vec3* pointRelativeToCOM, JPH_Vec3* velocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_GetPointVelocity(JPH_Body* body, JPH_Vec3* point, JPH_Vec3* velocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_AddForce(JPH_Body* body, JPH_Vec3* force);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_AddForceAtPosition(JPH_Body* body, JPH_Vec3* force, JPH_Vec3* position);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_AddTorque(JPH_Body* body, JPH_Vec3* force);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_GetAccumulatedForce(JPH_Body* body, JPH_Vec3* force);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_GetAccumulatedTorque(JPH_Body* body, JPH_Vec3* force);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_ResetForce(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_ResetTorque(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_ResetMotion(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_GetInverseInertia(JPH_Body* body, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_AddImpulse(JPH_Body* body, JPH_Vec3* impulse);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_AddImpulseAtPosition(JPH_Body* body, JPH_Vec3* impulse, JPH_Vec3* position);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_AddAngularImpulse(JPH_Body* body, JPH_Vec3* angularImpulse);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_MoveKinematic(JPH_Body* body, JPH_Vec3* targetPosition, JPH_Quat* targetRotation, float deltaTime);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Body_ApplyBuoyancyImpulse(JPH_Body* body, JPH_Vec3* surfacePosition, JPH_Vec3* surfaceNormal, float buoyancy, float linearDrag, float angularDrag, JPH_Vec3* fluidVelocity, JPH_Vec3* gravity, float deltaTime);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Body_IsInBroadPhase(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Body_IsCollisionCacheInvalid(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial JPH_Shape* JPH_Body_GetShape(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_GetPosition(JPH_Body* body, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_GetRotation(JPH_Body* body, JPH_Quat* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_GetWorldTransform(JPH_Body* body, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_GetCenterOfMassPosition(JPH_Body* body, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_GetCenterOfMassTransform(JPH_Body* body, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_GetInverseCenterOfMassTransform(JPH_Body* body, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_GetWorldSpaceBounds(JPH_Body* body, JPH_AABox* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_GetWorldSpaceSurfaceNormal(JPH_Body* body, uint subShapeID, JPH_Vec3* position, JPH_Vec3* normal);

    [LibraryImport(LibraryName)]
    public static partial JPH_MotionProperties* JPH_Body_GetMotionProperties(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial JPH_MotionProperties* JPH_Body_GetMotionPropertiesUnchecked(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Body_SetUserData(JPH_Body* body, ulong userData);

    [LibraryImport(LibraryName)]
    public static partial ulong JPH_Body_GetUserData(JPH_Body* body);

    [LibraryImport(LibraryName)]
    public static partial JPH_Body* JPH_Body_GetFixedToWorldBody();

    [LibraryImport(LibraryName)]
    public static partial void JPH_BroadPhaseLayerFilter_SetProcs(JPH_BroadPhaseLayerFilter_Procs* procs);

    [LibraryImport(LibraryName)]
    public static partial JPH_BroadPhaseLayerFilter* JPH_BroadPhaseLayerFilter_Create(void* userData);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BroadPhaseLayerFilter_Destroy(JPH_BroadPhaseLayerFilter* filter);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ObjectLayerFilter_SetProcs(JPH_ObjectLayerFilter_Procs* procs);

    [LibraryImport(LibraryName)]
    public static partial JPH_ObjectLayerFilter* JPH_ObjectLayerFilter_Create(void* userData);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ObjectLayerFilter_Destroy(JPH_ObjectLayerFilter* filter);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyFilter_SetProcs(JPH_BodyFilter_Procs* procs);

    [LibraryImport(LibraryName)]
    public static partial JPH_BodyFilter* JPH_BodyFilter_Create(void* userData);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyFilter_Destroy(JPH_BodyFilter* filter);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ShapeFilter_SetProcs(JPH_ShapeFilter_Procs* procs);

    [LibraryImport(LibraryName)]
    public static partial JPH_ShapeFilter* JPH_ShapeFilter_Create(void* userData);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ShapeFilter_Destroy(JPH_ShapeFilter* filter);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_ShapeFilter_GetBodyID2(JPH_ShapeFilter* filter);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ShapeFilter_SetBodyID2(JPH_ShapeFilter* filter, uint id);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SimShapeFilter_SetProcs(JPH_SimShapeFilter_Procs* procs);

    [LibraryImport(LibraryName)]
    public static partial JPH_SimShapeFilter* JPH_SimShapeFilter_Create(void* userData);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SimShapeFilter_Destroy(JPH_SimShapeFilter* filter);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ContactListener_SetProcs(JPH_ContactListener_Procs* procs);

    [LibraryImport(LibraryName)]
    public static partial JPH_ContactListener* JPH_ContactListener_Create(void* userData);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ContactListener_Destroy(JPH_ContactListener* listener);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyActivationListener_SetProcs(JPH_BodyActivationListener_Procs* procs);

    [LibraryImport(LibraryName)]
    public static partial JPH_BodyActivationListener* JPH_BodyActivationListener_Create(void* userData);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyActivationListener_Destroy(JPH_BodyActivationListener* listener);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyDrawFilter_SetProcs(JPH_BodyDrawFilter_Procs* procs);

    [LibraryImport(LibraryName)]
    public static partial JPH_BodyDrawFilter* JPH_BodyDrawFilter_Create(void* userData);

    [LibraryImport(LibraryName)]
    public static partial void JPH_BodyDrawFilter_Destroy(JPH_BodyDrawFilter* filter);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ContactManifold_GetWorldSpaceNormal(JPH_ContactManifold* manifold, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial float JPH_ContactManifold_GetPenetrationDepth(JPH_ContactManifold* manifold);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_ContactManifold_GetSubShapeID1(JPH_ContactManifold* manifold);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_ContactManifold_GetSubShapeID2(JPH_ContactManifold* manifold);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_ContactManifold_GetPointCount(JPH_ContactManifold* manifold);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ContactManifold_GetWorldSpaceContactPointOn1(JPH_ContactManifold* manifold, uint index, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_ContactManifold_GetWorldSpaceContactPointOn2(JPH_ContactManifold* manifold, uint index, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterBase_Destroy(JPH_CharacterBase* character);

    [LibraryImport(LibraryName)]
    public static partial float JPH_CharacterBase_GetCosMaxSlopeAngle(JPH_CharacterBase* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterBase_SetMaxSlopeAngle(JPH_CharacterBase* character, float maxSlopeAngle);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterBase_GetUp(JPH_CharacterBase* character, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterBase_SetUp(JPH_CharacterBase* character, JPH_Vec3* value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_CharacterBase_IsSlopeTooSteep(JPH_CharacterBase* character, JPH_Vec3* value);

    [LibraryImport(LibraryName)]
    public static partial JPH_Shape* JPH_CharacterBase_GetShape(JPH_CharacterBase* character);

    [LibraryImport(LibraryName)]
    public static partial JPH_GroundState JPH_CharacterBase_GetGroundState(JPH_CharacterBase* character);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_CharacterBase_IsSupported(JPH_CharacterBase* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterBase_GetGroundPosition(JPH_CharacterBase* character, JPH_Vec3* position);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterBase_GetGroundNormal(JPH_CharacterBase* character, JPH_Vec3* normal);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterBase_GetGroundVelocity(JPH_CharacterBase* character, JPH_Vec3* velocity);

    [LibraryImport(LibraryName)]
    public static partial JPH_PhysicsMaterial* JPH_CharacterBase_GetGroundMaterial(JPH_CharacterBase* character);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_CharacterBase_GetGroundBodyId(JPH_CharacterBase* character);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_CharacterBase_GetGroundSubShapeId(JPH_CharacterBase* character);

    [LibraryImport(LibraryName)]
    public static partial ulong JPH_CharacterBase_GetGroundUserData(JPH_CharacterBase* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterSettings_Init(JPH_CharacterSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_Character* JPH_Character_Create(JPH_CharacterSettings* settings, JPH_Vec3* position, JPH_Quat* rotation, ulong userData, JPH_PhysicsSystem* system);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Character_AddToPhysicsSystem(JPH_Character* character, JPH_Activation activationMode, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Character_RemoveFromPhysicsSystem(JPH_Character* character, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Character_Activate(JPH_Character* character, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Character_PostSimulation(JPH_Character* character, float maxSeparationDistance, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Character_SetLinearAndAngularVelocity(JPH_Character* character, JPH_Vec3* linearVelocity, JPH_Vec3* angularVelocity, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Character_GetLinearVelocity(JPH_Character* character, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Character_SetLinearVelocity(JPH_Character* character, JPH_Vec3* value, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Character_AddLinearVelocity(JPH_Character* character, JPH_Vec3* value, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Character_AddImpulse(JPH_Character* character, JPH_Vec3* value, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_Character_GetBodyID(JPH_Character* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Character_GetPositionAndRotation(JPH_Character* character, JPH_Vec3* position, JPH_Quat* rotation, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Character_SetPositionAndRotation(JPH_Character* character, JPH_Vec3* position, JPH_Quat* rotation, JPH_Activation activationMode, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Character_GetPosition(JPH_Character* character, JPH_Vec3* position, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Character_SetPosition(JPH_Character* character, JPH_Vec3* position, JPH_Activation activationMode, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Character_GetRotation(JPH_Character* character, JPH_Quat* rotation, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Character_SetRotation(JPH_Character* character, JPH_Quat* rotation, JPH_Activation activationMode, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Character_GetCenterOfMassPosition(JPH_Character* character, JPH_Vec3* result, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Character_GetWorldTransform(JPH_Character* character, JPH_Mat4* result, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_Character_GetLayer(JPH_Character* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Character_SetLayer(JPH_Character* character, uint value, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Character_SetShape(JPH_Character* character, JPH_Shape* shape, float maxPenetrationDepth, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtualSettings_Init(JPH_CharacterVirtualSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_CharacterVirtual* JPH_CharacterVirtual_Create(JPH_CharacterVirtualSettings* settings, JPH_Vec3* position, JPH_Quat* rotation, ulong userData, JPH_PhysicsSystem* system);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_CharacterVirtual_GetID(JPH_CharacterVirtual* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_SetListener(JPH_CharacterVirtual* character, JPH_CharacterContactListener* listener);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_SetCharacterVsCharacterCollision(JPH_CharacterVirtual* character, JPH_CharacterVsCharacterCollision* characterVsCharacterCollision);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_GetLinearVelocity(JPH_CharacterVirtual* character, JPH_Vec3* velocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_SetLinearVelocity(JPH_CharacterVirtual* character, JPH_Vec3* velocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_GetPosition(JPH_CharacterVirtual* character, JPH_Vec3* position);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_SetPosition(JPH_CharacterVirtual* character, JPH_Vec3* position);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_GetRotation(JPH_CharacterVirtual* character, JPH_Quat* rotation);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_SetRotation(JPH_CharacterVirtual* character, JPH_Quat* rotation);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_GetWorldTransform(JPH_CharacterVirtual* character, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_GetCenterOfMassTransform(JPH_CharacterVirtual* character, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial float JPH_CharacterVirtual_GetMass(JPH_CharacterVirtual* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_SetMass(JPH_CharacterVirtual* character, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_CharacterVirtual_GetMaxStrength(JPH_CharacterVirtual* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_SetMaxStrength(JPH_CharacterVirtual* character, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_CharacterVirtual_GetPenetrationRecoverySpeed(JPH_CharacterVirtual* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_SetPenetrationRecoverySpeed(JPH_CharacterVirtual* character, float value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_CharacterVirtual_GetEnhancedInternalEdgeRemoval(JPH_CharacterVirtual* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_SetEnhancedInternalEdgeRemoval(JPH_CharacterVirtual* character, byte value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_CharacterVirtual_GetCharacterPadding(JPH_CharacterVirtual* character);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_CharacterVirtual_GetMaxNumHits(JPH_CharacterVirtual* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_SetMaxNumHits(JPH_CharacterVirtual* character, uint value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_CharacterVirtual_GetHitReductionCosMaxAngle(JPH_CharacterVirtual* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_SetHitReductionCosMaxAngle(JPH_CharacterVirtual* character, float value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_CharacterVirtual_GetMaxHitsExceeded(JPH_CharacterVirtual* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_GetShapeOffset(JPH_CharacterVirtual* character, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_SetShapeOffset(JPH_CharacterVirtual* character, JPH_Vec3* value);

    [LibraryImport(LibraryName)]
    public static partial ulong JPH_CharacterVirtual_GetUserData(JPH_CharacterVirtual* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_SetUserData(JPH_CharacterVirtual* character, ulong value);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_CharacterVirtual_GetInnerBodyID(JPH_CharacterVirtual* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_CancelVelocityTowardsSteepSlopes(JPH_CharacterVirtual* character, JPH_Vec3* desiredVelocity, JPH_Vec3* velocity);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_StartTrackingContactChanges(JPH_CharacterVirtual* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_FinishTrackingContactChanges(JPH_CharacterVirtual* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_Update(JPH_CharacterVirtual* character, float deltaTime, uint layer, JPH_PhysicsSystem* system, JPH_BodyFilter* bodyFilter, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_ExtendedUpdate(JPH_CharacterVirtual* character, float deltaTime, JPH_ExtendedUpdateSettings* settings, uint layer, JPH_PhysicsSystem* system, JPH_BodyFilter* bodyFilter, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_RefreshContacts(JPH_CharacterVirtual* character, uint layer, JPH_PhysicsSystem* system, JPH_BodyFilter* bodyFilter, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_CharacterVirtual_CanWalkStairs(JPH_CharacterVirtual* character, JPH_Vec3* linearVelocity);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_CharacterVirtual_WalkStairs(JPH_CharacterVirtual* character, float deltaTime, JPH_Vec3* stepUp, JPH_Vec3* stepForward, JPH_Vec3* stepForwardTest, JPH_Vec3* stepDownExtra, uint layer, JPH_PhysicsSystem* system, JPH_BodyFilter* bodyFilter, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_CharacterVirtual_StickToFloor(JPH_CharacterVirtual* character, JPH_Vec3* stepDown, uint layer, JPH_PhysicsSystem* system, JPH_BodyFilter* bodyFilter, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_UpdateGroundVelocity(JPH_CharacterVirtual* character);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_CharacterVirtual_SetShape(JPH_CharacterVirtual* character, JPH_Shape* shape, float maxPenetrationDepth, uint layer, JPH_PhysicsSystem* system, JPH_BodyFilter* bodyFilter, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_SetInnerBodyShape(JPH_CharacterVirtual* character, JPH_Shape* shape);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_CharacterVirtual_GetNumActiveContacts(JPH_CharacterVirtual* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVirtual_GetActiveContact(JPH_CharacterVirtual* character, uint index, JPH_CharacterVirtualContact* result);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_CharacterVirtual_HasCollidedWithBody(JPH_CharacterVirtual* character, uint body);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_CharacterVirtual_HasCollidedWith(JPH_CharacterVirtual* character, uint other);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_CharacterVirtual_HasCollidedWithCharacter(JPH_CharacterVirtual* character, JPH_CharacterVirtual* other);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterContactListener_SetProcs(JPH_CharacterContactListener_Procs* procs);

    [LibraryImport(LibraryName)]
    public static partial JPH_CharacterContactListener* JPH_CharacterContactListener_Create(void* userData);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterContactListener_Destroy(JPH_CharacterContactListener* listener);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVsCharacterCollision_SetProcs(JPH_CharacterVsCharacterCollision_Procs* procs);

    [LibraryImport(LibraryName)]
    public static partial JPH_CharacterVsCharacterCollision* JPH_CharacterVsCharacterCollision_Create(void* userData);

    [LibraryImport(LibraryName)]
    public static partial JPH_CharacterVsCharacterCollision* JPH_CharacterVsCharacterCollision_CreateSimple();

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVsCharacterCollisionSimple_AddCharacter(JPH_CharacterVsCharacterCollision* characterVsCharacter, JPH_CharacterVirtual* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVsCharacterCollisionSimple_RemoveCharacter(JPH_CharacterVsCharacterCollision* characterVsCharacter, JPH_CharacterVirtual* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_CharacterVsCharacterCollision_Destroy(JPH_CharacterVsCharacterCollision* listener);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_CollisionDispatch_CollideShapeVsShape(JPH_Shape* shape1, JPH_Shape* shape2, JPH_Vec3* scale1, JPH_Vec3* scale2, JPH_Mat4* centerOfMassTransform1, JPH_Mat4* centerOfMassTransform2, JPH_CollideShapeSettings* collideShapeSettings, delegate* unmanaged[Cdecl]<void*, JPH_CollideShapeResult*, float> callback, void* userData, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_CollisionDispatch_CastShapeVsShapeLocalSpace(JPH_Vec3* direction, JPH_Shape* shape1, JPH_Shape* shape2, JPH_Vec3* scale1InShape2LocalSpace, JPH_Vec3* scale2, JPH_Mat4* centerOfMassTransform1InShape2LocalSpace, JPH_Mat4* centerOfMassWorldTransform2, JPH_ShapeCastSettings* shapeCastSettings, delegate* unmanaged[Cdecl]<void*, JPH_ShapeCastResult*, float> callback, void* userData, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_CollisionDispatch_CastShapeVsShapeWorldSpace(JPH_Vec3* direction, JPH_Shape* shape1, JPH_Shape* shape2, JPH_Vec3* scale1, JPH_Vec3* inScale2, JPH_Mat4* centerOfMassWorldTransform1, JPH_Mat4* centerOfMassWorldTransform2, JPH_ShapeCastSettings* shapeCastSettings, delegate* unmanaged[Cdecl]<void*, JPH_ShapeCastResult*, float> callback, void* userData, JPH_ShapeFilter* shapeFilter);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_SetProcs(JPH_DebugRenderer_Procs* procs);

    [LibraryImport(LibraryName)]
    public static partial JPH_DebugRenderer* JPH_DebugRenderer_Create(void* userData);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_Destroy(JPH_DebugRenderer* renderer);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_NextFrame(JPH_DebugRenderer* renderer);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_SetCameraPos(JPH_DebugRenderer* renderer, JPH_Vec3* position);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawLine(JPH_DebugRenderer* renderer, JPH_Vec3* from, JPH_Vec3* to, uint color);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawWireBox(JPH_DebugRenderer* renderer, JPH_AABox* box, uint color);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawWireBox2(JPH_DebugRenderer* renderer, JPH_Mat4* matrix, JPH_AABox* box, uint color);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawMarker(JPH_DebugRenderer* renderer, JPH_Vec3* position, uint color, float size);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawArrow(JPH_DebugRenderer* renderer, JPH_Vec3* from, JPH_Vec3* to, uint color, float size);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawCoordinateSystem(JPH_DebugRenderer* renderer, JPH_Mat4* matrix, float size);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawPlane(JPH_DebugRenderer* renderer, JPH_Vec3* point, JPH_Vec3* normal, uint color, float size);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawWireTriangle(JPH_DebugRenderer* renderer, JPH_Vec3* v1, JPH_Vec3* v2, JPH_Vec3* v3, uint color);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawWireSphere(JPH_DebugRenderer* renderer, JPH_Vec3* center, float radius, uint color, int level);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawWireUnitSphere(JPH_DebugRenderer* renderer, JPH_Mat4* matrix, uint color, int level);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawTriangle(JPH_DebugRenderer* renderer, JPH_Vec3* v1, JPH_Vec3* v2, JPH_Vec3* v3, uint color, JPH_DebugRenderer_CastShadow castShadow);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawBox(JPH_DebugRenderer* renderer, JPH_AABox* box, uint color, JPH_DebugRenderer_CastShadow castShadow, JPH_DebugRenderer_DrawMode drawMode);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawBox2(JPH_DebugRenderer* renderer, JPH_Mat4* matrix, JPH_AABox* box, uint color, JPH_DebugRenderer_CastShadow castShadow, JPH_DebugRenderer_DrawMode drawMode);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawSphere(JPH_DebugRenderer* renderer, JPH_Vec3* center, float radius, uint color, JPH_DebugRenderer_CastShadow castShadow, JPH_DebugRenderer_DrawMode drawMode);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawUnitSphere(JPH_DebugRenderer* renderer, JPH_Mat4 matrix, uint color, JPH_DebugRenderer_CastShadow castShadow, JPH_DebugRenderer_DrawMode drawMode);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawCapsule(JPH_DebugRenderer* renderer, JPH_Mat4* matrix, float halfHeightOfCylinder, float radius, uint color, JPH_DebugRenderer_CastShadow castShadow, JPH_DebugRenderer_DrawMode drawMode);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawCylinder(JPH_DebugRenderer* renderer, JPH_Mat4* matrix, float halfHeight, float radius, uint color, JPH_DebugRenderer_CastShadow castShadow, JPH_DebugRenderer_DrawMode drawMode);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawOpenCone(JPH_DebugRenderer* renderer, JPH_Vec3* top, JPH_Vec3* axis, JPH_Vec3* perpendicular, float halfAngle, float length, uint color, JPH_DebugRenderer_CastShadow castShadow, JPH_DebugRenderer_DrawMode drawMode);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawSwingConeLimits(JPH_DebugRenderer* renderer, JPH_Mat4* matrix, float swingYHalfAngle, float swingZHalfAngle, float edgeLength, uint color, JPH_DebugRenderer_CastShadow castShadow, JPH_DebugRenderer_DrawMode drawMode);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawSwingPyramidLimits(JPH_DebugRenderer* renderer, JPH_Mat4* matrix, float minSwingYAngle, float maxSwingYAngle, float minSwingZAngle, float maxSwingZAngle, float edgeLength, uint color, JPH_DebugRenderer_CastShadow castShadow, JPH_DebugRenderer_DrawMode drawMode);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawPie(JPH_DebugRenderer* renderer, JPH_Vec3* center, float radius, JPH_Vec3* normal, JPH_Vec3* axis, float minAngle, float maxAngle, uint color, JPH_DebugRenderer_CastShadow castShadow, JPH_DebugRenderer_DrawMode drawMode);

    [LibraryImport(LibraryName)]
    public static partial void JPH_DebugRenderer_DrawTaperedCylinder(JPH_DebugRenderer* renderer, JPH_Mat4* inMatrix, float top, float bottom, float topRadius, float bottomRadius, uint color, JPH_DebugRenderer_CastShadow castShadow, JPH_DebugRenderer_DrawMode drawMode);

    [LibraryImport(LibraryName)]
    public static partial JPH_Skeleton* JPH_Skeleton_Create();

    [LibraryImport(LibraryName)]
    public static partial void JPH_Skeleton_Destroy(JPH_Skeleton* skeleton);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_Skeleton_AddJoint(JPH_Skeleton* skeleton, byte* name);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_Skeleton_AddJoint2(JPH_Skeleton* skeleton, byte* name, int parentIndex);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_Skeleton_AddJoint3(JPH_Skeleton* skeleton, byte* name, byte* parentName);

    [LibraryImport(LibraryName)]
    public static partial int JPH_Skeleton_GetJointCount(JPH_Skeleton* skeleton);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Skeleton_GetJoint(JPH_Skeleton* skeleton, int index, JPH_SkeletonJoint* joint);

    [LibraryImport(LibraryName)]
    public static partial int JPH_Skeleton_GetJointIndex(JPH_Skeleton* skeleton, byte* name);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Skeleton_CalculateParentJointIndices(JPH_Skeleton* skeleton);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Skeleton_AreJointsCorrectlyOrdered(JPH_Skeleton* skeleton);

    [LibraryImport(LibraryName)]
    public static partial JPH_SkeletonPose* JPH_SkeletonPose_Create();

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletonPose_Destroy(JPH_SkeletonPose* pose);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletonPose_SetSkeleton(JPH_SkeletonPose* pose, JPH_Skeleton* skeleton);

    [LibraryImport(LibraryName)]
    public static partial JPH_Skeleton* JPH_SkeletonPose_GetSkeleton(JPH_SkeletonPose* pose);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletonPose_SetRootOffset(JPH_SkeletonPose* pose, JPH_Vec3* offset);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletonPose_GetRootOffset(JPH_SkeletonPose* pose, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial int JPH_SkeletonPose_GetJointCount(JPH_SkeletonPose* pose);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletonPose_GetJointState(JPH_SkeletonPose* pose, int index, JPH_Vec3* outTranslation, JPH_Quat* outRotation);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletonPose_SetJointState(JPH_SkeletonPose* pose, int index, JPH_Vec3* translation, JPH_Quat* rotation);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletonPose_GetJointMatrix(JPH_SkeletonPose* pose, int index, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletonPose_SetJointMatrix(JPH_SkeletonPose* pose, int index, JPH_Mat4* matrix);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletonPose_GetJointMatrices(JPH_SkeletonPose* pose, JPH_Mat4* outMatrices, int count);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletonPose_SetJointMatrices(JPH_SkeletonPose* pose, JPH_Mat4* matrices, int count);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletonPose_CalculateJointMatrices(JPH_SkeletonPose* pose);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletonPose_CalculateJointStates(JPH_SkeletonPose* pose);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletonPose_CalculateLocalSpaceJointMatrices(JPH_SkeletonPose* pose, JPH_Mat4* outMatrices);

    [LibraryImport(LibraryName)]
    public static partial JPH_SkeletalAnimation* JPH_SkeletalAnimation_Create();

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletalAnimation_Destroy(JPH_SkeletalAnimation* animation);

    [LibraryImport(LibraryName)]
    public static partial float JPH_SkeletalAnimation_GetDuration(JPH_SkeletalAnimation* animation);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_SkeletalAnimation_IsLooping(JPH_SkeletalAnimation* animation);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletalAnimation_SetIsLooping(JPH_SkeletalAnimation* animation, byte looping);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletalAnimation_ScaleJoints(JPH_SkeletalAnimation* animation, float scale);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletalAnimation_Sample(JPH_SkeletalAnimation* animation, float time, JPH_SkeletonPose* pose);

    [LibraryImport(LibraryName)]
    public static partial int JPH_SkeletalAnimation_GetAnimatedJointCount(JPH_SkeletalAnimation* animation);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletalAnimation_AddAnimatedJoint(JPH_SkeletalAnimation* animation, byte* jointName);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletalAnimation_AddKeyframe(JPH_SkeletalAnimation* animation, int jointIndex, float time, JPH_Vec3* translation, JPH_Quat* rotation);

    [LibraryImport(LibraryName)]
    public static partial JPH_SkeletonMapper* JPH_SkeletonMapper_Create();

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletonMapper_Destroy(JPH_SkeletonMapper* mapper);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletonMapper_Initialize(JPH_SkeletonMapper* mapper, JPH_Skeleton* skeleton1, JPH_Mat4* neutralPose1, JPH_Skeleton* skeleton2, JPH_Mat4* neutralPose2);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletonMapper_LockAllTranslations(JPH_SkeletonMapper* mapper, JPH_Skeleton* skeleton2, JPH_Mat4* neutralPose2);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletonMapper_LockTranslations(JPH_SkeletonMapper* mapper, JPH_Skeleton* skeleton2, byte* lockedTranslations, JPH_Mat4* neutralPose2);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletonMapper_Map(JPH_SkeletonMapper* mapper, JPH_Mat4* pose1ModelSpace, JPH_Mat4* pose2LocalSpace, JPH_Mat4* outPose2ModelSpace);

    [LibraryImport(LibraryName)]
    public static partial void JPH_SkeletonMapper_MapReverse(JPH_SkeletonMapper* mapper, JPH_Mat4* pose2ModelSpace, JPH_Mat4* outPose1ModelSpace);

    [LibraryImport(LibraryName)]
    public static partial int JPH_SkeletonMapper_GetMappedJointIndex(JPH_SkeletonMapper* mapper, int joint1Index);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_SkeletonMapper_IsJointTranslationLocked(JPH_SkeletonMapper* mapper, int joint2Index);

    [LibraryImport(LibraryName)]
    public static partial JPH_RagdollSettings* JPH_RagdollSettings_Create();

    [LibraryImport(LibraryName)]
    public static partial void JPH_RagdollSettings_Destroy(JPH_RagdollSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_Skeleton* JPH_RagdollSettings_GetSkeleton(JPH_RagdollSettings* character);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RagdollSettings_SetSkeleton(JPH_RagdollSettings* character, JPH_Skeleton* skeleton);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_RagdollSettings_Stabilize(JPH_RagdollSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RagdollSettings_DisableParentChildCollisions(JPH_RagdollSettings* settings, JPH_Mat4* jointMatrices, float minSeparationDistance);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RagdollSettings_CalculateBodyIndexToConstraintIndex(JPH_RagdollSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial int JPH_RagdollSettings_GetConstraintIndexForBodyIndex(JPH_RagdollSettings* settings, int bodyIndex);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RagdollSettings_CalculateConstraintIndexToBodyIdxPair(JPH_RagdollSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RagdollSettings_ResizeParts(JPH_RagdollSettings* settings, int count);

    [LibraryImport(LibraryName)]
    public static partial int JPH_RagdollSettings_GetPartCount(JPH_RagdollSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RagdollSettings_SetPartShape(JPH_RagdollSettings* settings, int partIndex, JPH_Shape* shape);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RagdollSettings_SetPartPosition(JPH_RagdollSettings* settings, int partIndex, JPH_Vec3* position);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RagdollSettings_SetPartRotation(JPH_RagdollSettings* settings, int partIndex, JPH_Quat* rotation);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RagdollSettings_SetPartMotionType(JPH_RagdollSettings* settings, int partIndex, JPH_MotionType motionType);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RagdollSettings_SetPartObjectLayer(JPH_RagdollSettings* settings, int partIndex, uint layer);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RagdollSettings_SetPartMassProperties(JPH_RagdollSettings* settings, int partIndex, float mass);

    [LibraryImport(LibraryName)]
    public static partial void JPH_RagdollSettings_SetPartToParent(JPH_RagdollSettings* settings, int partIndex, JPH_SwingTwistConstraintSettings* constraintSettings);

    [LibraryImport(LibraryName)]
    public static partial JPH_Ragdoll* JPH_RagdollSettings_CreateRagdoll(JPH_RagdollSettings* settings, JPH_PhysicsSystem* system, uint collisionGroup, ulong userData);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Ragdoll_Destroy(JPH_Ragdoll* ragdoll);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Ragdoll_AddToPhysicsSystem(JPH_Ragdoll* ragdoll, JPH_Activation activationMode, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Ragdoll_RemoveFromPhysicsSystem(JPH_Ragdoll* ragdoll, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Ragdoll_Activate(JPH_Ragdoll* ragdoll, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Ragdoll_IsActive(JPH_Ragdoll* ragdoll, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Ragdoll_ResetWarmStart(JPH_Ragdoll* ragdoll);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Ragdoll_SetPose(JPH_Ragdoll* ragdoll, JPH_SkeletonPose* pose, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Ragdoll_SetPose2(JPH_Ragdoll* ragdoll, JPH_Vec3* rootOffset, JPH_Mat4* jointMatrices, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Ragdoll_GetPose(JPH_Ragdoll* ragdoll, JPH_SkeletonPose* outPose, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Ragdoll_GetPose2(JPH_Ragdoll* ragdoll, JPH_Vec3* outRootOffset, JPH_Mat4* outJointMatrices, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Ragdoll_DriveToPoseUsingMotors(JPH_Ragdoll* ragdoll, JPH_SkeletonPose* pose);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Ragdoll_DriveToPoseUsingKinematics(JPH_Ragdoll* ragdoll, JPH_SkeletonPose* pose, float deltaTime, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial int JPH_Ragdoll_GetBodyCount(JPH_Ragdoll* ragdoll);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_Ragdoll_GetBodyID(JPH_Ragdoll* ragdoll, int bodyIndex);

    [LibraryImport(LibraryName)]
    public static partial int JPH_Ragdoll_GetConstraintCount(JPH_Ragdoll* ragdoll);

    [LibraryImport(LibraryName)]
    public static partial JPH_TwoBodyConstraint* JPH_Ragdoll_GetConstraint(JPH_Ragdoll* ragdoll, int constraintIndex);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Ragdoll_GetRootTransform(JPH_Ragdoll* ragdoll, JPH_Vec3* outPosition, JPH_Quat* outRotation, byte lockBodies);

    [LibraryImport(LibraryName)]
    public static partial JPH_RagdollSettings* JPH_Ragdoll_GetRagdollSettings(JPH_Ragdoll* ragdoll);

    [LibraryImport(LibraryName)]
    public static partial void JPH_EstimateCollisionResponse(JPH_Body* body1, JPH_Body* body2, JPH_ContactManifold* manifold, float combinedFriction, float combinedRestitution, float minVelocityForRestitution, uint numIterations, JPH_CollisionEstimationResult* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleConstraintSettings_Init(JPH_VehicleConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_VehicleConstraint* JPH_VehicleConstraint_Create(JPH_Body* body, JPH_VehicleConstraintSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_PhysicsStepListener* JPH_VehicleConstraint_AsPhysicsStepListener(JPH_VehicleConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleConstraint_SetMaxPitchRollAngle(JPH_VehicleConstraint* constraint, float maxPitchRollAngle);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleConstraint_SetVehicleCollisionTester(JPH_VehicleConstraint* constraint, JPH_VehicleCollisionTester* tester);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleConstraint_OverrideGravity(JPH_VehicleConstraint* constraint, JPH_Vec3* value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_VehicleConstraint_IsGravityOverridden(JPH_VehicleConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleConstraint_GetGravityOverride(JPH_VehicleConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleConstraint_ResetGravityOverride(JPH_VehicleConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleConstraint_GetLocalForward(JPH_VehicleConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleConstraint_GetLocalUp(JPH_VehicleConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleConstraint_GetWorldUp(JPH_VehicleConstraint* constraint, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial JPH_Body* JPH_VehicleConstraint_GetVehicleBody(JPH_VehicleConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial JPH_VehicleController* JPH_VehicleConstraint_GetController(JPH_VehicleConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_VehicleConstraint_GetWheelsCount(JPH_VehicleConstraint* constraint);

    [LibraryImport(LibraryName)]
    public static partial JPH_Wheel* JPH_VehicleConstraint_GetWheel(JPH_VehicleConstraint* constraint, uint index);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleConstraint_GetWheelLocalBasis(JPH_VehicleConstraint* constraint, JPH_Wheel* wheel, JPH_Vec3* outForward, JPH_Vec3* outUp, JPH_Vec3* outRight);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleConstraint_GetWheelLocalTransform(JPH_VehicleConstraint* constraint, uint wheelIndex, JPH_Vec3* wheelRight, JPH_Vec3* wheelUp, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleConstraint_GetWheelWorldTransform(JPH_VehicleConstraint* constraint, uint wheelIndex, JPH_Vec3* wheelRight, JPH_Vec3* wheelUp, JPH_Mat4* result);

    [LibraryImport(LibraryName)]
    public static partial JPH_WheelSettings* JPH_WheelSettings_Create();

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_Destroy(JPH_WheelSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_GetPosition(JPH_WheelSettings* settings, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_SetPosition(JPH_WheelSettings* settings, JPH_Vec3* value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_GetSuspensionForcePoint(JPH_WheelSettings* settings, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_SetSuspensionForcePoint(JPH_WheelSettings* settings, JPH_Vec3* value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_GetSuspensionDirection(JPH_WheelSettings* settings, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_SetSuspensionDirection(JPH_WheelSettings* settings, JPH_Vec3* value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_GetSteeringAxis(JPH_WheelSettings* settings, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_SetSteeringAxis(JPH_WheelSettings* settings, JPH_Vec3* value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_GetWheelUp(JPH_WheelSettings* settings, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_SetWheelUp(JPH_WheelSettings* settings, JPH_Vec3* value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_GetWheelForward(JPH_WheelSettings* settings, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_SetWheelForward(JPH_WheelSettings* settings, JPH_Vec3* value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_WheelSettings_GetSuspensionMinLength(JPH_WheelSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_SetSuspensionMinLength(JPH_WheelSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_WheelSettings_GetSuspensionMaxLength(JPH_WheelSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_SetSuspensionMaxLength(JPH_WheelSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_WheelSettings_GetSuspensionPreloadLength(JPH_WheelSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_SetSuspensionPreloadLength(JPH_WheelSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_GetSuspensionSpring(JPH_WheelSettings* settings, JPH_SpringSettings* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_SetSuspensionSpring(JPH_WheelSettings* settings, JPH_SpringSettings* springSettings);

    [LibraryImport(LibraryName)]
    public static partial float JPH_WheelSettings_GetRadius(JPH_WheelSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_SetRadius(JPH_WheelSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_WheelSettings_GetWidth(JPH_WheelSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_SetWidth(JPH_WheelSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_WheelSettings_GetEnableSuspensionForcePoint(JPH_WheelSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettings_SetEnableSuspensionForcePoint(JPH_WheelSettings* settings, byte value);

    [LibraryImport(LibraryName)]
    public static partial JPH_Wheel* JPH_Wheel_Create(JPH_WheelSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Wheel_Destroy(JPH_Wheel* wheel);

    [LibraryImport(LibraryName)]
    public static partial JPH_WheelSettings* JPH_Wheel_GetSettings(JPH_Wheel* wheel);

    [LibraryImport(LibraryName)]
    public static partial float JPH_Wheel_GetAngularVelocity(JPH_Wheel* wheel);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Wheel_SetAngularVelocity(JPH_Wheel* wheel, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_Wheel_GetRotationAngle(JPH_Wheel* wheel);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Wheel_SetRotationAngle(JPH_Wheel* wheel, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_Wheel_GetSteerAngle(JPH_Wheel* wheel);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Wheel_SetSteerAngle(JPH_Wheel* wheel, float value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Wheel_HasContact(JPH_Wheel* wheel);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_Wheel_GetContactBodyID(JPH_Wheel* wheel);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_Wheel_GetContactSubShapeID(JPH_Wheel* wheel);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Wheel_GetContactPosition(JPH_Wheel* wheel, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Wheel_GetContactPointVelocity(JPH_Wheel* wheel, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Wheel_GetContactNormal(JPH_Wheel* wheel, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Wheel_GetContactLongitudinal(JPH_Wheel* wheel, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_Wheel_GetContactLateral(JPH_Wheel* wheel, JPH_Vec3* result);

    [LibraryImport(LibraryName)]
    public static partial float JPH_Wheel_GetSuspensionLength(JPH_Wheel* wheel);

    [LibraryImport(LibraryName)]
    public static partial float JPH_Wheel_GetSuspensionLambda(JPH_Wheel* wheel);

    [LibraryImport(LibraryName)]
    public static partial float JPH_Wheel_GetLongitudinalLambda(JPH_Wheel* wheel);

    [LibraryImport(LibraryName)]
    public static partial float JPH_Wheel_GetLateralLambda(JPH_Wheel* wheel);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_Wheel_HasHitHardPoint(JPH_Wheel* wheel);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleAntiRollBar_Init(JPH_VehicleAntiRollBar* antiRollBar);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleEngineSettings_Init(JPH_VehicleEngineSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleEngine_ClampRPM(JPH_VehicleEngine* engine);

    [LibraryImport(LibraryName)]
    public static partial float JPH_VehicleEngine_GetCurrentRPM(JPH_VehicleEngine* engine);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleEngine_SetCurrentRPM(JPH_VehicleEngine* engine, float rpm);

    [LibraryImport(LibraryName)]
    public static partial float JPH_VehicleEngine_GetAngularVelocity(JPH_VehicleEngine* engine);

    [LibraryImport(LibraryName)]
    public static partial float JPH_VehicleEngine_GetTorque(JPH_VehicleEngine* engine, float acceleration);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleEngine_ApplyTorque(JPH_VehicleEngine* engine, float torque, float deltaTime);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleEngine_ApplyDamping(JPH_VehicleEngine* engine, float deltaTime);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_VehicleEngine_AllowSleep(JPH_VehicleEngine* engine);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleDifferentialSettings_Init(JPH_VehicleDifferentialSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_VehicleTransmissionSettings* JPH_VehicleTransmissionSettings_Create();

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleTransmissionSettings_Destroy(JPH_VehicleTransmissionSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_TransmissionMode JPH_VehicleTransmissionSettings_GetMode(JPH_VehicleTransmissionSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleTransmissionSettings_SetMode(JPH_VehicleTransmissionSettings* settings, JPH_TransmissionMode value);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_VehicleTransmissionSettings_GetGearRatioCount(JPH_VehicleTransmissionSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial float JPH_VehicleTransmissionSettings_GetGearRatio(JPH_VehicleTransmissionSettings* settings, uint index);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleTransmissionSettings_SetGearRatio(JPH_VehicleTransmissionSettings* settings, uint index, float value);

    [LibraryImport(LibraryName)]
    public static partial float* JPH_VehicleTransmissionSettings_GetGearRatios(JPH_VehicleTransmissionSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleTransmissionSettings_SetGearRatios(JPH_VehicleTransmissionSettings* settings, float* values, uint count);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_VehicleTransmissionSettings_GetReverseGearRatioCount(JPH_VehicleTransmissionSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial float JPH_VehicleTransmissionSettings_GetReverseGearRatio(JPH_VehicleTransmissionSettings* settings, uint index);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleTransmissionSettings_SetReverseGearRatio(JPH_VehicleTransmissionSettings* settings, uint index, float value);

    [LibraryImport(LibraryName)]
    public static partial float* JPH_VehicleTransmissionSettings_GetReverseGearRatios(JPH_VehicleTransmissionSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleTransmissionSettings_SetReverseGearRatios(JPH_VehicleTransmissionSettings* settings, float* values, uint count);

    [LibraryImport(LibraryName)]
    public static partial float JPH_VehicleTransmissionSettings_GetSwitchTime(JPH_VehicleTransmissionSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleTransmissionSettings_SetSwitchTime(JPH_VehicleTransmissionSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_VehicleTransmissionSettings_GetClutchReleaseTime(JPH_VehicleTransmissionSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleTransmissionSettings_SetClutchReleaseTime(JPH_VehicleTransmissionSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_VehicleTransmissionSettings_GetSwitchLatency(JPH_VehicleTransmissionSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleTransmissionSettings_SetSwitchLatency(JPH_VehicleTransmissionSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_VehicleTransmissionSettings_GetShiftUpRPM(JPH_VehicleTransmissionSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleTransmissionSettings_SetShiftUpRPM(JPH_VehicleTransmissionSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_VehicleTransmissionSettings_GetShiftDownRPM(JPH_VehicleTransmissionSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleTransmissionSettings_SetShiftDownRPM(JPH_VehicleTransmissionSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_VehicleTransmissionSettings_GetClutchStrength(JPH_VehicleTransmissionSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleTransmissionSettings_SetClutchStrength(JPH_VehicleTransmissionSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleTransmission_Set(JPH_VehicleTransmission* transmission, int currentGear, float clutchFriction);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleTransmission_Update(JPH_VehicleTransmission* transmission, float deltaTime, float currentRPM, float forwardInput, byte canShiftUp);

    [LibraryImport(LibraryName)]
    public static partial int JPH_VehicleTransmission_GetCurrentGear(JPH_VehicleTransmission* transmission);

    [LibraryImport(LibraryName)]
    public static partial float JPH_VehicleTransmission_GetClutchFriction(JPH_VehicleTransmission* transmission);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_VehicleTransmission_IsSwitchingGear(JPH_VehicleTransmission* transmission);

    [LibraryImport(LibraryName)]
    public static partial float JPH_VehicleTransmission_GetCurrentRatio(JPH_VehicleTransmission* transmission);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_VehicleTransmission_AllowSleep(JPH_VehicleTransmission* transmission);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleCollisionTester_Destroy(JPH_VehicleCollisionTester* tester);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_VehicleCollisionTester_GetObjectLayer(JPH_VehicleCollisionTester* tester);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleCollisionTester_SetObjectLayer(JPH_VehicleCollisionTester* tester, uint value);

    [LibraryImport(LibraryName)]
    public static partial JPH_VehicleCollisionTesterRay* JPH_VehicleCollisionTesterRay_Create(uint layer, JPH_Vec3* up, float maxSlopeAngle);

    [LibraryImport(LibraryName)]
    public static partial JPH_VehicleCollisionTesterCastSphere* JPH_VehicleCollisionTesterCastSphere_Create(uint layer, float radius, JPH_Vec3* up, float maxSlopeAngle);

    [LibraryImport(LibraryName)]
    public static partial JPH_VehicleCollisionTesterCastCylinder* JPH_VehicleCollisionTesterCastCylinder_Create(uint layer, float convexRadiusFraction);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleControllerSettings_Destroy(JPH_VehicleControllerSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_VehicleConstraint* JPH_VehicleController_GetConstraint(JPH_VehicleController* controller);

    [LibraryImport(LibraryName)]
    public static partial JPH_WheelSettingsWV* JPH_WheelSettingsWV_Create();

    [LibraryImport(LibraryName)]
    public static partial float JPH_WheelSettingsWV_GetInertia(JPH_WheelSettingsWV* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettingsWV_SetInertia(JPH_WheelSettingsWV* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_WheelSettingsWV_GetAngularDamping(JPH_WheelSettingsWV* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettingsWV_SetAngularDamping(JPH_WheelSettingsWV* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_WheelSettingsWV_GetMaxSteerAngle(JPH_WheelSettingsWV* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettingsWV_SetMaxSteerAngle(JPH_WheelSettingsWV* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial JPH_LinearCurve* JPH_WheelSettingsWV_GetLongitudinalFriction(JPH_WheelSettingsWV* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettingsWV_SetLongitudinalFriction(JPH_WheelSettingsWV* settings, JPH_LinearCurve* value);

    [LibraryImport(LibraryName)]
    public static partial JPH_LinearCurve* JPH_WheelSettingsWV_GetLateralFriction(JPH_WheelSettingsWV* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettingsWV_SetLateralFriction(JPH_WheelSettingsWV* settings, JPH_LinearCurve* value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_WheelSettingsWV_GetMaxBrakeTorque(JPH_WheelSettingsWV* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettingsWV_SetMaxBrakeTorque(JPH_WheelSettingsWV* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_WheelSettingsWV_GetMaxHandBrakeTorque(JPH_WheelSettingsWV* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettingsWV_SetMaxHandBrakeTorque(JPH_WheelSettingsWV* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial JPH_WheelWV* JPH_WheelWV_Create(JPH_WheelSettingsWV* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_WheelSettingsWV* JPH_WheelWV_GetSettings(JPH_WheelWV* wheel);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelWV_ApplyTorque(JPH_WheelWV* wheel, float torque, float deltaTime);

    [LibraryImport(LibraryName)]
    public static partial JPH_WheeledVehicleControllerSettings* JPH_WheeledVehicleControllerSettings_Create();

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheeledVehicleControllerSettings_GetEngine(JPH_WheeledVehicleControllerSettings* settings, JPH_VehicleEngineSettings* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheeledVehicleControllerSettings_SetEngine(JPH_WheeledVehicleControllerSettings* settings, JPH_VehicleEngineSettings* value);

    [LibraryImport(LibraryName)]
    public static partial JPH_VehicleTransmissionSettings* JPH_WheeledVehicleControllerSettings_GetTransmission(JPH_WheeledVehicleControllerSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheeledVehicleControllerSettings_SetTransmission(JPH_WheeledVehicleControllerSettings* settings, JPH_VehicleTransmissionSettings* value);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_WheeledVehicleControllerSettings_GetDifferentialsCount(JPH_WheeledVehicleControllerSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheeledVehicleControllerSettings_SetDifferentialsCount(JPH_WheeledVehicleControllerSettings* settings, uint count);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheeledVehicleControllerSettings_GetDifferential(JPH_WheeledVehicleControllerSettings* settings, uint index, JPH_VehicleDifferentialSettings* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheeledVehicleControllerSettings_SetDifferential(JPH_WheeledVehicleControllerSettings* settings, uint index, JPH_VehicleDifferentialSettings* value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheeledVehicleControllerSettings_SetDifferentials(JPH_WheeledVehicleControllerSettings* settings, JPH_VehicleDifferentialSettings* values, uint count);

    [LibraryImport(LibraryName)]
    public static partial float JPH_WheeledVehicleControllerSettings_GetDifferentialLimitedSlipRatio(JPH_WheeledVehicleControllerSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheeledVehicleControllerSettings_SetDifferentialLimitedSlipRatio(JPH_WheeledVehicleControllerSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheeledVehicleController_SetDriverInput(JPH_WheeledVehicleController* controller, float forward, float right, float brake, float handBrake);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheeledVehicleController_SetForwardInput(JPH_WheeledVehicleController* controller, float forward);

    [LibraryImport(LibraryName)]
    public static partial float JPH_WheeledVehicleController_GetForwardInput(JPH_WheeledVehicleController* controller);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheeledVehicleController_SetRightInput(JPH_WheeledVehicleController* controller, float rightRatio);

    [LibraryImport(LibraryName)]
    public static partial float JPH_WheeledVehicleController_GetRightInput(JPH_WheeledVehicleController* controller);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheeledVehicleController_SetBrakeInput(JPH_WheeledVehicleController* controller, float brakeInput);

    [LibraryImport(LibraryName)]
    public static partial float JPH_WheeledVehicleController_GetBrakeInput(JPH_WheeledVehicleController* controller);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheeledVehicleController_SetHandBrakeInput(JPH_WheeledVehicleController* controller, float handBrakeInput);

    [LibraryImport(LibraryName)]
    public static partial float JPH_WheeledVehicleController_GetHandBrakeInput(JPH_WheeledVehicleController* controller);

    [LibraryImport(LibraryName)]
    public static partial float JPH_WheeledVehicleController_GetWheelSpeedAtClutch(JPH_WheeledVehicleController* controller);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheeledVehicleController_SetTireMaxImpulseCallback(JPH_WheeledVehicleController* controller, delegate* unmanaged[Cdecl]<void*, uint, float*, float*, float, float, float, float, float, float, void> tireMaxImpulseCallback, void* userData);

    [LibraryImport(LibraryName)]
    public static partial JPH_VehicleEngine* JPH_WheeledVehicleController_GetEngine(JPH_WheeledVehicleController* controller);

    [LibraryImport(LibraryName)]
    public static partial JPH_VehicleTransmission* JPH_WheeledVehicleController_GetTransmission(JPH_WheeledVehicleController* controller);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleTrackSettings_Init(JPH_VehicleTrackSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial float JPH_VehicleTrack_GetAngularVelocity(JPH_VehicleTrack* track);

    [LibraryImport(LibraryName)]
    public static partial void JPH_VehicleTrack_SetAngularVelocity(JPH_VehicleTrack* track, float velocity);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_VehicleTrack_GetDrivenWheel(JPH_VehicleTrack* track);

    [LibraryImport(LibraryName)]
    public static partial float JPH_VehicleTrack_GetInertia(JPH_VehicleTrack* track);

    [LibraryImport(LibraryName)]
    public static partial float JPH_VehicleTrack_GetAngularDamping(JPH_VehicleTrack* track);

    [LibraryImport(LibraryName)]
    public static partial float JPH_VehicleTrack_GetMaxBrakeTorque(JPH_VehicleTrack* track);

    [LibraryImport(LibraryName)]
    public static partial float JPH_VehicleTrack_GetDifferentialRatio(JPH_VehicleTrack* track);

    [LibraryImport(LibraryName)]
    public static partial JPH_VehicleTrack* JPH_TrackedVehicleController_GetTrack(JPH_TrackedVehicleController* controller, JPH_TrackSide side);

    [LibraryImport(LibraryName)]
    public static partial JPH_WheelSettingsTV* JPH_WheelSettingsTV_Create();

    [LibraryImport(LibraryName)]
    public static partial float JPH_WheelSettingsTV_GetLongitudinalFriction(JPH_WheelSettingsTV* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettingsTV_SetLongitudinalFriction(JPH_WheelSettingsTV* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_WheelSettingsTV_GetLateralFriction(JPH_WheelSettingsTV* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_WheelSettingsTV_SetLateralFriction(JPH_WheelSettingsTV* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial JPH_WheelTV* JPH_WheelTV_Create(JPH_WheelSettingsTV* settings);

    [LibraryImport(LibraryName)]
    public static partial JPH_WheelSettingsTV* JPH_WheelTV_GetSettings(JPH_WheelTV* wheel);

    [LibraryImport(LibraryName)]
    public static partial JPH_TrackedVehicleControllerSettings* JPH_TrackedVehicleControllerSettings_Create();

    [LibraryImport(LibraryName)]
    public static partial void JPH_TrackedVehicleControllerSettings_GetEngine(JPH_TrackedVehicleControllerSettings* settings, JPH_VehicleEngineSettings* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_TrackedVehicleControllerSettings_SetEngine(JPH_TrackedVehicleControllerSettings* settings, JPH_VehicleEngineSettings* value);

    [LibraryImport(LibraryName)]
    public static partial JPH_VehicleTransmissionSettings* JPH_TrackedVehicleControllerSettings_GetTransmission(JPH_TrackedVehicleControllerSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_TrackedVehicleControllerSettings_SetTransmission(JPH_TrackedVehicleControllerSettings* settings, JPH_VehicleTransmissionSettings* value);

    [LibraryImport(LibraryName)]
    public static partial void JPH_TrackedVehicleController_SetDriverInput(JPH_TrackedVehicleController* controller, float forward, float leftRatio, float rightRatio, float brake);

    [LibraryImport(LibraryName)]
    public static partial float JPH_TrackedVehicleController_GetForwardInput(JPH_TrackedVehicleController* controller);

    [LibraryImport(LibraryName)]
    public static partial void JPH_TrackedVehicleController_SetForwardInput(JPH_TrackedVehicleController* controller, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_TrackedVehicleController_GetLeftRatio(JPH_TrackedVehicleController* controller);

    [LibraryImport(LibraryName)]
    public static partial void JPH_TrackedVehicleController_SetLeftRatio(JPH_TrackedVehicleController* controller, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_TrackedVehicleController_GetRightRatio(JPH_TrackedVehicleController* controller);

    [LibraryImport(LibraryName)]
    public static partial void JPH_TrackedVehicleController_SetRightRatio(JPH_TrackedVehicleController* controller, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_TrackedVehicleController_GetBrakeInput(JPH_TrackedVehicleController* controller);

    [LibraryImport(LibraryName)]
    public static partial void JPH_TrackedVehicleController_SetBrakeInput(JPH_TrackedVehicleController* controller, float value);

    [LibraryImport(LibraryName)]
    public static partial JPH_VehicleEngine* JPH_TrackedVehicleController_GetEngine(JPH_TrackedVehicleController* controller);

    [LibraryImport(LibraryName)]
    public static partial JPH_VehicleTransmission* JPH_TrackedVehicleController_GetTransmission(JPH_TrackedVehicleController* controller);

    [LibraryImport(LibraryName)]
    public static partial JPH_MotorcycleControllerSettings* JPH_MotorcycleControllerSettings_Create();

    [LibraryImport(LibraryName)]
    public static partial float JPH_MotorcycleControllerSettings_GetMaxLeanAngle(JPH_MotorcycleControllerSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotorcycleControllerSettings_SetMaxLeanAngle(JPH_MotorcycleControllerSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_MotorcycleControllerSettings_GetLeanSpringConstant(JPH_MotorcycleControllerSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotorcycleControllerSettings_SetLeanSpringConstant(JPH_MotorcycleControllerSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_MotorcycleControllerSettings_GetLeanSpringDamping(JPH_MotorcycleControllerSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotorcycleControllerSettings_SetLeanSpringDamping(JPH_MotorcycleControllerSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_MotorcycleControllerSettings_GetLeanSpringIntegrationCoefficient(JPH_MotorcycleControllerSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotorcycleControllerSettings_SetLeanSpringIntegrationCoefficient(JPH_MotorcycleControllerSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_MotorcycleControllerSettings_GetLeanSpringIntegrationCoefficientDecay(JPH_MotorcycleControllerSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotorcycleControllerSettings_SetLeanSpringIntegrationCoefficientDecay(JPH_MotorcycleControllerSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_MotorcycleControllerSettings_GetLeanSmoothingFactor(JPH_MotorcycleControllerSettings* settings);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotorcycleControllerSettings_SetLeanSmoothingFactor(JPH_MotorcycleControllerSettings* settings, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_MotorcycleController_GetWheelBase(JPH_MotorcycleController* controller);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_MotorcycleController_IsLeanControllerEnabled(JPH_MotorcycleController* controller);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotorcycleController_EnableLeanController(JPH_MotorcycleController* controller, byte value);

    [LibraryImport(LibraryName)]
    public static partial byte JPH_MotorcycleController_IsLeanSteeringLimitEnabled(JPH_MotorcycleController* controller);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotorcycleController_EnableLeanSteeringLimit(JPH_MotorcycleController* controller, byte value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_MotorcycleController_GetLeanSpringConstant(JPH_MotorcycleController* controller);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotorcycleController_SetLeanSpringConstant(JPH_MotorcycleController* controller, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_MotorcycleController_GetLeanSpringDamping(JPH_MotorcycleController* controller);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotorcycleController_SetLeanSpringDamping(JPH_MotorcycleController* controller, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_MotorcycleController_GetLeanSpringIntegrationCoefficient(JPH_MotorcycleController* controller);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotorcycleController_SetLeanSpringIntegrationCoefficient(JPH_MotorcycleController* controller, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_MotorcycleController_GetLeanSpringIntegrationCoefficientDecay(JPH_MotorcycleController* controller);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotorcycleController_SetLeanSpringIntegrationCoefficientDecay(JPH_MotorcycleController* controller, float value);

    [LibraryImport(LibraryName)]
    public static partial float JPH_MotorcycleController_GetLeanSmoothingFactor(JPH_MotorcycleController* controller);

    [LibraryImport(LibraryName)]
    public static partial void JPH_MotorcycleController_SetLeanSmoothingFactor(JPH_MotorcycleController* controller, float value);

    [LibraryImport(LibraryName)]
    public static partial JPH_LinearCurve* JPH_LinearCurve_Create();

    [LibraryImport(LibraryName)]
    public static partial void JPH_LinearCurve_Destroy(JPH_LinearCurve* curve);

    [LibraryImport(LibraryName)]
    public static partial void JPH_LinearCurve_Clear(JPH_LinearCurve* curve);

    [LibraryImport(LibraryName)]
    public static partial void JPH_LinearCurve_Reserve(JPH_LinearCurve* curve, uint numPoints);

    [LibraryImport(LibraryName)]
    public static partial void JPH_LinearCurve_AddPoint(JPH_LinearCurve* curve, float x, float y);

    [LibraryImport(LibraryName)]
    public static partial void JPH_LinearCurve_Sort(JPH_LinearCurve* curve);

    [LibraryImport(LibraryName)]
    public static partial float JPH_LinearCurve_GetMinX(JPH_LinearCurve* curve);

    [LibraryImport(LibraryName)]
    public static partial float JPH_LinearCurve_GetMaxX(JPH_LinearCurve* curve);

    [LibraryImport(LibraryName)]
    public static partial float JPH_LinearCurve_GetValue(JPH_LinearCurve* curve, float x);

    [LibraryImport(LibraryName)]
    public static partial uint JPH_LinearCurve_GetPointCount(JPH_LinearCurve* curve);

    [LibraryImport(LibraryName)]
    public static partial void JPH_LinearCurve_GetPoint(JPH_LinearCurve* curve, uint index, JPH_Point* result);

    [LibraryImport(LibraryName)]
    public static partial void JPH_LinearCurve_GetPoints(JPH_LinearCurve* curve, JPH_Point* points, uint* count);

    [LibraryImport(LibraryName)]
    public static partial void* jcb_blob_data(jcb_blob* blob);

    [LibraryImport(LibraryName)]
    public static partial nuint jcb_blob_size(jcb_blob* blob);

    [LibraryImport(LibraryName)]
    public static partial void jcb_blob_destroy(jcb_blob* blob);

    [LibraryImport(LibraryName)]
    public static partial void jcb_convex_hull_settings_set_hull_tolerance(JPH_ConvexHullShapeSettings* settings, float tolerance);

    [LibraryImport(LibraryName)]
    public static partial jcb_blob* jcb_shape_save(JPH_Shape* shape);

    [LibraryImport(LibraryName)]
    public static partial JPH_Shape* jcb_shape_restore(void* data, nuint size);

    [LibraryImport(LibraryName)]
    public static partial jcb_blob* jcb_shape_triangles(JPH_Shape* shape);

    [LibraryImport(LibraryName)]
    public static partial jcb_blob* jcb_shape_world_triangles(JPH_Shape* shape, JPH_Vec3* position, JPH_Quat* rotation, JPH_Vec3* boxMin, JPH_Vec3* boxMax);
}
