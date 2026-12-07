using System;
using Diligent.Core;

namespace Diligent.Animation;

/// Inverse kinematics solvers: pure functions over a skeleton, a LOCAL pose and its model space
/// matrices (ModelPoseCache), with no physics and no scene. A solve writes local rotations and
/// keeps the cache current by rebuilding from the highest bone it changed down, so bones above the
/// chain never move. Targets are in the skeleton's model space; the caller owns time (fades) and
/// order. Nothing here allocates: the only buffer is the cache's, sized once, and the poses a
/// weight blend holds back are stack allocated.
///
/// Rotations compose as the engine's row vector math does: a bone's model rotation is
/// `parentModel * local` (Hamilton order, the right factor applied first), so a model space turn D
/// of a bone is `inverse(parentModel) * D * parentModel * local` in its local rotation.
public static class InverseKinematics
{
    /// The most bones an aim spreads over (its weight blend keeps their poses on the stack).
    public const int MaxAimBones = 16;

    /// How close an end must come to count as reached: this fraction of the chain's length.
    public const float ReachTolerance = 1.0e-3f;

    /// The fraction of full reach a two bone chain stops at, short of locking straight.
    public const float TwoBoneMaxReach = 0.995f;

    /// The most legs one foot solve plants (a biped 2, a quadruped 4).
    public const int MaxFootIkLegs = 4;

    public static Float3 Position(Float4x4 m) => new Float3(m.M[3][0], m.M[3][1], m.M[3][2]);

    public static Quaternion RotationOf(Float4x4 m)
    {
        _ = Core.Math.Decompose(m, out _, out Quaternion rotation, out _);
        return rotation;
    }

    /// v less its part along unit axis.
    public static Float3 Perpendicular(Float3 v, Float3 axis) =>
        v - (axis * Core.Math.Dot(v, axis));

    /// A unit vector perpendicular to unit v, the same one every time for the same v.
    public static Float3 AnyPerpendicular(Float3 v)
    {
        Float3 ax = new Float3(System.Math.Abs(v.X), System.Math.Abs(v.Y),
            System.Math.Abs(v.Z));
        Float3 other = ((ax.X <= ax.Y) && (ax.X <= ax.Z)) ? new Float3(1, 0, 0)
            : (ax.Y <= ax.Z) ? new Float3(0, 1, 0)
            : new Float3(0, 0, 1);
        return Core.Math.Normalized(Perpendicular(other, v));
    }

    /// The shortest turn taking unit `from` to unit `to` (a half turn about a fixed perpendicular
    /// when they are opposite).
    public static Quaternion FromTo(Float3 from, Float3 to)
    {
        float cosine = Core.Math.Dot(from, to);
        if (cosine >= (1.0f - 1.0e-7f))
        {
            return Quaternion.Identity;
        }

        if (cosine <= (-1.0f + 1.0e-7f))
        {
            return Quaternion.FromAxisAngle(AnyPerpendicular(from), Core.Math.Pi);
        }

        Float3 axis = Core.Math.Cross(from, to);
        return Core.Math.Normalized(new Quaternion(axis.X, axis.Y, axis.Z, 1.0f + cosine));
    }

    /// The turn about unit axis taking `from` toward `to`, both perpendicular to it.
    public static float SignedAngle(Float3 from, Float3 to, Float3 axis) =>
        Core.Math.Atan2(Core.Math.Dot(Core.Math.Cross(from, to), axis), Core.Math.Dot(from, to));

    /// True when ancestor is above bone (not the bone itself).
    public static bool IsBelow(Skeleton skeleton, int bone, int ancestor)
    {
        ArgumentNullException.ThrowIfNull(skeleton);

        Bone? b = skeleton.GetBone(bone);
        for (int steps = 0;
            (b != null) && (b.ParentIndex >= 0) && (steps <= skeleton.BoneCount);
            steps++)
        {
            if (b.ParentIndex == ancestor)
            {
                return true;
            }

            b = skeleton.GetBone(b.ParentIndex);
        }

        return false;
    }

