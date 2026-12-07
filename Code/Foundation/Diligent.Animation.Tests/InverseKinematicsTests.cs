using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Xunit;

namespace Diligent.Animation.Tests;

/// The inverse kinematics solvers: a two bone chain reaches a reachable target exactly from every
/// side, keeps its bone lengths and bends in the pole's plane; an unreachable target is clamped
/// short of straight with no NaN; a straight chain bends the same way every frame; weight 0 is
/// byte for byte and 0.5 between; an aim reaches within its limit, clamps beyond it and holds its
/// up axis; bones above a chain never move; and a solve never grows its cache once sized.
public class InverseKinematicsTests
{
    // Pelvis(0) at y 10; a leg: Thigh(1) at the hip, Shin(2) 4 below, Foot(3) 3 below that (bent
    // forward by kneeForward in the bind pose), Toe(4) ahead of the foot; and a spine branch:
    // Spine(5), Neck(6), Head(7), looking down +z.
    internal const int Pelvis = 0;
    internal const int Thigh = 1;
    internal const int Shin = 2;
    internal const int Foot = 3;
    internal const int Toe = 4;
    internal const int Spine = 5;
    internal const int Neck = 6;
    internal const int Head = 7;
    internal const int BoneCount = 8;
    internal const float Reach = 7.0f;

    private static TwoBoneIkChain Leg => new TwoBoneIkChain(Thigh, Shin, Foot);

    [Fact]
    public void ATwoBoneChainReachesAReachableTargetExactlyFromEverySideAndKeepsItsLengths()
    {
        Skeleton skeleton = BuildBody();
        Float3 hip = new Float3(1, 10, 0);
        ModelPoseCache cache = new ModelPoseCache();
        int solved = 0;
        float[] distances = [1.5f, 4.0f, 6.9f];

        // Directions spread over the sphere (a golden angle spiral), at three distances inside
        // reach.
        for (int i = 0; i < 64; i++)
        {
            float y = 1.0f - (2.0f * (i + 0.5f) / 64.0f);
            float r = Core.Math.Sqrt(1.0f - (y * y));
            float phi = 2.399963f * i;
            Float3 direction = new Float3(r * Core.Math.Cos(phi), y, r * Core.Math.Sin(phi));
            foreach (float distance in distances)
            {
                foreach (bool withPole in new[] { false, true })
                {
                    BoneTransform[] pose = BentLeg(skeleton);
                    cache.Build(skeleton, pose);
                    TwoBoneIkSettings settings = new TwoBoneIkSettings
                    {
                        Target = hip + (direction * distance),
                        HasPole = withPole,
                        Pole = hip + new Float3(0, -3, 5),
                    };

                    IkResult result = InverseKinematics.SolveTwoBone(skeleton, pose, cache, Leg,
                        settings);
                    Assert.True(result.Valid);
                    Assert.True(result.Reached);
                    Assert.True(result.Error < (1.0e-4f * Reach));
                    Assert.True(Core.Math.Length(At(cache, Foot) - settings.Target)
                        < (1.0e-4f * Reach));
                    Near(4.0f, Core.Math.Length(At(cache, Shin) - At(cache, Thigh)), 1e-5f);
                    Near(3.0f, Core.Math.Length(At(cache, Foot) - At(cache, Shin)), 1e-5f);
                    Assert.True(Finite(pose));

                    if (withPole)
                    {
                        // The knee lies in the plane of hip, target and pole, on the pole's side.
                        Float3 toTarget = settings.Target - hip;
                        Float3 toPole = settings.Pole - hip;
                        Float3 normal = Core.Math.Cross(toTarget, toPole);
                        if (Core.Math.Length(normal)
                            > (0.1f * Core.Math.Length(toTarget) * Core.Math.Length(toPole)))
                        {
                            Float3 knee = At(cache, Shin) - hip;
                            Assert.True(System.Math.Abs(
                                Core.Math.Dot(knee, Core.Math.Normalized(normal))) < 1.0e-3f);
                            Float3 along = Core.Math.Normalized(toTarget);
                            Assert.True(Core.Math.Dot(
                                knee - (along * Core.Math.Dot(knee, along)),
                                toPole - (along * Core.Math.Dot(toPole, along))) > 0.0f);
                        }
                    }

                    solved++;
                }
            }
        }

        Assert.Equal(384, solved);
    }

