using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Engine.Render;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Math;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Animation.Tests;

/// Inverse kinematics on scene entities: the end bone follows a moving target entity in the world,
/// through a model space that is the mesh entity's (moved and turned apart from the animator); the
/// weight eases over FadeSeconds and the modifier leaves the player at nought; components run in
/// their order; an unknown bone disables with one log line; the facade calls set a point and read
/// the result; and a removed component leaves no modifier behind.
public sealed class IkComponentTests
{
    [Fact]
    public void TheEndBoneFollowsAMovingTargetEntityThroughTheMeshsModelSpace()
    {
        using Stage s = new Stage();
        EntityHandle target = s.Target("Step", new Float3(6, 4, 0));
        s.Leg("LegIk", target);

        // The animator builds its player.
        s.Tick();

        // The IK component finds it and solves.
        s.Tick();
        Assert.True(Length(s.BoneWorld(3) - new Float3(6, 4, 0)) < 1.0e-3f);

        Float3[] points = [new Float3(7, 4, 1), new Float3(4.5f, 5, -1), new Float3(6, 6, 2)];
        foreach (Float3 at in points)
        {
            s.Level.SetLocalTransform(target,
                new Transform(at, Quaternion.Identity, new Float3(1, 1, 1)));

            // The same frame's target: composed fresh in PostUpdate.
            s.Tick();
            Assert.True(Length(s.BoneWorld(3) - at) < 1.0e-3f);
        }

        // The rider walks on: the chain's start moves with it and the foot stays planted.
        Transform riderAt = s.Level.GetLocalTransform(s.Rider);
        riderAt.Position.X += 0.5f;
        s.Level.SetLocalTransform(s.Rider, riderAt);
        s.Tick();
        Assert.True(Length(s.BoneWorld(3) - new Float3(6, 6, 2)) < 1.0e-3f);
    }

    [Fact]
    public void TheWeightEasesOverFadeSecondsAndAtNoughtTheModifierLeavesThePlayer()
    {
        using Stage s = new Stage();
        EntityHandle target = s.Target("Step", new Float3(6, 4, 0));
        s.Leg("LegIk", target).FadeSeconds = 0.5f;
        s.Tick(0.1f);
        for (int frame = 1; frame <= 5; frame++)
        {
            s.Tick(0.1f);
            Assert.True(IsClose(s.LegOf("LegIk").Runtime!.Weight, 0.2f * frame));
        }

        // Fully on.
        Assert.True(Length(s.BoneWorld(3) - new Float3(6, 4, 0)) < 1.0e-3f);
        Assert.Equal(1, s.Player.Modifiers.Count);

        s.EditLegOf("LegIk").Active = false;
        s.Tick(0.25f);
        Assert.True(IsClose(s.LegOf("LegIk").Runtime!.Weight, 0.5f));

        // Half way back.
        Assert.True(Length(s.BoneWorld(3) - new Float3(6, 4, 0)) > 1.0e-2f);
        s.Tick(0.25f);
        Assert.Equal(0.0f, s.LegOf("LegIk").Runtime!.Weight);

        // No solve, no model space build.
        Assert.Equal(0, s.Player.Modifiers.Count);
    }

    [Fact]
    public void ComponentsOnOneAnimatorRunInTheirOrder()
    {
        // Two chains on the same leg reaching for different points: the later one has the last
        // word.
        using Stage s = new Stage();
        EntityHandle a = s.Target("A", new Float3(6, 4, 0));
        EntityHandle b = s.Target("B", new Float3(7, 5, 1));
        s.Leg("IkA", a, 0);
        s.Leg("IkB", b, 1);
        s.Tick();
        s.Tick();
        Assert.True(Length(s.BoneWorld(3) - new Float3(7, 5, 1)) < 1.0e-3f);

        // A now runs after B.
        s.EditLegOf("IkA").Order = 2;
        s.Tick();
        Assert.True(Length(s.BoneWorld(3) - new Float3(6, 4, 0)) < 1.0e-3f);
        Assert.Equal(2, s.Player.Modifiers.Count);
    }