    /// Bends a two bone chain so its end reaches settings.Target: exactly when the target is in
    /// reach, else stopped at TwoBoneMaxReach of full reach (or the span the pose already has, if
    /// the animation holds it straighter; or the chain's shortest fold) and pointed at it. Bone
    /// lengths are the pose's own (a rotation keeps them; the bind pose's would miss when an
    /// animation moved a bone). The mid joint stays in the bend plane, so it never rolls or flips
    /// between frames. Writes the start and mid local rotations, and the end's with MatchRotation.
    public static IkResult SolveTwoBone(Skeleton skeleton, Span<BoneTransform> localPoses,
        ModelPoseCache model, TwoBoneIkChain chain, TwoBoneIkSettings settings)
    {
        ArgumentNullException.ThrowIfNull(skeleton);
        ArgumentNullException.ThrowIfNull(model);

        IkResult result = default;
        bool hasEnd = InPose(skeleton, localPoses, chain.End);
        bool detached = hasEnd && !IsBelow(skeleton, chain.End, chain.Mid);

        // The end is the tip itself.
        bool tip = !hasEnd;

        // A detached end the chain carries, or one above it, has no meeting point.
        if (!InPose(skeleton, localPoses, chain.Start) || !InPose(skeleton, localPoses, chain.Mid)
            || !IsBelow(skeleton, chain.Mid, chain.Start) || (!hasEnd && !settings.UseTip)
            || (detached && ((chain.End == chain.Start) || (chain.End == chain.Mid)
                || IsBelow(skeleton, chain.End, chain.Start)
                || IsBelow(skeleton, chain.Start, chain.End))))
        {
            return result;
        }

        EnsureModel(skeleton, localPoses, model);
        result.Valid = true;
        if (detached)
        {
            return SolveDetached(skeleton, localPoses, model, chain, settings);
        }

        // Where the chain ends: the end bone, or the tip carried by the mid bone.
        Float3 EndNow() => tip
            ? Core.Math.TransformPoint(settings.Tip, model.At(chain.Mid))
            : Position(model.At(chain.End));

        Float3 a = Position(model.At(chain.Start));
        Float3 b = Position(model.At(chain.Mid));
        Float3 c = EndNow();
        Float3 target = settings.Target;
        float upper = Core.Math.Length(b - a);
        float lower = Core.Math.Length(c - b);
        float reach = upper + lower;
        if ((upper <= Core.Math.Epsilon) || (lower <= Core.Math.Epsilon)
            || (settings.Weight <= 0.0f))
        {
            result.Error = Core.Math.Length(c - target);
            result.Reached = result.Error <= (ReachTolerance * reach);
            return result;
        }

        Span<int> bones =
        [
            chain.Start, chain.Mid, tip ? chain.Mid : chain.End,
        ];

        Span<BoneTransform> before = stackalloc BoneTransform[3];
        for (int i = 0; i < 3; i++)
        {
            before[i] = localPoses[bones[i]];
        }

        // 1. Open or close the mid joint, in the chain's bend plane, to the distance it must span.
        Float3 along = c - a;
        along = (Core.Math.Length(along) > (Core.Math.Epsilon * reach))
            ? Core.Math.Normalized(along)
            : Core.Math.Normalized(b - a);
        Float3 side = BendSide(skeleton, model, chain, settings, along, upper);
        Float3 hinge = Core.Math.Normalized(Core.Math.Cross(along, side));

        // A bend under about half a degree.
        float shortest = float.Max(System.Math.Abs(upper - lower), 1.0e-4f * reach);

        // Short of locking straight, unless the animation already holds the chain straighter: IK
        // never pulls a nearly straight standing leg up off the ground it already reaches.
        float longest = float.Max(TwoBoneMaxReach * reach,
            float.Min(Core.Math.Length(c - a), reach));
        float span = Core.Math.Clamp(Core.Math.Length(target - a), shortest, longest);
        float cosWanted = Core.Math.Clamp(
            ((upper * upper) + (lower * lower) - (span * span)) / (2.0f * upper * lower),
            -1.0f, 1.0f);

        // The interior angle measured about the hinge (a turn about it opens the joint), so a
        // straight chain or one bent the other way still lands on the bend side.
        float now = SignedAngle(Core.Math.Normalized(a - b), Core.Math.Normalized(c - b), hinge);
        TurnInModel(skeleton, localPoses, model, chain.Mid,
            Quaternion.FromAxisAngle(hinge, Core.Math.Acos(cosWanted) - now));
        model.RebuildFrom(skeleton, localPoses, chain.Mid);

        // 2. Swing the whole chain from the start: its end direction onto the target's, and its
        //    bend side onto the pole's (or carried along with the swing, without one).
        Float3 bent = EndNow();
        Float3 alongNow = Core.Math.Normalized(bent - a);
        Float3 sideNow = Core.Math.Normalized(Perpendicular(b - a, alongNow));
        Float3 toTarget = (Core.Math.Length(target - a) > (Core.Math.Epsilon * reach))
            ? Core.Math.Normalized(target - a)
            : alongNow;
        Quaternion swing = FromTo(alongNow, toTarget);
        Float3 sideSwung = Core.Math.Normalized(
            Perpendicular(Core.Math.RotateVector(swing, sideNow), toTarget));
        Float3 sideWanted = sideSwung;
        if (settings.HasPole)
        {
            Float3 toPole = Perpendicular(settings.Pole - a, toTarget);
            if (Core.Math.Length(toPole) > (1.0e-4f * reach))
            {
                sideWanted = Core.Math.Normalized(toPole);
            }
        }

        Quaternion twist = Quaternion.FromAxisAngle(toTarget,
            SignedAngle(sideSwung, sideWanted, toTarget));
        TurnInModel(skeleton, localPoses, model, chain.Start, twist * swing);
        model.RebuildFrom(skeleton, localPoses, chain.Start);

        if (settings.MatchRotation && !tip)
        {
            Quaternion parent = ParentModelRotation(skeleton, model, chain.End);
            localPoses[chain.End].Rotation =
                Core.Math.Normalized(Core.Math.Inverse(parent) * settings.TargetRotation);
            model.RebuildFrom(skeleton, localPoses, chain.End);
        }

        if (settings.Weight < 1.0f)
        {
            for (int i = 0; i < (tip ? 2 : 3); i++)
            {
                localPoses[bones[i]].Rotation = Core.Math.Slerp(before[i].Rotation,
                    localPoses[bones[i]].Rotation, settings.Weight);
            }

            model.RebuildFrom(skeleton, localPoses, chain.Start);
        }

        result.Error = Core.Math.Length(EndNow() - target);
        result.Reached = result.Error <= (ReachTolerance * reach);
        return result;
    }