    [Fact]
    public void AnUnreachableTargetIsClampedShortOfStraightNeverNaN()
    {
        Skeleton skeleton = BuildBody();
        Float3 hip = new Float3(1, 10, 0);
        ModelPoseCache cache = new ModelPoseCache();

        // Too far: pointed at it, stopped at 0.995 of full reach.
        BoneTransform[] pose = BentLeg(skeleton);
        cache.Build(skeleton, pose);
        TwoBoneIkSettings far = new TwoBoneIkSettings { Target = hip + new Float3(0, 0, 20) };
        IkResult result = InverseKinematics.SolveTwoBone(skeleton, pose, cache, Leg, far);
        Assert.True(result.Valid);
        Assert.False(result.Reached);
        Float3 foot = At(cache, Foot) - hip;
        Near(InverseKinematics.TwoBoneMaxReach * Reach, Core.Math.Length(foot), 1e-4f);
        Assert.True(Core.Math.Dot(Core.Math.Normalized(foot), new Float3(0, 0, 1))
            > (1.0f - 1.0e-5f));
        Near(20.0f - (InverseKinematics.TwoBoneMaxReach * Reach), result.Error, 1e-3f);

        // At the chain's start: folded to its shortest, finite. |4 - 3|.
        pose = BentLeg(skeleton);
        cache.Build(skeleton, pose);
        result = InverseKinematics.SolveTwoBone(skeleton, pose, cache, Leg,
            new TwoBoneIkSettings { Target = hip });
        Assert.True(result.Valid);
        Assert.True(Finite(pose));
        Near(1.0f, Core.Math.Length(At(cache, Foot) - hip), 1e-3f);

        // A straight chain and a target straight behind it: finite, and reached.
        pose = BindPose(skeleton);
        cache.Build(skeleton, pose);
        result = InverseKinematics.SolveTwoBone(skeleton, pose, cache, Leg,
            new TwoBoneIkSettings { Target = hip + new Float3(0, 3, 0) });
        Assert.True(result.Valid);
        Assert.True(Finite(pose));
        Assert.True(result.Reached);

        // Bones that do not form a chain change nothing.
        pose = BentLeg(skeleton);
        BoneTransform[] before = BentLeg(skeleton);
        cache.Build(skeleton, pose);
        TwoBoneIkSettings broken = new TwoBoneIkSettings { Target = hip + new Float3(0, -5, 1) };
        Assert.False(InverseKinematics.SolveTwoBone(skeleton, pose, cache,
            new TwoBoneIkChain(Thigh, Spine, Head), broken).Valid);
        Assert.False(InverseKinematics.SolveTwoBone(skeleton, pose, cache,
            new TwoBoneIkChain(Thigh, Shin, 99), broken).Valid);
        SameBytes(pose, before);
    }