    [Fact]
    public void AnUnknownBoneOrNoAnimatorDisablesItWithOneLogLine()
    {
        IkLog log = new IkLog();
        GlobalLogger.Init(log);
        try
        {
            using Stage s = new Stage();
            EntityHandle target = s.Target("Step", new Float3(6, 4, 0));

            // Not in the skeleton.
            s.Leg("LegIk", target).MidBone = "Knee";
            for (int frame = 0; frame < 10; frame++)
            {
                s.Tick();
            }

            Assert.Equal(IkStatus.UnknownBone, s.LegOf("LegIk").Runtime!.Status);
            Assert.Equal(1, log.Lines);
            Assert.Equal(0, s.Player.Modifiers.Count);

            // Fixed, it solves; an IK entity with no animator above it logs once more.
            s.EditLegOf("LegIk").MidBone = "Shin";

            // An edit re-resolves.
            s.EditLegOf("LegIk").Runtime!.ResolvedFor = null;
            s.Tick();
            Assert.Equal(IkStatus.Solving, s.LegOf("LegIk").Runtime!.Status);
            EntityHandle stray = s.Level.CreateEntity("Stray");
            TwoBoneIkComponentManager legs = s.Level.GetSystem<TwoBoneIkComponentManager>()!;
            legs.Add(stray).StartBone = "Thigh";
            for (int frame = 0; frame < 5; frame++)
            {
                s.Tick();
            }

            Assert.Equal(IkStatus.NoAnimator, legs.Get(stray).Runtime!.Status);
            Assert.Equal(2, log.Lines);
        }
        finally
        {
            GlobalLogger.Shutdown();
        }
    }

    [Fact]
    public void SetTargetGivesAPointTheResultReadsAndRemovalLeavesNothingBehind()
    {
        using Stage s = new Stage();

        // No target entity: the caller's point.
        s.Leg("LegIk", EntityHandle.Invalid);
        EntityHandle owner = s.Level.FindEntityByName("LegIk");
        IkScene.SetTarget(s.Level, owner, new Float3(6, 4, 0));
        s.Tick();
        s.Tick();
        Assert.True(IkScene.Reached(s.Level, owner));
        Assert.True(IkScene.Error(s.Level, owner) < 1.0e-3f);
        Assert.True(Length(s.BoneWorld(3) - new Float3(6, 4, 0)) < 1.0e-3f);

        // Out of reach.
        IkScene.SetTarget(s.Level, owner, new Float3(30, 4, 0));
        s.Tick();
        Assert.False(IkScene.Reached(s.Level, owner));
        Assert.True(IkScene.Error(s.Level, owner) > 10.0f);

        // An aim on the head alongside it: both must reach for Reached.
        EntityHandle head = s.Level.CreateEntity("HeadIk");
        s.Level.SetParent(head, s.Rider);
        ref AimIkComponent aim = ref s.Level.GetSystem<AimIkComponentManager>()!.Add(head);
        aim.Bones!.Add(new AimIkBone("Head", 1.0f));
        aim.FadeSeconds = 0.0f;
        IkScene.SetTarget(s.Level, head, s.BoneWorld(5) + new Float3(1, 0, 3));
        s.Tick();
        Assert.True(IkScene.Reached(s.Level, head));
        Assert.Equal(2, s.Player.Modifiers.Count);

        // Removing the components takes their modifiers off the player (it holds them borrowed).
        s.Level.GetSystem<TwoBoneIkComponentManager>()!.Remove(owner);
        Assert.Equal(1, s.Player.Modifiers.Count);
        s.Level.DestroyEntity(head);
        s.Tick();
        Assert.Equal(0, s.Player.Modifiers.Count);

        // And the player runs on with nothing dangling.
        s.Tick();
        Assert.False(IkScene.Reached(s.Level, head));
    }