    /// Points the last bone's aim axis at settings.Target, the swing shared along bones (root
    /// first): bone i takes shares[i] of what is still to go (a spine: 0.3, 0.5, 1.0; the last
    /// share 1 lands it exactly). Empty shares gives the last bone all of it. The direction is
    /// held within MaxTurn and MaxTilt of the animated one, and the up axis is then turned toward
    /// Up (or back to the animated up) about the aim axis. The error is the angle left to the
    /// target.
    public static IkResult SolveAim(Skeleton skeleton, Span<BoneTransform> localPoses,
        ModelPoseCache model, ReadOnlySpan<int> bones, ReadOnlySpan<float> shares,
        AimIkSettings settings)
    {
        ArgumentNullException.ThrowIfNull(skeleton);
        ArgumentNullException.ThrowIfNull(model);

        IkResult result = default;
        if (bones.IsEmpty || (bones.Length > MaxAimBones)
            || (!shares.IsEmpty && (shares.Length != bones.Length))
            || (Core.Math.LengthSquared(settings.AimAxis) < 1.0e-12f))
        {
            return result;
        }

        for (int i = 0; i < bones.Length; i++)
        {
            if (!InPose(skeleton, localPoses, bones[i])
                || ((i > 0) && !IsBelow(skeleton, bones[i], bones[i - 1])))
            {
                return result;
            }
        }

        EnsureModel(skeleton, localPoses, model);
        result.Valid = true;

        int last = bones[^1];
        Float3 aimAxis = Core.Math.Normalized(settings.AimAxis);
        Quaternion animated = RotationOf(model.At(last));
        Float3 aimFrom = Core.Math.Normalized(Core.Math.RotateVector(animated, aimAxis));
        Float3 upFrom = Core.Math.RotateVector(animated, settings.UpAxis);

        // The animated aim's frame: forward, its up (the up axis made perpendicular to it), and
        // its side. The limits are a turn about that up and a tilt toward it.
        Float3 frameUp = Perpendicular(upFrom, aimFrom);
        frameUp = (Core.Math.LengthSquared(frameUp) > 1.0e-10f)
            ? Core.Math.Normalized(frameUp)
            : AnyPerpendicular(aimFrom);
        Float3 frameSide = Core.Math.Cross(frameUp, aimFrom);
        float maxTurn = Core.Math.Clamp(settings.MaxTurn, 0.0f, Core.Math.Pi);
        float maxTilt = Core.Math.Clamp(settings.MaxTilt, 0.0f, Core.Math.Pi * 0.5f);

        // The direction to aim from origin: the target's, its turn and tilt each held within its
        // limit; beyond says whether either was.
        Float3 Wanted(Float3 origin, out bool beyond)
        {
            beyond = false;
            Float3 toTarget = settings.Target - origin;
            if (Core.Math.Length(toTarget) <= Core.Math.Epsilon)
            {
                return aimFrom;
            }

            Float3 direction = Core.Math.Normalized(toTarget);
            float forward = Core.Math.Dot(direction, aimFrom);
            float sideways = Core.Math.Dot(direction, frameSide);
            float rise = Core.Math.Dot(direction, frameUp);

            // Plus or minus pi straight behind.
            float turn = Core.Math.Atan2(sideways, forward);
            float tilt = Core.Math.Atan2(rise,
                Core.Math.Sqrt((forward * forward) + (sideways * sideways)));
            bool within = (System.Math.Abs(turn) <= maxTurn)
                && (System.Math.Abs(tilt) <= maxTilt);
            beyond = !within;
            if (within)
            {
                return direction;
            }

            float heldTurn = Core.Math.Clamp(turn, -maxTurn, maxTurn);
            float heldTilt = Core.Math.Clamp(tilt, -maxTilt, maxTilt);
            Float3 level = (aimFrom * Core.Math.Cos(heldTurn))
                + (frameSide * Core.Math.Sin(heldTurn));
            return (level * Core.Math.Cos(heldTilt)) + (frameUp * Core.Math.Sin(heldTilt));
        }

        Float3 AimNow() =>
            Core.Math.Normalized(Core.Math.RotateVector(RotationOf(model.At(last)), aimAxis));

        float Missed()
        {
            Float3 toTarget = settings.Target - Position(model.At(last));
            return (Core.Math.Length(toTarget) > Core.Math.Epsilon)
                ? Core.Math.Acos(Core.Math.Clamp(
                    Core.Math.Dot(AimNow(), Core.Math.Normalized(toTarget)), -1.0f, 1.0f))
                : 0.0f;
        }

        _ = Wanted(Position(model.At(last)), out bool beyondLimits);
        result.BeyondLimits = beyondLimits;
        if (settings.Weight <= 0.0f)
        {
            result.Error = Missed();
            result.Reached = result.Error <= ReachTolerance;
            return result;
        }

        Span<BoneTransform> before = stackalloc BoneTransform[bones.Length];
        for (int i = 0; i < bones.Length; i++)
        {
            before[i] = localPoses[bones[i]];
        }

        for (int i = 0; i < bones.Length; i++)
        {
            float share = shares.IsEmpty
                ? (((i + 1) == bones.Length) ? 1.0f : 0.0f)
                : Core.Math.Clamp(shares[i], 0.0f, 1.0f);
            if (share <= 0.0f)
            {
                continue;
            }

            // The target direction from where the last bone is NOW (a turn above it moved it).
            Float3 direction = Wanted(Position(model.At(last)), out _);
            Quaternion turn = Core.Math.Slerp(Quaternion.Identity,
                FromTo(AimNow(), direction), share);
            TurnInModel(skeleton, localPoses, model, bones[i], turn);
            model.RebuildFrom(skeleton, localPoses, bones[i]);
        }

        // Roll the last bone about its aim so the up axis leans where it should.
        Float3 aim = AimNow();
        Float3 upWanted = Perpendicular(settings.HasUp ? settings.Up : upFrom, aim);
        Float3 upHas = Perpendicular(
            Core.Math.RotateVector(RotationOf(model.At(last)), settings.UpAxis), aim);
        if ((Core.Math.LengthSquared(upWanted) > 1.0e-10f)
            && (Core.Math.LengthSquared(upHas) > 1.0e-10f))
        {
            float roll = SignedAngle(Core.Math.Normalized(upHas),
                Core.Math.Normalized(upWanted), aim);
            TurnInModel(skeleton, localPoses, model, last,
                Quaternion.FromAxisAngle(aim, roll));
            model.RebuildFrom(skeleton, localPoses, last);
        }

        if (settings.Weight < 1.0f)
        {
            for (int i = 0; i < bones.Length; i++)
            {
                localPoses[bones[i]].Rotation = Core.Math.Slerp(before[i].Rotation,
                    localPoses[bones[i]].Rotation, settings.Weight);
            }

            model.RebuildFrom(skeleton, localPoses, bones[0]);
        }

        result.Error = Missed();
        result.Reached = result.Error <= ReachTolerance;
        return result;
    }