    [Fact]
    public void AStraightChainBendsByTheBindPoseThenTheHingeTheSameWayEachFrame()
    {
        Float3 hip = new Float3(1, 10, 0);

        // Straight below: nothing in the target picks a side.
        TwoBoneIkSettings settings = new TwoBoneIkSettings
        {
            Target = hip + new Float3(0, -5, 0),
        };

        // The bind pose's bend: a knee bound forward bends forward.
        Skeleton bound = BuildBody(0.3f);
        BoneTransform[] pose = BindPose(bound);

        // The animation holds it straight.
        pose[Shin].Position = new Float3(0, -4, 0);
        pose[Foot].Position = new Float3(0, -3, 0);
        ModelPoseCache cache = new ModelPoseCache();
        cache.Build(bound, pose);
        Assert.True(InverseKinematics.SolveTwoBone(bound, pose, cache, Leg, settings).Reached);
        Assert.True(At(cache, Shin).Z > 0.5f);

        // No bind bend: the hinge decides. cross(x, -y) = -z: the mid moves toward
        // cross(hinge, chain direction).
        Skeleton straight = BuildBody();
        TwoBoneIkSettings hinged = settings;
        hinged.HingeAxis = new Float3(1, 0, 0);
        pose = BindPose(straight);
        cache = new ModelPoseCache();
        cache.Build(straight, pose);
        Assert.True(InverseKinematics.SolveTwoBone(straight, pose, cache, Leg, hinged).Reached);
        Assert.True(At(cache, Shin).Z < -0.5f);

        // Nothing to go by: a fixed side, the same on every frame and on the frame after.
        Skeleton plain = BuildBody();
        BoneTransform[] first = BindPose(plain);
        BoneTransform[] second = BindPose(plain);
        ModelPoseCache a = new ModelPoseCache();
        ModelPoseCache b = new ModelPoseCache();
        a.Build(plain, first);
        b.Build(plain, second);
        Assert.True(InverseKinematics.SolveTwoBone(plain, first, a, Leg, settings).Reached);
        Assert.True(InverseKinematics.SolveTwoBone(plain, second, b, Leg, settings).Reached);
        SameBytes(first, second);

        // The next frame starts from this bent pose: the knee stays where it went.
        Float3 knee = At(a, Shin);
        Assert.True(InverseKinematics.SolveTwoBone(plain, first, a, Leg, settings).Reached);
        Assert.True(Core.Math.Length(At(a, Shin) - knee) < 1.0e-4f);
    }

    [Fact]
    public void WeightNoughtIsByteForByteAHalfIsBetweenAndTheEndCanTurn()
    {
        Skeleton skeleton = BuildBody();
        Float3 hip = new Float3(1, 10, 0);
        TwoBoneIkSettings settings = new TwoBoneIkSettings
        {
            Target = hip + new Float3(1, -4, 3),
            Pole = hip + new Float3(0, 0, 5),
            HasPole = true,
        };

        BoneTransform[] original = BentLeg(skeleton);
        BoneTransform[] untouched = BentLeg(skeleton);
        ModelPoseCache cache = new ModelPoseCache();
        cache.Build(skeleton, untouched);
        settings.Weight = 0.0f;
        Assert.True(
            InverseKinematics.SolveTwoBone(skeleton, untouched, cache, Leg, settings).Valid);
        SameBytes(untouched, original);

        BoneTransform[] full = BentLeg(skeleton);
        ModelPoseCache fullCache = new ModelPoseCache();
        fullCache.Build(skeleton, full);
        settings.Weight = 1.0f;
        Assert.True(
            InverseKinematics.SolveTwoBone(skeleton, full, fullCache, Leg, settings).Reached);

        BoneTransform[] half = BentLeg(skeleton);
        ModelPoseCache halfCache = new ModelPoseCache();
        halfCache.Build(skeleton, half);
        settings.Weight = 0.5f;
        IkResult result =
            InverseKinematics.SolveTwoBone(skeleton, half, halfCache, Leg, settings);
        Assert.False(result.Reached);
        foreach (int bone in new[] { Thigh, Shin })
        {
            Quaternion between =
                Core.Math.Slerp(original[bone].Rotation, full[bone].Rotation, 0.5f);
            Assert.True(System.Math.Abs(Dot(half[bone].Rotation, between)) > (1.0f - 1.0e-6f));
        }

        ModelPoseCache originalCache = new ModelPoseCache();
        originalCache.Build(skeleton, original);
        Assert.True(result.Error > 1.0e-3f);
        Assert.True(result.Error
            < Core.Math.Length(At(originalCache, Foot) - settings.Target));

        // MatchRotation: the end bone takes the target's model rotation.
        BoneTransform[] turned = BentLeg(skeleton);
        ModelPoseCache turnedCache = new ModelPoseCache();
        turnedCache.Build(skeleton, turned);
        settings.Weight = 1.0f;
        settings.MatchRotation = true;
        settings.TargetRotation = Quaternion.FromAxisAngle(
            Core.Math.Normalized(new Float3(1, 1, 0)), 0.7f);
        Assert.True(
            InverseKinematics.SolveTwoBone(skeleton, turned, turnedCache, Leg, settings).Reached);
        Assert.True(System.Math.Abs(Dot(
            InverseKinematics.RotationOf(turnedCache.At(Foot)), settings.TargetRotation))
            > (1.0f - 1.0e-5f));
    }

