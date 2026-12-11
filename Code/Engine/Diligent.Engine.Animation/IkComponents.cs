using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using static Diligent.Core.Math;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Animation;

/// Where an IK component stands: solving, waiting for its animator's first tick, or disabled by
/// what it cannot resolve (each disabled state logs once when it begins).
public enum IkStatus : byte
{
    Waiting,
    Solving,
    NoAnimator,
    UnknownBone,
    NotAChain,
}

public enum IkKind : byte
{
    TwoBone,
    Aim,
    Foot,
}

/// One component's solve, run by the animator's player as a pose modifier.
/// The manager fills it each frame (it holds its own copy: a component moves in its manager's
/// pool, this does not); the player runs it after the pose and writes back the result and, for
/// debug drawing, the chain in world space.
public sealed class IkModifier : IPoseModifier
{
    /// A planted foot within this of its ground counts as reached (metres).
    public const float FootReachTolerance = 1.0e-3f;

    public IkKind Kind = IkKind.TwoBone;
    public TwoBoneIkChain Chain = new TwoBoneIkChain();
    public TwoBoneIkSettings TwoBone = new TwoBoneIkSettings();
    public AimIkSettings Aim = new AimIkSettings();

    /// Aim.Up is computed from this model space point and the last bone, each solve.
    public bool AimUpIsPoint;
    public Float3 AimUpPoint = new Float3(0, 0, 0);
    public Float4x4 ModelToWorld = Float4x4.Identity();
    public Float4x4 WorldToModel = Float4x4.Identity();

    // ---- feet (IkKind.Foot) ----

    public int FootPelvis = -1;
    public FootIkSettings Foot = new FootIkSettings();
    public FootIkState FootState;
    public FootIkResult FootResult;

    /// The Beef held these as fixed buffers in the class; Core's inline arrays are the port's
    /// stand-in, and four is MaxFootIkLegs.
    public Buffer4<FootGround> FootGrounds;
    public Buffer4<bool> FootHitWorld;
    public Buffer4<Float3> FootGroundWorld;

    public float FootRayUp = 0.5f;
    public float FootRayDown = 0.75f;
    public uint FootGroupMask = 0xFFFFFFFF;

    /// This frame's seconds, handed over once.
    public float FootStep;

    /// The next evaluation probes and steps.
    public bool FootNewFrame;

    /// The scene's solid surface rays; null is no ground. BORROWED.
    public ISceneRayQuery? Rays;

    /// The last solve.
    public IkResult Result;
    public bool Solved;

    public Buffer16<int> Drawn;
    public Buffer16<Float3> ChainWorld;
    public int DrawnCount;

    /// Points per polyline; nought draws one polyline through them all.
    public int DrawnStride;

    /// Root first; the last one aims.
    public List<int> AimBones { get; } = [];

    public List<float> AimShares { get; } = [];

    public List<FootIkLeg> FootLegs { get; } = [];

    public void Apply(Skeleton skeleton, Span<BoneTransform> localPoses, ModelPoseCache model)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (Kind == IkKind.Foot)
        {
            ApplyFoot(skeleton, localPoses, model);
            return;
        }

        DrawnStride = 0;
        if (Kind == IkKind.TwoBone)
        {
            Result = InverseKinematics.SolveTwoBone(skeleton, localPoses, model, Chain, TwoBone);
            Drawn[0] = Chain.Start;
            Drawn[1] = Chain.Mid;
            Drawn[2] = Chain.End;
            DrawnCount = 3;
        }
        else
        {
            if (AimUpIsPoint && (AimBones.Count != 0))
            {
                Aim.Up = AimUpPoint
                    - InverseKinematics.Position(model.At(AimBones[AimBones.Count - 1]));
            }

            Result = InverseKinematics.SolveAim(skeleton, localPoses, model,
                CollectionsMarshal.AsSpan(AimBones),
                CollectionsMarshal.AsSpan(AimShares), Aim);
            DrawnCount = Min(AimBones.Count, InverseKinematics.MaxAimBones);
            for (int i = 0; i < DrawnCount; i++)
            {
                Drawn[i] = AimBones[i];
            }
        }