    /// Where each foot stands in the animated pose (model space): the points a caller probes the
    /// ground under, before the solve changes anything. Fills outFeet up to the legs' count.
    public static void FootIkAnimatedFeet(ModelPoseCache model, ReadOnlySpan<FootIkLeg> legs,
        Span<Float3> outFeet)
    {
        ArgumentNullException.ThrowIfNull(model);

        for (int i = 0; (i < legs.Length) && (i < outFeet.Length); i++)
        {
            outFeet[i] = Position(model.At(legs[i].Chain.End));
        }
    }

    /// Feet that stand on the ground under them: each planted foot rises or falls by the ground's
    /// height under it (measured from the animation's ground, GroundHeight along up) and turns to
    /// the slope within MaxTilt; the pelvis lowers by the deepest correction, clamped, so the
    /// lower foot can reach; a foot the animation lifts above LiftHeight is swinging and is left
    /// to the animation. In order: the pelvis, its rebuild, then each leg. The corrections ease by
    /// deltaSeconds through state.
    public static FootIkResult SolveFootIk(Skeleton skeleton, Span<BoneTransform> localPoses,
        ModelPoseCache model, int pelvis, ReadOnlySpan<FootIkLeg> legs,
        ReadOnlySpan<FootGround> grounds, FootIkSettings settings, ref FootIkState state,
        float deltaSeconds)
    {
        ArgumentNullException.ThrowIfNull(skeleton);
        ArgumentNullException.ThrowIfNull(model);

        FootIkResult result = default;
        if (legs.IsEmpty || (legs.Length > MaxFootIkLegs) || (grounds.Length != legs.Length)
            || (Core.Math.LengthSquared(settings.Up) < 1.0e-12f))
        {
            return result;
        }

        // A foot below its shin is the chain's end; a foot elsewhere (an IK target bone off the
        // root, as asset pack rigs export it) is DETACHED: it is moved itself and the leg bent to
        // meet it with the point of the shin that met it in the animated pose.
        Span<bool> detached = stackalloc bool[MaxFootIkLegs];
        for (int i = 0; i < legs.Length; i++)
        {
            TwoBoneIkChain chain = legs[i].Chain;
            if (!InPose(skeleton, localPoses, chain.Start)
                || !InPose(skeleton, localPoses, chain.Mid)
                || !InPose(skeleton, localPoses, chain.End)
                || !IsBelow(skeleton, chain.Mid, chain.Start)
                || (chain.End == chain.Mid) || (chain.End == chain.Start)
                || IsBelow(skeleton, chain.Start, chain.End))
            {
                return result;
            }

            detached[i] = !IsBelow(skeleton, chain.End, chain.Mid);

            // A foot the thigh carries but the shin does not: no meeting point.
            if (detached[i] && IsBelow(skeleton, chain.End, chain.Start))
            {
                return result;
            }
        }

        bool movesPelvis = InPose(skeleton, localPoses, pelvis);
        EnsureModel(skeleton, localPoses, model);
        result.Valid = true;
        Float3 up = Core.Math.Normalized(settings.Up);

        // The goals, from the animated pose.
        Span<Float3> feet = stackalloc Float3[MaxFootIkLegs];
        Span<Quaternion> footTurn = stackalloc Quaternion[MaxFootIkLegs];
        Span<Float3> tips = stackalloc Float3[MaxFootIkLegs];
        Span<float> offsetGoal = stackalloc float[MaxFootIkLegs];
        Span<float> plantGoal = stackalloc float[MaxFootIkLegs];
        for (int i = 0; i < legs.Length; i++)
        {
            feet[i] = Position(model.At(legs[i].Chain.End));
            footTurn[i] = RotationOf(model.At(legs[i].Chain.End));
            if (detached[i])
            {
                tips[i] = Core.Math.TransformPoint(feet[i],
                    Core.Math.Inverse(model.At(legs[i].Chain.Mid)));
            }

            // No ground: the animation keeps the foot.
            if (!grounds[i].Hit)
            {
                continue;
            }

            float lift = Core.Math.Dot(feet[i], up) - settings.GroundHeight;
            float band = float.Max(settings.LiftHeight, 1.0e-4f);
            plantGoal[i] = Core.Math.Clamp(
                1.0f - ((lift - settings.LiftHeight) / band), 0.0f, 1.0f);
            offsetGoal[i] = Core.Math.Dot(grounds[i].Point, up) - settings.GroundHeight;
        }

        // Ease toward them: the first solve takes them at once; a zero step, a paused scene still
        // evaluating, holds them.
        bool primed = state.Primed;
        float Eased(float value, float goal)
        {
            if (!primed)
            {
                return goal;
            }

            float rate = (goal > value) ? settings.RaiseRate : settings.LowerRate;
            return value + ((goal - value)
                * (1.0f - Core.Math.Exp(-float.Max(rate, 0.0f)
                    * float.Max(deltaSeconds, 0.0f))));
        }

        float deepest = 0.0f;
        for (int i = 0; i < legs.Length; i++)
        {
            state.Offset[i] = Eased(state.Offset[i], offsetGoal[i]);
            state.Plant[i] = Eased(state.Plant[i], plantGoal[i]);
            deepest = float.Min(deepest, state.Offset[i] * state.Plant[i]);
        }

        state.Pelvis = Eased(state.Pelvis,
            float.Max(deepest, -float.Max(settings.PelvisDropMax, 0.0f)));
        state.Primed = true;
        result.PelvisOffset = state.Pelvis;

        float weight = Core.Math.Clamp(settings.Weight, 0.0f, 1.0f);
        if (weight <= 0.0f)
        {
            return result;
        }

        if (movesPelvis && (state.Pelvis != 0.0f))
        {
            // The pelvis lowers along model up, turned into its parent's space.
            Bone b = skeleton.GetBone(pelvis)!;
            Float4x4 parent = (b.ParentIndex >= 0) ? model.At(b.ParentIndex) : b.RootCorrection;
            localPoses[pelvis].Position += Core.Math.TransformDirection(
                up * (state.Pelvis * weight), Core.Math.Inverse(parent));
            model.RebuildFrom(skeleton, localPoses, pelvis);
        }

        for (int i = 0; i < legs.Length; i++)
        {
            float legWeight = weight * state.Plant[i];
            if (legWeight <= 0.0f)
            {
                // Swinging: the animation's (only the pelvis carried it).
                result.FootError[i] = 0.0f;
                continue;
            }

            TwoBoneIkSettings leg = new TwoBoneIkSettings
            {
                Target = feet[i] + (up * state.Offset[i]),
                HingeAxis = legs[i].HingeAxis,
                Weight = legWeight,
                MatchRotation = true,
            };

            Quaternion tilt = Quaternion.Identity;
            Float3 normal = (Core.Math.LengthSquared(grounds[i].Normal) > 1.0e-12f)
                ? Core.Math.Normalized(grounds[i].Normal)
                : up;
            float slope = Core.Math.Acos(Core.Math.Clamp(Core.Math.Dot(up, normal), -1.0f, 1.0f));
            Float3 axis = Core.Math.Cross(up, normal);
            if ((slope > 1.0e-5f) && (Core.Math.LengthSquared(axis) > 1.0e-12f))
            {
                tilt = Quaternion.FromAxisAngle(Core.Math.Normalized(axis),
                    float.Min(slope, float.Max(settings.MaxTilt, 0.0f)));
            }

            leg.TargetRotation = tilt * footTurn[i];
            if (detached[i])
            {
                // The foot moves itself and the leg meets it with the tip it had in the animated
                // pose (taken before the pelvis moved the shin).
                leg.UseTip = true;
                leg.Tip = tips[i];
            }

            result.FootError[i] =
                SolveTwoBone(skeleton, localPoses, model, legs[i].Chain, leg).Error;
        }

        return result;
    }