    [Fact]
    public void ASolveRebuildsFromTheChainDownAndBonesAboveAndBesideNeverMove()
    {
        Skeleton skeleton = BuildBody();
        BoneTransform[] pose = BentLeg(skeleton);
        ModelPoseCache cache = new ModelPoseCache();
        cache.Build(skeleton, pose);

        Float4x4[] above = new Float4x4[BoneCount];
        for (int i = 0; i < BoneCount; i++)
        {
            above[i] = cache.At(i);
        }

        TwoBoneIkSettings settings = new TwoBoneIkSettings
        {
            Target = new Float3(1.5f, 5, 2),
        };
        Assert.True(
            InverseKinematics.SolveTwoBone(skeleton, pose, cache, Leg, settings).Reached);
        foreach (int bone in new[] { Pelvis, Spine, Neck, Head })
        {
            Float4x4 now = cache.At(bone);
            Assert.True(
                MemoryMarshal.AsBytes(new ReadOnlySpan<Float4x4>(above, bone, 1))
                    .SequenceEqual(MemoryMarshal.AsBytes(
                        MemoryMarshal.CreateReadOnlySpan(ref now, 1))));
        }

        // And what it rebuilt matches a full build of the pose it left.
        ModelPoseCache fresh = new ModelPoseCache();
        fresh.Build(skeleton, pose);
        for (int i = 0; i < BoneCount; i++)
        {
            Assert.True(Core.Math.Length(At(cache, i) - At(fresh, i)) < 1.0e-5f);
        }

        // Carried along.
        Near(1.0f, Core.Math.Length(At(cache, Toe) - At(cache, Foot)), 1e-5f);
    }