    /// A target behind, high above, is held at the turn limit on its side, never over the top.
    [Fact]
    public void AnAimHoldsATargetBehindAtTheTurnLimitOnItsSideNeverOverTheTop()
    {
        using Stage s = new Stage();
        EntityHandle target = s.Target("Coin", new Float3(0, 0, 0));

        // Behind, to +x, high above.
        MoveTo(s, target, FromHead(s, new Float3(1, 9, -10)));
        HeadAim(s, target);
        s.Tick();
        s.Tick();
        Float3 aim = HeadAimModel(s);
        Assert.True(aim.Z > 0.0f);
        Assert.True(Abs(aim.Y - Sin(30.0f * DegToRad)) < 1.0e-3f);
        Assert.True(Abs(Atan2(aim.X, aim.Z) - (60.0f * DegToRad)) < 1.0e-3f);
    }

    /// Release eases off past the limits and comes back when the target does.
    [Fact]
    public void ReleaseEasesOffPastTheLimitsAndComesBackWhenTheTargetDoes()
    {
        using Stage s = new Stage();
        EntityHandle target = s.Target("Coin", new Float3(0, 0, 0));

        // Ahead.
        MoveTo(s, target, FromHead(s, new Float3(1, 0, 4)));
        ref AimIkComponent added = ref HeadAim(s, target);
        added.BeyondLimits = AimBeyondLimits.Release;
        added.FadeSeconds = 0.1f;
        EntityHandle owner = s.Level.FindEntityByName("HeadIk");
        AimIkComponentManager aims = s.Level.GetSystem<AimIkComponentManager>()!;
        for (int i = 0; i < 12; i++)
        {
            s.Tick();
        }

        Assert.True(Abs(aims.Get(owner).Runtime!.Weight - 1.0f) < 1.0e-5f);
        Assert.True(Dot(HeadAimModel(s), Normalized(new Float3(1, 0, 4))) > (1.0f - 1.0e-4f));

        // Behind: past the turn.
        MoveTo(s, target, FromHead(s, new Float3(1, 0, -4)));

        // The frame's ease runs before the frame's solve, so the solve that finds the target
        // beyond starts the ease a frame later.
        s.Tick();
        s.Tick();

        // Easing off, not snapping.
        Assert.True(aims.Get(owner).Runtime!.Weight < 1.0f);
        Assert.True(aims.Get(owner).Runtime!.Weight > 0.0f);
        for (int i = 0; i < 12; i++)
        {
            s.Tick();
        }

        Assert.Equal(0.0f, aims.Get(owner).Runtime!.Weight);

        // The animated aim.
        Assert.True(Dot(HeadAimModel(s), new Float3(0, 0, 1)) > (1.0f - 1.0e-5f));

        // Still watching at weight nought.
        Assert.Equal(1, s.Player.Modifiers.Count);

        // Ahead again.
        MoveTo(s, target, FromHead(s, new Float3(-1, 0, 4)));
        for (int i = 0; i < 12; i++)
        {
            s.Tick();
        }

        Assert.True(Abs(aims.Get(owner).Runtime!.Weight - 1.0f) < 1.0e-5f);
        Assert.True(Dot(HeadAimModel(s), Normalized(new Float3(-1, 0, 4))) > (1.0f - 1.0e-4f));

        // Off: it leaves the player, released or not.
        aims.Edit(owner).Active = false;
        for (int i = 0; i < 12; i++)
        {
            s.Tick();
        }

        Assert.Equal(0, s.Player.Modifiers.Count);
    }