    private static Quaternion ParentModelRotation(Skeleton skeleton, ModelPoseCache model,
        int bone)
    {
        Bone? b = skeleton.GetBone(bone);
        if ((b != null) && (b.ParentIndex >= 0))
        {
            return RotationOf(model.At(b.ParentIndex));
        }

        return (b != null) ? RotationOf(b.RootCorrection) : Quaternion.Identity;
    }

    /// Turns bone by the model space rotation turn about its own origin.
    // CA1517 reads this span as read-only. It is not: the body WRITES
    // `localPoses[bone].Rotation` through the span's ref returning indexer, which a ReadOnlySpan
    // refuses outright, and turning the bone is what the method exists to do. The same false
    // positive is suppressed at Geometry's GenerateTangentsImpl for the same reason.
#pragma warning disable CA1517 // Use ReadOnlySpan for a parameter that is only read
    private static void TurnInModel(Skeleton skeleton, Span<BoneTransform> localPoses,
        ModelPoseCache model, int bone, Quaternion turn)
#pragma warning restore CA1517
    {
        Quaternion parent = ParentModelRotation(skeleton, model, bone);
        localPoses[bone].Rotation = Core.Math.Normalized(
            Core.Math.Inverse(parent) * turn * parent * localPoses[bone].Rotation);
    }