    [Fact]
    public void AnAimReachesWithinItsLimitsHoldsBeyondThemSharesTheSwingAndHoldsItsUpAxis()
    {
        Skeleton skeleton = BuildBody();
        int[] spine = [Spine, Neck, Head];
        float[] shares = [0.3f, 0.5f, 1.0f];
        Float3 head = new Float3(0, 13.5f, 0);
        ModelPoseCache cache = new ModelPoseCache();

        // Within the limit: exact, every bone turned, no roll.
        BoneTransform[] pose = BindPose(skeleton);
        cache.Build(skeleton, pose);
        AimIkSettings settings = new AimIkSettings
        {
            Target = head + new Float3(3, 1, 5),
        };
        IkResult result =
            InverseKinematics.SolveAim(skeleton, pose, cache, spine, shares, settings);
        Assert.True(result.Valid);
        Assert.True(result.Reached);
        Assert.True(result.Error < 1.0e-3f);
        Float3 aim = Axis(cache, Head, 2);
        Assert.True(Core.Math.Dot(aim,
            Core.Math.Normalized(settings.Target - At(cache, Head))) > (1.0f - 1.0e-6f));
        foreach (int bone in spine)
        {
            // Each took a share.
            Assert.True(System.Math.Abs(pose[bone].Rotation.W) < (1.0f - 1.0e-4f));
        }

        // The up axis leans where the animated up did (straight up), turned only by the swing.
        Float3 up = Axis(cache, Head, 1);
        Float3 upWanted = Core.Math.Normalized(
            new Float3(0, 1, 0) - (aim * Core.Math.Dot(new Float3(0, 1, 0), aim)));
        Assert.True(Core.Math.Dot(up, upWanted) > (1.0f - 1.0e-5f));

        // Beyond the turn limit: stopped at MaxTurn from the animated direction.
        pose = BindPose(skeleton);
        cache.Build(skeleton, pose);
        settings = new AimIkSettings { Target = head + new Float3(5, 0, -1) };
        result = InverseKinematics.SolveAim(skeleton, pose, cache, spine, shares, settings);
        Assert.True(result.Valid);
        Assert.False(result.Reached);
        Near(60.0f * Core.Math.DegToRad,
            Core.Math.Acos(Core.Math.Clamp(
                Core.Math.Dot(Axis(cache, Head, 2), new Float3(0, 0, 1)), -1.0f, 1.0f)),
            1e-3f);
        Assert.True(Finite(pose));

        // Turn and tilt are separate limits: a wide turn within, a steep tilt held.
        pose = BindPose(skeleton);
        cache.Build(skeleton, pose);
        AimIkSettings limited = new AimIkSettings
        {
            MaxTurn = 60.0f * Core.Math.DegToRad,
            MaxTilt = 30.0f * Core.Math.DegToRad,

            // 45 degrees to the side: within the turn.
            Target = head + new Float3(5, 0, 5),
        };
        result = InverseKinematics.SolveAim(skeleton, pose, cache, spine.AsSpan(2, 1), default,
            limited);
        Assert.True(result.Reached);
        Assert.False(result.BeyondLimits);

        // 45 degrees up: past the tilt.
        pose = BindPose(skeleton);
        cache.Build(skeleton, pose);
        limited.Target = head + new Float3(0, 5, 5);
        result = InverseKinematics.SolveAim(skeleton, pose, cache, spine.AsSpan(2, 1), default,
            limited);
        Assert.False(result.Reached);
        Assert.True(result.BeyondLimits);
        aim = Axis(cache, Head, 2);
        Assert.True(System.Math.Abs(aim.Y - Core.Math.Sin(30.0f * Core.Math.DegToRad))
            < 1.0e-3f);
        Assert.True(System.Math.Abs(aim.X) < 1.0e-4f);

        // A target behind: turned to its side as far as the turn goes, never up and over. Behind
        // and a little to +x, level, then also high above: the old cone swung these over the top
        // of the head; the limits hold them at the side.
        Float3[] behind = [new Float3(1, 0, -10), new Float3(1, 9, -10)];
        float[] rise = [0.0f, Core.Math.Sin(30.0f * Core.Math.DegToRad)];
        for (int i = 0; i < 2; i++)
        {
            pose = BindPose(skeleton);
            cache.Build(skeleton, pose);
            limited.Target = head + behind[i];
            result = InverseKinematics.SolveAim(skeleton, pose, cache, spine, shares, limited);
            Assert.True(result.Valid);
            Assert.True(result.BeyondLimits);
            aim = Axis(cache, Head, 2);

            // Still facing forward of the animated aim.
            Assert.True(aim.Z > 0.0f);
            Assert.True(System.Math.Abs(aim.Y - rise[i]) < 1.0e-3f);
            Float3 level = Core.Math.Normalized(new Float3(aim.X, 0, aim.Z));
            Assert.True(System.Math.Abs(
                Core.Math.Atan2(level.X, level.Z) - (60.0f * Core.Math.DegToRad)) < 1.0e-3f);
            Assert.True(Finite(pose));
        }

        // Weight 0 still reports a target beyond the limits, the pose untouched.
        pose = BindPose(skeleton);
        BoneTransform[] original = BindPose(skeleton);
        cache.Build(skeleton, pose);
        AimIkSettings idle = new AimIkSettings
        {
            Target = head + new Float3(0, 0, -5),
            Weight = 0.0f,
        };
        Assert.True(InverseKinematics.SolveAim(skeleton, pose, cache, spine, shares, idle)
            .BeyondLimits);
        SameBytes(pose, original);
        idle.Target = head + new Float3(0, 0, 5);
        Assert.False(InverseKinematics.SolveAim(skeleton, pose, cache, spine, shares, idle)
            .BeyondLimits);

        // An up direction: the head rolls toward it.
        pose = BindPose(skeleton);
        cache.Build(skeleton, pose);
        AimIkSettings rolled = new AimIkSettings
        {
            Target = head + new Float3(0, 0, 10),
            HasUp = true,
            Up = new Float3(1, 0, 0),
        };
        Assert.True(InverseKinematics.SolveAim(skeleton, pose, cache, spine.AsSpan(2, 1),
            default, rolled).Reached);
        Assert.True(Core.Math.Dot(Axis(cache, Head, 1), new Float3(1, 0, 0))
            > (1.0f - 1.0e-5f));

        // Weight 0: byte for byte.
        pose = BindPose(skeleton);
        original = BindPose(skeleton);
        cache.Build(skeleton, pose);
        AimIkSettings quiet = new AimIkSettings
        {
            Target = head + new Float3(3, 1, 5),
            Weight = 0.0f,
        };
        Assert.True(InverseKinematics.SolveAim(skeleton, pose, cache, spine, shares, quiet)
            .Valid);
        SameBytes(pose, original);
    }