        DrawnToWorld(model);
    }

    private void DrawnToWorld(ModelPoseCache model)
    {
        for (int i = 0; i < DrawnCount; i++)
        {
            ChainWorld[i] = TransformPoint(InverseKinematics.Position(model.At(Drawn[i])),
                ModelToWorld);
        }

        Solved = true;
    }

    /// Feet: probe the ground under the animated feet once a frame (a second evaluation in the
    /// same frame reuses the hits and holds the easing: no extra rays, no double step), then
    /// solve.
    private void ApplyFoot(Skeleton skeleton, Span<BoneTransform> localPoses,
        ModelPoseCache model)
    {
        int legs = Min(FootLegs.Count, InverseKinematics.MaxFootIkLegs);
        float step = 0.0f;
        if (FootNewFrame)
        {
            FootNewFrame = false;
            step = FootStep;
            Span<Float3> feet = stackalloc Float3[InverseKinematics.MaxFootIkLegs];
            InverseKinematics.FootIkAnimatedFeet(model, FootLegsSpan(legs), feet[..legs]);
            Float3 up = Normalized(Foot.Up);
            Float3 downWorld = TransformDirection(-up, ModelToWorld);

            // Model to world length.
            float scale = Length(downWorld);
            for (int i = 0; i < legs; i++)
            {
                FootGrounds[i] = new FootGround();
                FootHitWorld[i] = false;
                if ((Rays == null) || (scale <= Epsilon))
                {
                    continue;
                }

                Float3 origin = TransformPoint(feet[i] + (up * FootRayUp), ModelToWorld);
                if (Rays.CastRay(origin, downWorld * (1.0f / scale),
                    (FootRayUp + FootRayDown) * scale, FootGroupMask, out SceneRayHit hit))
                {
                    FootGrounds[i] = new FootGround(TransformPoint(hit.Position, WorldToModel),
                        Normalized(TransformDirection(hit.Normal, WorldToModel)));
                    FootHitWorld[i] = true;
                    FootGroundWorld[i] = hit.Position;
                }
            }
        }

        Span<FootGround> grounds = stackalloc FootGround[InverseKinematics.MaxFootIkLegs];
        for (int i = 0; i < legs; i++)
        {
            grounds[i] = FootGrounds[i];
        }

        FootResult = InverseKinematics.SolveFootIk(skeleton, localPoses, model, FootPelvis,
            FootLegsSpan(legs), grounds[..legs], Foot, ref FootState, step);
        Result.Valid = FootResult.Valid;
        Result.Error = 0.0f;
        for (int i = 0; i < legs; i++)
        {
            Result.Error = Max(Result.Error, FootResult.FootError[i]);
        }

        Result.Reached = Result.Valid && (Result.Error <= FootReachTolerance);
        DrawnCount = 0;
        for (int i = 0; i < legs; i++)
        {
            Drawn[DrawnCount++] = FootLegs[i].Chain.Start;
            Drawn[DrawnCount++] = FootLegs[i].Chain.Mid;
            Drawn[DrawnCount++] = FootLegs[i].Chain.End;
        }

        DrawnStride = 3;
        DrawnToWorld(model);
    }

    private ReadOnlySpan<FootIkLeg> FootLegsSpan(int legs) =>
        CollectionsMarshal.AsSpan(FootLegs)[..legs];
}

/// An IK component's runtime side, none of it saved. Created and dropped by its manager, through
/// the pool's lifecycle hooks.
public sealed class IkRuntime
{
    public IkModifier Modifier { get; } = new IkModifier();

    /// The animator the modifier was added to.
    public EntityHandle Animator = EntityHandle.Invalid;

    /// The skeleton the chain was resolved on, BORROWED and compared by reference.
    public Skeleton? ResolvedFor;

    public IkStatus Status = IkStatus.Waiting;
    public IkStatus Logged = IkStatus.Waiting;

    /// Eased toward the component's weight, or nought while inactive.
    public float Weight;

    /// The order it was added to the stack at.
    public int Order;

    public bool HasTargetPoint;

    /// World space (the animation facade's SetIkTarget).
    public Float3 TargetPoint = new Float3(0, 0, 0);
    public Float3 TargetWorld = new Float3(0, 0, 0);
    public bool HasPoleWorld;
    public Float3 PoleWorld = new Float3(0, 0, 0);
}