    /// A version 1 record's one maxAngle becomes both limits, held: it loads through the manager
    /// (which accepts version 1 as well as the current one) and consumes nothing past its fields.
    [Fact]
    public void AVersionOneRecordsOneMaxAngleBecomesBothLimitsHeld()
    {
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            // A version 1 record, as a scene saved before the two limits holds it.
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            VersionedPayload.Begin(writer, TypeId.Of("aim_ik"), 1);
            writer.Key("bones");
            List<AimIkBone> bones = [];
            SerializeObjectList(writer, bones);
            Guid nil = Guid.Empty;
            SerializeValue(writer, "target", ref nil);
            SerializeValue(writer, "up", ref nil);
            Float3 aimAxis = new Float3(0, 0, 1);
            SerializeValue(writer, "aimAxis", ref aimAxis);
            Float3 upAxis = new Float3(0, 1, 0);
            SerializeValue(writer, "upAxis", ref upAxis);
            float maxAngle = 70.0f;
            SerializeValue(writer, "maxAngle", ref maxAngle);
            float weight = 1.0f;
            SerializeValue(writer, "weight", ref weight);
            float fade = 0.35f;
            SerializeValue(writer, "fadeSeconds", ref fade);
            bool active = false;
            SerializeValue(writer, "active", ref active);
            int order = 0;
            SerializeValue(writer, "order", ref order);
            bool debugDraw = false;
            SerializeValue(writer, "debugDraw", ref debugDraw);
            VersionedPayload.End(writer);
            uint written = 77;
            SerializeValue(writer, "trailing", ref written);
            Assert.True(writer.IsOk);
        }

        using Scene scene = new Scene();
        AimIkComponentManager aims = scene.AddSystem<AimIkComponentManager>();
        EntityHandle entity = scene.CreateEntity("Head");
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        aims.ReadComponent(reader, entity);
        uint trailing = 0;
        SerializeValue(reader, "trailing", ref trailing);

        // A version 1 record loads.
        Assert.True(reader.IsOk);
        Assert.Equal(70.0f, aims.Get(entity).MaxTurn);
        Assert.Equal(70.0f, aims.Get(entity).MaxTilt);
        Assert.Equal(AimBeyondLimits.Hold, aims.Get(entity).BeyondLimits);
        Assert.Equal(0.35f, aims.Get(entity).FadeSeconds);
        Assert.False(aims.Get(entity).Active);