    private static bool InPose(Skeleton skeleton, ReadOnlySpan<BoneTransform> localPoses,
        int bone) =>
        (bone >= 0) && (bone < skeleton.BoneCount) && (bone < localPoses.Length);

    /// The cache is current for this skeleton (a solver may be called outside a stack).
    private static void EnsureModel(Skeleton skeleton, ReadOnlySpan<BoneTransform> localPoses,
        ModelPoseCache model)
    {
        if (model.Model.Length != skeleton.BoneCount)
        {
            model.Build(skeleton, localPoses);
        }
    }

    /// The side the mid joint bends toward, perpendicular to the unit chain direction along: the
    /// animated chain's bend, else the bind pose's carried by the start bone's turn since, else
    /// the hinge, else a fixed perpendicular (the same every frame).
    private static Float3 BendSide(Skeleton skeleton, ModelPoseCache model, TwoBoneIkChain chain,
        TwoBoneIkSettings settings, Float3 along, float upperLength)
    {
        // A bend under about half a degree.
        float straight = 1.0e-2f * upperLength;
        Float3 start = Position(model.At(chain.Start));
        Float3 animated = Perpendicular(Position(model.At(chain.Mid)) - start, along);
        if (Core.Math.Length(animated) > straight)
        {
            return Core.Math.Normalized(animated);
        }

        Quaternion startNow = RotationOf(model.At(chain.Start));
        Float4x4 bindStart =
            Core.Math.Inverse(skeleton.GetBone(chain.Start)!.InverseBindPose);
        Float4x4 bindMid = Core.Math.Inverse(skeleton.GetBone(chain.Mid)!.InverseBindPose);
        Float3 bindA = Position(bindStart);
        Float3 bindB = Position(bindMid);
        Float3 bindC = settings.UseTip
            ? Core.Math.TransformPoint(settings.Tip, bindMid)
            : Position(Core.Math.Inverse(skeleton.GetBone(chain.End)!.InverseBindPose));
        Float3 bindAlong = Core.Math.Normalized(bindC - bindA);
        Float3 bindBend = Perpendicular(bindB - bindA, bindAlong);
        if ((Core.Math.Length(bindAlong) > 0.5f) && (Core.Math.Length(bindBend) > straight))
        {
            Quaternion sinceBind = startNow * Core.Math.Inverse(RotationOf(bindStart));
            Float3 carried = Perpendicular(
                Core.Math.RotateVector(sinceBind, bindBend), along);
            if (Core.Math.Length(carried) > straight)
            {
                return Core.Math.Normalized(carried);
            }
        }

        if (Core.Math.LengthSquared(settings.HingeAxis) > 1.0e-12f)
        {
            Float3 side = Core.Math.Cross(
                Core.Math.RotateVector(startNow, Core.Math.Normalized(settings.HingeAxis)),
                along);
            if (Core.Math.LengthSquared(side) > 1.0e-8f)
            {
                return Core.Math.Normalized(Perpendicular(side, along));
            }
        }

        return AnyPerpendicular(along);
    }