/// A two bone chain bent so its end reaches a target: a foot on a step, a hand on a handle. On
/// an entity under the animated model (or on it), driving the nearest animator at or above it.
[SerializableComponent("two_bone_ik")]
[Reflect]
[DisplayName("Two Bone IK")]
[Category("Animation")]
[Description("Bends a two-bone chain so its end reaches a target, such as a foot on a step or a hand on a handle.")]
public struct TwoBoneIkComponent : ISerializable
{
    /// The chain by bone names. Strings, where the Beef owned Strings its manager made.
    [BoneName]
    [DisplayName("Start Bone")]
    [Description("The chain's first bone (a thigh, an upper arm).")]
    public string StartBone = string.Empty;

    [BoneName]
    [DisplayName("Mid Bone")]
    [Description("The joint that bends (a knee, an elbow).")]
    public string MidBone = string.Empty;

    [BoneName]
    [DisplayName("End Bone")]
    [Description("The bone that reaches the target (a foot, a hand).")]
    public string EndBone = string.Empty;

    [Description("The entity to reach. Empty: the point a caller sets, else this entity.")]
    public EntityRef Target = default;

    [DisplayName("Match Rotation")]
    [Description("The end bone takes the target's rotation as well.")]
    public bool MatchRotation = false;

    [Description("Optional: the joint bends toward this entity.")]
    public EntityRef Pole = default;

    [DisplayName("Hinge Axis")]
    [Description("The joint's axis in the first bone's space, for a chain that is straight with no pole and a straight bind pose.")]
    public Float3 HingeAxis = new Float3(0, 0, 0);

    [Range(0.0f, 1.0f, 0.01f)]
    public float Weight = 1.0f;

    /// The weight eases on and off over this.
    [DisplayName("Fade Seconds")]
    [Range(0.0f, 4.0f, 0.05f)]
    public float FadeSeconds = 0.2f;

    public bool Active = true;

    [Description("Lower runs first, across the animator's IK components.")]
    public int Order = 0;

    [DisplayName("Debug Draw")]
    [Description("Draw the chain and its target while the scene runs.")]
    public bool DebugDraw = false;

    [Hidden]
    public IkRuntime? Runtime = null;

    public TwoBoneIkComponent()
    {
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        Serializing.Serialize(ar, "startBone", ref StartBone);
        Serializing.Serialize(ar, "midBone", ref MidBone);
        Serializing.Serialize(ar, "endBone", ref EndBone);
        SerializeValue(ar, "target", ref Target.Id);
        SerializeValue(ar, "matchRotation", ref MatchRotation);
        SerializeValue(ar, "pole", ref Pole.Id);
        SerializeValue(ar, "hingeAxis", ref HingeAxis);
        SerializeValue(ar, "weight", ref Weight);
        SerializeValue(ar, "fadeSeconds", ref FadeSeconds);
        SerializeValue(ar, "active", ref Active);
        SerializeValue(ar, "order", ref Order);
        SerializeValue(ar, "debugDraw", ref DebugDraw);
    }
}

/// One bone of an aim and its share of the swing still to go.
[Reflect]
public sealed class AimIkBone : ISerializable
{
    public AimIkBone()
    {
    }

    public AimIkBone(string bone, float share)
    {
        Bone = bone;
        Share = share;
    }

    [BoneName]
    public string Bone = string.Empty;

    [Range(0.0f, 1.0f, 0.01f)]
    [Description("This bone's part of the turn still to go (the last: 1).")]
    public float Share = 1.0f;

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        Serializing.Serialize(ar, "bone", ref Bone);
        SerializeValue(ar, "share", ref Share);
    }
}

/// What an aim does with a target past its turn or tilt limits.
[Reflect]
public enum AimBeyondLimits : byte
{
    /// Aim as far as the limits go, turned toward the target's side.
    Hold,

    /// Ease off (over FadeSeconds) until the target comes back within them.
    Release,
}