        // Nothing past the version 1 fields was consumed.
        Assert.Equal(77u, trailing);
    }

    [Fact]
    public void FeetStandOnTheGroundTheScenesRayQueryFindsProbedOnceAFrame()
    {
        // A biped's hips and legs (origin at its feet, ankles 0.1 up) under an animator on Walker.
        Skeleton skeleton = new Skeleton(7);
        string[] names = ["Hips", "ThighL", "ShinL", "FootL", "ThighR", "ShinR", "FootR"];
        int[] parents = [-1, 0, 1, 2, 0, 4, 5];
        Float3[] offsets =
        [
            new Float3(0, 1, 0), new Float3(0.15f, 0, 0), new Float3(0, -0.45f, 0.02f),
            new Float3(0, -0.45f, -0.02f), new Float3(-0.15f, 0, 0),
            new Float3(0, -0.45f, 0.02f), new Float3(0, -0.45f, -0.02f),
        ];
        for (int i = 0; i < 7; i++)
        {
            Bone bone = skeleton.Bones[i];
            bone.Index = i;
            bone.Name = names[i];
            bone.ParentIndex = parents[i];
            bone.LocalBindPose.Position = offsets[i];
        }

        skeleton.BuildNameMap();
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        skeleton.ComputeInverseBindPoses();

        using Scene level = new Scene("feet");
        _ = level.AddSystem<MeshComponentManager>();
        AnimationScene.AddAnimationSceneManagers(level);
        FlatGround ground = level.AddSystem<FlatGround>();

        EntityHandle walker = level.CreateEntity("Walker");
        level.SetLocalTransform(walker, new Transform(new Float3(2, 0, 1),
            Quaternion.FromAxisAngle(new Float3(0, 1, 0), 0.6f), new Float3(1, 1, 1)));
        SkeletalAnimationComponentManager animators =
            level.GetSystem<SkeletalAnimationComponentManager>()!;
        animators.Add(walker).Skeleton.SetDirect(skeleton);
        EntityHandle feet = level.CreateEntity("FeetIk");
        level.SetParent(feet, walker);
        ref FootIkComponent foot = ref level.GetSystem<FootIkComponentManager>()!.Add(feet);
        foot.Legs!.Add(new FootIkLegBones("ThighL", "ShinL", "FootL"));
        foot.Legs.Add(new FootIkLegBones("ThighR", "ShinR", "FootR"));
        foot.PelvisBone = "Hips";
        foot.FadeSeconds = 0.0f;

        ModelPoseCache cache = new ModelPoseCache();
        float FootWorldY(int bone)
        {
            AnimationPlayer player = animators.Get(walker).Player!;
            _ = player.GetSkinningMatrices();
            cache.Build(skeleton, player.GetFinalPoses());
            return TransformPoint(InverseKinematics.Position(cache.At(bone)),
                level.GetWorldMatrix(walker)).Y;
        }

        // A raised floor: both feet rise onto it, the pelvis stays.
        ground.Height = 0.25f;
        level.Update(1.0f / 60.0f);
        Assert.NotNull(animators.Get(walker).Player);
        level.Update(1.0f / 60.0f);
        int castsBefore = ground.Casts;
        Assert.True(Abs(FootWorldY(3) - 0.35f) < 1e-4f);
        Assert.True(Abs(FootWorldY(6) - 0.35f) < 1e-4f);

        // Each read above evaluated the player again: the hits were reused, no ray cast twice.
        Assert.Equal(castsBefore, ground.Casts);
        level.Update(1.0f / 60.0f);
        _ = animators.Get(walker).Player!.GetSkinningMatrices();

        // One per foot per frame.
        Assert.Equal(castsBefore + 2, ground.Casts);

        // A floor below the animation's: the pelvis drops to it (clamped at PelvisDropMax 0.3).
        ground.Height = -0.2f;
        for (int frame = 0; frame < 120; frame++)
        {
            level.Update(1.0f / 60.0f);
        }

        Assert.True(Abs(FootWorldY(3) - -0.1f) < 1e-3f);
        Assert.True(Abs(FootWorldY(0) - 0.8f) < 1e-3f);
    }

    /// The asset pack shape: the Foot is a child of the Root (an IK target bone), the Shin has no
    /// child. A component naming Thigh, Shin, Foot puts the foot on its target and bends the leg
    /// to it.
    [Fact]
    public void AChainWhoseEndIsADetachedIkTargetBoneMovesItAndMeetsIt()
    {
        Skeleton skeleton = new Skeleton(5);
        string[] names = ["Root", "Hips", "Thigh", "Shin", "Foot"];
        int[] parents = [-1, 0, 1, 2, 0];
        Float3[] offsets =
        [
            new Float3(0, 0, 0), new Float3(0, 1, 0), new Float3(0.15f, 0, 0),
            new Float3(0, -0.45f, 0.02f), new Float3(0.15f, 0.1f, 0),
        ];
        for (int i = 0; i < 5; i++)
        {
            Bone bone = skeleton.Bones[i];
            bone.Index = i;
            bone.Name = names[i];
            bone.ParentIndex = parents[i];
            bone.LocalBindPose.Position = offsets[i];
        }

        skeleton.BuildNameMap();
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        skeleton.ComputeInverseBindPoses();

        using Scene level = new Scene("detached");
        _ = level.AddSystem<MeshComponentManager>();
        AnimationScene.AddAnimationSceneManagers(level);
        EntityHandle hero = level.CreateEntity("Hero");
        level.GetSystem<SkeletalAnimationComponentManager>()!.Add(hero).Skeleton
            .SetDirect(skeleton);
        EntityHandle step = level.CreateEntity("Step");
        Float3 at = new Float3(0.25f, 0.3f, 0.2f);
        level.SetLocalTransform(step,
            new Transform(at, Quaternion.Identity, new Float3(1, 1, 1)));
        EntityHandle legIk = level.CreateEntity("LegIk");
        level.SetParent(legIk, hero);
        TwoBoneIkComponentManager legs = level.GetSystem<TwoBoneIkComponentManager>()!;
        ref TwoBoneIkComponent leg = ref legs.Add(legIk);
        leg.StartBone = "Thigh";
        leg.MidBone = "Shin";
        leg.EndBone = "Foot";
        leg.Target = new EntityRef(level.GetEntityId(step));
        leg.FadeSeconds = 0.0f;

        level.Update(1.0f / 60.0f);
        level.Update(1.0f / 60.0f);
        Assert.Equal(IkStatus.Solving, legs.Get(legIk).Runtime!.Status);
        AnimationPlayer player =
            level.GetSystem<SkeletalAnimationComponentManager>()!.Get(hero).Player!;
        _ = player.GetSkinningMatrices();
        ModelPoseCache cache = new ModelPoseCache();
        cache.Build(skeleton, player.GetFinalPoses());
        Assert.True(Length(InverseKinematics.Position(cache.At(4)) - at) < 1.0e-3f);

        // The shin's tip, where it met the foot in the bind pose (0.45 below the shin), meets it
        // again.
        Float3 tip = TransformPoint(new Float3(0, -0.45f, -0.02f), cache.At(3));
        Assert.True(Length(tip - at) < 1.0e-3f);
        Assert.True(IkScene.Reached(level, legIk));
    }

    /// A gameplay root holds the IK; its child holds the animator (an imported model's prefab the
    /// game does not edit). Nothing at or above: the one animator below.
    [Fact]
    public void OnAGameplayRootItDrivesTheOneAnimatorBelowIt()
    {
        IkLog log = new IkLog();
        GlobalLogger.Init(log);
        try
        {
            using Stage s = new Stage();
            EntityHandle player = s.Level.CreateEntity("Player");

            // A child without an animator.
            EntityHandle decoy = s.Level.CreateEntity("Hat");
            s.Level.SetParent(decoy, player);
            s.Level.SetParent(s.Rider, player);
            EntityHandle target = s.Target("Step", new Float3(6, 4, 0));
            TwoBoneIkComponentManager legs = s.Level.GetSystem<TwoBoneIkComponentManager>()!;
            ref TwoBoneIkComponent leg = ref legs.Add(player);
            leg.StartBone = "Thigh";
            leg.MidBone = "Shin";
            leg.EndBone = "Foot";
            leg.Target = new EntityRef(s.Level.GetEntityId(target));
            leg.FadeSeconds = 0.0f;
            s.Tick();
            s.Tick();
            Assert.Equal(IkStatus.Solving, legs.Get(player).Runtime!.Status);
            Assert.Equal(s.Rider, legs.Get(player).Runtime!.Animator);
            Assert.True(Length(s.BoneWorld(3) - new Float3(6, 4, 0)) < 1.0e-3f);
            Assert.Equal(0, log.Lines);

            // A second animated child (a pet, a held prop): which one is meant is no longer clear,
            // and child order must not decide it. The component turns off with one log line.
            EntityHandle pet = s.Level.CreateEntity("Pet");
            s.Level.SetParent(pet, player);
            s.Level.GetSystem<SkeletalAnimationComponentManager>()!.Add(pet).Skeleton
                .SetDirect(s.Skeleton);
            for (int frame = 0; frame < 5; frame++)
            {
                s.Tick();
            }

            Assert.Equal(IkStatus.NoAnimator, legs.Get(player).Runtime!.Status);
            Assert.Equal(1, log.Lines);
            Assert.Equal(0, s.Player.Modifiers.Count);
        }
        finally
        {
            GlobalLogger.Shutdown();
        }
    }

    private static bool IsClose(float a, float b) => Abs(a - b) <= 1e-4f;

    /// The head's aim (its +z) in the skeleton's model space, from the final pose.
    private static Float3 HeadAimModel(Stage s)
    {
        _ = s.Player.GetSkinningMatrices();
        ModelPoseCache cache = new ModelPoseCache();
        cache.Build(s.Skeleton, s.Player.GetFinalPoses());
        Float4x4 m = cache.At(5);
        return Normalized(new Float3(m.M[2][0], m.M[2][1], m.M[2][2]));
    }

    /// A point at `offset` from the head (0, 13, 0) in model space, as a world position.
    private static Float3 FromHead(Stage s, Float3 offset) =>
        TransformPoint(new Float3(0, 13, 0) + offset, s.Level.GetWorldMatrix(s.Body));

    private static ref AimIkComponent HeadAim(Stage s, EntityHandle target)
    {
        EntityHandle e = s.Level.CreateEntity("HeadIk");
        s.Level.SetParent(e, s.Rider);
        ref AimIkComponent c = ref s.Level.GetSystem<AimIkComponentManager>()!.Add(e);
        c.Bones!.Add(new AimIkBone("Head", 1.0f));
        c.Target = new EntityRef(s.Level.GetEntityId(target));
        c.MaxTurn = 60.0f;
        c.MaxTilt = 30.0f;
        c.FadeSeconds = 0.0f;
        return ref c;
    }

    private static void MoveTo(Stage s, EntityHandle e, Float3 at) =>
        s.Level.SetLocalTransform(e,
            new Transform(at, Quaternion.Identity, new Float3(1, 1, 1)));

    /// Counts the IK warnings that reach it.
    private sealed class IkLog : BaseLogger
    {
        public IkLog()
            : base(LogLevel.Warning, "Test")
        {
        }

        public int Lines { get; private set; }

        protected override void WriteFormatted(LogLevel logLevel, StringBuilder line)
        {
            if (line.ToString().Contains("inverse kinematics", StringComparison.Ordinal))
            {
                Lines++;
            }
        }
    }

    /// Flat ground at `Height` everywhere, answered as the scene's solid surface ray query (the
    /// seam physics fills in a running game); counts the rays it is asked.
    private sealed class FlatGround : SceneSystem, ISceneRayQuery
    {
        public float Height;
        public int Casts;

        public override ISceneRayQuery AsRayQuery => this;

        public bool CastRay(Float3 origin, Float3 direction, float maxDistance, uint groupMask,
            out SceneRayHit outHit)
        {
            outHit = new SceneRayHit();
            Casts++;
            if (direction.Y >= -1.0e-6f)
            {
                return false;
            }

            float t = (origin.Y - Height) / -direction.Y;
            if ((t < 0.0f) || (t > maxDistance))
            {
                return false;
            }

            outHit.Distance = t;
            outHit.Position = origin + (direction * t);
            outHit.Normal = new Float3(0, 1, 0);
            return true;
        }
    }

    /// A rider: the animator on Rider (moved and turned), its skinned mesh Body offset under it (so
    /// model space is Body's world, not Rider's), an IK entity per component under Rider, and
    /// targets at the top of the scene.
    private sealed class Stage : IDisposable
    {
        public Stage()
        {
            // Pelvis(0); Thigh(1) at the hip; Shin(2) 4 below; Foot(3) 3 below that; Spine(4);
            // Head(5).
            string[] names = ["Pelvis", "Thigh", "Shin", "Foot", "Spine", "Head"];
            int[] parents = [-1, 0, 1, 2, 0, 4];
            Float3[] offsets =
            [
                new Float3(0, 10, 0), new Float3(1, 0, 0), new Float3(0, -4, 0.2f),
                new Float3(0, -3, -0.2f), new Float3(0, 2, 0), new Float3(0, 1, 0),
            ];
            for (int i = 0; i < 6; i++)
            {
                Bone bone = Skeleton.Bones[i];
                bone.Index = i;
                bone.Name = names[i];
                bone.ParentIndex = parents[i];
                bone.LocalBindPose.Position = offsets[i];
            }

            Skeleton.BuildNameMap();
            Skeleton.FindRootBones();
            Skeleton.BuildChildIndices();
            Skeleton.ComputeInverseBindPoses();

            _ = Level.AddSystem<MeshComponentManager>();
            AnimationScene.AddAnimationSceneManagers(Level);
            Rider = Level.CreateEntity("Rider");
            Level.SetLocalTransform(Rider, new Transform(new Float3(5, 0, -2),
                Quaternion.FromAxisAngle(new Float3(0, 1, 0), 0.6f), new Float3(1, 1, 1)));
            Body = Level.CreateEntity("Body");
            Level.SetParent(Body, Rider);
            Level.SetLocalTransform(Body, new Transform(new Float3(0, 0.5f, 0.3f),
                Quaternion.FromAxisAngle(new Float3(1, 0, 0), 0.2f), new Float3(1, 1, 1)));
            ref SkeletalAnimationComponent animator =
                ref Level.GetSystem<SkeletalAnimationComponentManager>()!.Add(Rider);
            animator.Skeleton.SetDirect(Skeleton);
            animator.MeshEntities!.Add(new EntityRef(Level.GetEntityId(Body)));
        }

        public Skeleton Skeleton { get; } = new Skeleton(6);

        public Scene Level { get; } = new Scene("ik");

        public EntityHandle Rider { get; }

        public EntityHandle Body { get; }

        public AnimationPlayer Player =>
            Level.GetSystem<SkeletalAnimationComponentManager>()!.Get(Rider).Player!;

        public EntityHandle Target(string name, Float3 at)
        {
            EntityHandle e = Level.CreateEntity(name);
            Level.SetLocalTransform(e,
                new Transform(at, Quaternion.Identity, new Float3(1, 1, 1)));
            return e;
        }

        public ref TwoBoneIkComponent Leg(string name, EntityHandle target, int order = 0)
        {
            EntityHandle e = Level.CreateEntity(name);
            Level.SetParent(e, Rider);
            ref TwoBoneIkComponent c = ref Level.GetSystem<TwoBoneIkComponentManager>()!.Add(e);
            c.StartBone = "Thigh";
            c.MidBone = "Shin";
            c.EndBone = "Foot";
            if (Level.IsValid(target))
            {
                c.Target = new EntityRef(Level.GetEntityId(target));
            }

            c.FadeSeconds = 0.0f;
            c.Order = order;
            return ref c;
        }

        public ref readonly TwoBoneIkComponent LegOf(string name) =>
            ref Level.GetSystem<TwoBoneIkComponentManager>()!
                .Get(Level.FindEntityByName(name));

        public ref TwoBoneIkComponent EditLegOf(string name) =>
            ref Level.GetSystem<TwoBoneIkComponentManager>()!
                .Edit(Level.FindEntityByName(name));

        /// The bone's world position as the palette draws it: the final pose, through Body's world.
        public Float3 BoneWorld(int bone)
        {
            _ = Player.GetSkinningMatrices();
            ModelPoseCache cache = new ModelPoseCache();
            cache.Build(Skeleton, Player.GetFinalPoses());
            return TransformPoint(InverseKinematics.Position(cache.At(bone)),
                Level.GetWorldMatrix(Body));
        }

        public void Tick(float seconds = 1.0f / 60.0f)
        {
            Level.Update(seconds);
            _ = Player.GetSkinningMatrices();
        }

        /// The scene first: its animator borrows the skeleton.
        public void Dispose() => Level.Dispose();
    }
}