    /// A standing leg is nearly straight: the clamp short of locking must not pull it up off the
    /// ground it already reaches, toward a target where it stands or one beyond it.
    [Fact]
    public void AChainTheAnimationHoldsStraighterThanTheClampKeepsItsOwnSpan()
    {
        Skeleton skeleton = BuildBody();
        Float3 hip = new Float3(1, 10, 0);
        BoneTransform[] pose = BindPose(skeleton);

        // 0.9998 of full reach.
        pose[Shin].Rotation = Quaternion.FromAxisAngle(new Float3(1, 0, 0), -0.05f);
        ModelPoseCache cache = new ModelPoseCache();
        cache.Build(skeleton, pose);
        float span = Core.Math.Length(At(cache, Foot) - hip);
        Assert.True(span > (InverseKinematics.TwoBoneMaxReach * Reach));

        TwoBoneIkSettings settings = new TwoBoneIkSettings { Target = At(cache, Foot) };
        Assert.True(
            InverseKinematics.SolveTwoBone(skeleton, pose, cache, Leg, settings).Reached);
        settings.Target = hip + (Core.Math.Normalized(At(cache, Foot) - hip) * 20.0f);
        _ = InverseKinematics.SolveTwoBone(skeleton, pose, cache, Leg, settings);
        Near(span, Core.Math.Length(At(cache, Foot) - hip), 1e-5f);
    }

    /// The body's leg without its foot: the chain ends at a point 3 below the shin, carried by it.
    [Fact]
    public void ATipInTheMidBonesSpaceEndsAChainWhoseShinHasNoChild()
    {
        Skeleton skeleton = BuildBody();
        Float3 hip = new Float3(1, 10, 0);
        TwoBoneIkSettings settings = new TwoBoneIkSettings
        {
            UseTip = true,
            Tip = new Float3(0, -3, 0),
        };

        ModelPoseCache cache = new ModelPoseCache();
        Float3[] points =
            [new Float3(1, 5, 2), new Float3(3, 6, -1), new Float3(1, 4, 0)];
        foreach (Float3 at in points)
        {
            BoneTransform[] pose = BentLeg(skeleton);
            cache.Build(skeleton, pose);
            settings.Target = at;
            IkResult result = InverseKinematics.SolveTwoBone(skeleton, pose, cache,
                new TwoBoneIkChain(Thigh, Shin, -1), settings);
            Assert.True(result.Valid);
            Assert.True(result.Reached);
            Assert.True(Core.Math.Length(
                Core.Math.TransformPoint(settings.Tip, cache.At(Shin)) - at)
                < (1.0e-4f * Reach));
            Near(4.0f, Core.Math.Length(At(cache, Shin) - hip), 1e-5f);
        }
    }

    /// The solvers hold no growable storage of their own (the poses a weight blend keeps back are
    /// stack allocated), so what could allocate per frame is the cache, and its storage must
    /// neither move nor grow once sized.
    [Fact]
    public void ASolveNeverGrowsTheCacheOnceSized()
    {
        Skeleton skeleton = BuildBody();
        ModelPoseCache cache = new ModelPoseCache();
        BoneTransform[] pose = BentLeg(skeleton);
        int[] spine = [Spine, Neck, Head];
        float[] shares = [0.3f, 0.5f, 1.0f];
        TwoBoneIkSettings leg = new TwoBoneIkSettings { Target = new Float3(1, 5, 1) };
        AimIkSettings look = new AimIkSettings { Target = new Float3(2, 14, 6) };

        cache.Build(skeleton, pose);
        _ = InverseKinematics.SolveTwoBone(skeleton, pose, cache, Leg, leg);
        _ = InverseKinematics.SolveAim(skeleton, pose, cache, spine, shares, look);

        // The Beef compared the span's Ptr. A span over a List's backing array moves only when
        // that array is replaced, so the address of its first element says the same thing.
        nint storage = Address(cache.Model);
        for (int frame = 0; frame < 20; frame++)
        {
            cache.Build(skeleton, pose);
            leg.Target = new Float3(1.0f + (0.1f * frame), 5, 1);
            look.Target = new Float3(2, 14, 6.0f - (0.2f * frame));
            _ = InverseKinematics.SolveTwoBone(skeleton, pose, cache, Leg, leg);
            _ = InverseKinematics.SolveAim(skeleton, pose, cache, spine, shares, look);
        }

        Assert.Equal(storage, Address(cache.Model));
        Assert.Equal(BoneCount, cache.Model.Length);
    }