/// Bones that turn so the last one points at a target: a head that follows, a spine sharing
/// the turn (0.3, 0.5, 1.0), a weapon.
///
/// Data version 2: MaxTurn, MaxTilt and BeyondLimits for version 1's one MaxAngle, which a
/// version 1 record reads as both limits, held, so a scene saved before keeps its look.
[SerializableComponent("aim_ik", 2, 1)]
[Reflect]
[DisplayName("Aim IK")]
[Category("Animation")]
[Description("Turns a chain of bones so the last one points at a target, such as a head that follows.")]
public struct AimIkComponent : ISerializable
{
    /// Root first; the last one aims. Made and cleared by the manager.
    [Description("Root first; the last bone aims (a spine: 0.3, 0.5, 1).")]
    public List<AimIkBone>? Bones = null;

    [Description("The entity to aim at. Empty: the point a caller sets, else this entity.")]
    public EntityRef Target = default;

    [Description("Optional: the up axis leans toward this entity (else the animated up).")]
    public EntityRef Up = default;

    /// In the last bone's space.
    [DisplayName("Aim Axis")]
    public Float3 AimAxis = new Float3(0, 0, 1);

    [DisplayName("Up Axis")]
    public Float3 UpAxis = new Float3(0, 1, 0);

    [DisplayName("Max Turn")]
    [Range(0.0f, 180.0f, 1.0f)]
    [Description("Degrees to either side of the animated direction.")]
    public float MaxTurn = 60.0f;

    [DisplayName("Max Tilt")]
    [Range(0.0f, 90.0f, 1.0f)]
    [Description("Degrees above or below the animated direction.")]
    public float MaxTilt = 45.0f;

    [DisplayName("Beyond Limits")]
    [Description("A target past the limits: Hold aims as far as they go, toward its side; Release eases off until it comes back.")]
    public AimBeyondLimits BeyondLimits = AimBeyondLimits.Hold;

    [Range(0.0f, 1.0f, 0.01f)]
    public float Weight = 1.0f;

    [DisplayName("Fade Seconds")]
    [Range(0.0f, 4.0f, 0.05f)]
    public float FadeSeconds = 0.2f;

    public bool Active = true;

    public int Order = 0;

    [DisplayName("Debug Draw")]
    public bool DebugDraw = false;

    [Hidden]
    public IkRuntime? Runtime = null;

    public AimIkComponent()
    {
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        Bones ??= [];
        ar.Key("bones");
        SerializeObjectList(ar, Bones);
        SerializeValue(ar, "target", ref Target.Id);
        SerializeValue(ar, "up", ref Up.Id);
        SerializeValue(ar, "aimAxis", ref AimAxis);
        SerializeValue(ar, "upAxis", ref UpAxis);
        if ((ar.Mode == SerializeMode.Write) || (ar.Version >= 2))
        {
            SerializeValue(ar, "maxTurn", ref MaxTurn);
            SerializeValue(ar, "maxTilt", ref MaxTilt);
            byte beyond = (byte)BeyondLimits;
            SerializeValue(ar, "beyondLimits", ref beyond);
            BeyondLimits = (AimBeyondLimits)beyond;
        }
        else
        {
            // Version 1's one cone: both limits take its angle, and a target past it is held.
            float maxAngle = 60.0f;
            SerializeValue(ar, "maxAngle", ref maxAngle);
            MaxTurn = maxAngle;
            MaxTilt = Min(maxAngle, 90.0f);
            BeyondLimits = AimBeyondLimits.Hold;
        }

        SerializeValue(ar, "weight", ref Weight);
        SerializeValue(ar, "fadeSeconds", ref FadeSeconds);
        SerializeValue(ar, "active", ref Active);
        SerializeValue(ar, "order", ref Order);
        SerializeValue(ar, "debugDraw", ref DebugDraw);
    }
}

/// One leg of a FootIkComponent: its chain by bone names (the end bone is the foot).
[Reflect]
public sealed class FootIkLegBones : ISerializable
{
    public FootIkLegBones()
    {
    }

    public FootIkLegBones(string start, string mid, string end)
    {
        StartBone = start;
        MidBone = mid;
        EndBone = end;
    }

    [BoneName]
    [DisplayName("Start Bone")]
    [Description("The thigh.")]
    public string StartBone = string.Empty;

    [BoneName]
    [DisplayName("Mid Bone")]
    [Description("The shin (the knee bends).")]
    public string MidBone = string.Empty;

    [BoneName]
    [DisplayName("End Bone")]
    [Description("The foot.")]
    public string EndBone = string.Empty;