    /// A detached end: moved itself, then met by the chain's tip (see TwoBoneIkSettings).
    private static IkResult SolveDetached(Skeleton skeleton, Span<BoneTransform> localPoses,
        ModelPoseCache model, TwoBoneIkChain chain, TwoBoneIkSettings settings)
    {
        IkResult result = default;
        result.Valid = true;
        Float3 end = Position(model.At(chain.End));
        float reach = Core.Math.Length(
                Position(model.At(chain.Mid)) - Position(model.At(chain.Start)))
            + Core.Math.Length(end - Position(model.At(chain.Mid)));
        float weight = Core.Math.Clamp(settings.Weight, 0.0f, 1.0f);
        if (weight <= 0.0f)
        {
            result.Error = Core.Math.Length(end - settings.Target);
            result.Reached = result.Error <= (ReachTolerance * reach);
            return result;
        }

        Float3 tip = settings.UseTip
            ? settings.Tip
            : Core.Math.TransformPoint(end, Core.Math.Inverse(model.At(chain.Mid)));
        Quaternion turn = RotationOf(model.At(chain.End));
        Bone b = skeleton.GetBone(chain.End)!;
        Float4x4 parent = (b.ParentIndex >= 0) ? model.At(b.ParentIndex) : b.RootCorrection;
        Float3 goal = end + ((settings.Target - end) * weight);
        Quaternion goalTurn = settings.MatchRotation
            ? Core.Math.Slerp(turn, settings.TargetRotation, weight)
            : turn;
        localPoses[chain.End].Position =
            Core.Math.TransformPoint(goal, Core.Math.Inverse(parent));
        localPoses[chain.End].Rotation =
            Core.Math.Normalized(Core.Math.Inverse(RotationOf(parent)) * goalTurn);
        model.RebuildFrom(skeleton, localPoses, chain.End);

        TwoBoneIkSettings meet = settings;
        meet.UseTip = true;
        meet.Tip = tip;
        meet.Target = Position(model.At(chain.End));
        meet.MatchRotation = false;
        meet.Weight = 1.0f;
        IkResult met = SolveTwoBone(skeleton, localPoses, model,
            new TwoBoneIkChain(chain.Start, chain.Mid, -1), meet);

        // Reached when the end is on the target and the chain met it.
        result.Error = float.Max(
            Core.Math.Length(Position(model.At(chain.End)) - settings.Target), met.Error);
        result.Reached = result.Error
            <= (ReachTolerance * float.Max(reach, Core.Math.Epsilon));
        return result;
    }
}