    internal static Skeleton BuildBody(float kneeForward = 0.0f)
    {
        Skeleton skeleton = new Skeleton(BoneCount);
        int[] parents = [-1, Pelvis, Thigh, Shin, Foot, Pelvis, Spine, Neck];
        Float3[] offsets =
        [
            new Float3(0, 10, 0), new Float3(1, 0, 0), new Float3(0, -4, kneeForward),
            new Float3(0, -3, -kneeForward), new Float3(0, 0, 1), new Float3(0, 2, 0),
            new Float3(0, 1, 0), new Float3(0, 0.5f, 0),
        ];

        for (int i = 0; i < BoneCount; i++)
        {
            Bone bone = skeleton.Bones[i];
            bone.Index = i;
            bone.ParentIndex = parents[i];
            bone.LocalBindPose.Position = offsets[i];
        }

        skeleton.BuildNameMap();
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        skeleton.ComputeInverseBindPoses();
        return skeleton;
    }

    internal static BoneTransform[] BindPose(Skeleton skeleton)
    {
        BoneTransform[] pose = new BoneTransform[skeleton.BoneCount];
        for (int i = 0; i < skeleton.BoneCount; i++)
        {
            pose[i] = skeleton.GetBone(i)!.LocalBindPose;
        }

        return pose;
    }

    /// The leg as an animation leaves it: the knee bent forward 0.5 rad (the shin turns about x).
    internal static BoneTransform[] BentLeg(Skeleton skeleton)
    {
        BoneTransform[] pose = BindPose(skeleton);
        pose[Shin].Rotation = Quaternion.FromAxisAngle(new Float3(1, 0, 0), -0.5f);
        return pose;
    }

    internal static Float3 At(ModelPoseCache cache, int bone) =>
        InverseKinematics.Position(cache.At(bone));

    internal static Float3 Axis(ModelPoseCache cache, int bone, int row)
    {
        Float4x4 m = cache.At(bone);
        return Core.Math.Normalized(new Float3(m.M[row][0], m.M[row][1], m.M[row][2]));
    }

    internal static bool Finite(ReadOnlySpan<BoneTransform> pose)
    {
        foreach (BoneTransform t in pose)
        {
            float[] v =
            [
                t.Position.X, t.Position.Y, t.Position.Z,
                t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W,
            ];

            foreach (float x in v)
            {
                if (float.IsNaN(x) || float.IsInfinity(x))
                {
                    return false;
                }
            }
        }

        return true;
    }

    internal static void SameBytes(ReadOnlySpan<BoneTransform> a, ReadOnlySpan<BoneTransform> b)
    {
        Assert.Equal(a.Length, b.Length);
        Assert.True(MemoryMarshal.AsBytes(a).SequenceEqual(MemoryMarshal.AsBytes(b)),
            "the poses differ");
    }

    internal static void Near(float expected, float actual, float relative)
    {
        float tolerance = relative
            * float.Max(System.Math.Abs(expected), System.Math.Abs(actual));
        Assert.True(System.Math.Abs(expected - actual) <= tolerance,
            $"expected {expected}, got {actual}");
    }

    private static float Dot(Quaternion a, Quaternion b) =>
        (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z) + (a.W * b.W);

    /// The address of a span's first element, which is what tells whether the storage moved.
    private static nint Address(Span<Float4x4> span)
    {
        unsafe
        {
            return (nint)System.Runtime.CompilerServices.Unsafe.AsPointer(
                ref MemoryMarshal.GetReference(span));
        }
    }
}