    [DisplayName("Hinge Axis")]
    [Description("The knee's axis in the thigh's space, for a straight leg with a straight bind pose.")]
    public Float3 HingeAxis = new Float3(0, 0, 0);

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        Serializing.Serialize(ar, "startBone", ref StartBone);
        Serializing.Serialize(ar, "midBone", ref MidBone);
        Serializing.Serialize(ar, "endBone", ref EndBone);
        SerializeValue(ar, "hingeAxis", ref HingeAxis);
    }
}

/// Feet that stand on the ground under them: each planted foot finds its ground with a ray
/// (through the scene's ray query: physics, solid surfaces only), rises or falls to it and turns
/// to its slope; the pelvis lowers so the lower foot reaches; a foot the animation lifts is
/// swinging and left alone.
[SerializableComponent("foot_ik")]
[Reflect]
[DisplayName("Foot IK")]
[Category("Animation")]
[Description("Plants the character's feet on the ground under them, angled to its slope, and lowers the pelvis so they reach.")]
public struct FootIkComponent : ISerializable
{
    /// Up to four. Made and cleared by the manager.
    [Description("Up to four legs, each thigh, shin, foot.")]
    public List<FootIkLegBones>? Legs = null;

    [BoneName]
    [DisplayName("Pelvis Bone")]
    [Description("Lowers so the lower foot can reach (empty: it stays).")]
    public string PelvisBone = string.Empty;

    [DisplayName("Ray Up")]
    [Description("The ground probe starts this far above the foot.")]
    public float RayUp = 0.5f;

    [DisplayName("Ray Down")]
    [Description("And looks this far below it.")]
    public float RayDown = 0.75f;

    [DisplayName("Group Mask")]
    [Description("The collision groups that count as ground.")]
    public uint GroupMask = 0xFFFFFFFF;

    [DisplayName("Pelvis Drop Max")]
    public float PelvisDropMax = 0.3f;

    [DisplayName("Max Tilt")]
    [Range(0.0f, 90.0f, 1.0f)]
    [Description("Degrees a foot turns to its ground's slope.")]
    public float MaxTilt = 30.0f;

    [DisplayName("Lift Height")]
    [Description("A foot animated higher than this is swinging and left alone.")]
    public float LiftHeight = 0.15f;

    [DisplayName("Ground Height")]
    [Description("The animation's ground along up: 0 when the model's origin is at its feet.")]
    public float GroundHeight = 0.0f;

    [DisplayName("Raise Rate")]
    public float RaiseRate = 20.0f;

    [DisplayName("Lower Rate")]
    public float LowerRate = 8.0f;

    [Range(0.0f, 1.0f, 0.01f)]
    public float Weight = 1.0f;

    [DisplayName("Fade Seconds")]
    [Range(0.0f, 4.0f, 0.05f)]
    public float FadeSeconds = 0.2f;

    public bool Active = true;

    public int Order = 0;

    [DisplayName("Debug Draw")]
    public bool DebugDraw = false;

    [Hidden]
    public IkRuntime? Runtime = null;

    public FootIkComponent()
    {
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        Legs ??= [];
        ar.Key("legs");
        SerializeObjectList(ar, Legs);
        Serializing.Serialize(ar, "pelvisBone", ref PelvisBone);
        SerializeValue(ar, "rayUp", ref RayUp);
        SerializeValue(ar, "rayDown", ref RayDown);
        SerializeValue(ar, "groupMask", ref GroupMask);
        SerializeValue(ar, "pelvisDropMax", ref PelvisDropMax);
        SerializeValue(ar, "maxTilt", ref MaxTilt);
        SerializeValue(ar, "liftHeight", ref LiftHeight);
        SerializeValue(ar, "groundHeight", ref GroundHeight);
        SerializeValue(ar, "raiseRate", ref RaiseRate);
        SerializeValue(ar, "lowerRate", ref LowerRate);
        SerializeValue(ar, "weight", ref Weight);
        SerializeValue(ar, "fadeSeconds", ref FadeSeconds);
        SerializeValue(ar, "active", ref Active);
        SerializeValue(ar, "order", ref Order);
        SerializeValue(ar, "debugDraw", ref DebugDraw);
    }
}
