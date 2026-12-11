using System;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Engine.Render;
using Diligent.Scenes;
using Diligent.Xml;
using Diligent.Xml.Serialization;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Engine.Animation.Tests;

/// Applying root motion: Entity mode walks and turns the entity through a moved and turned parent,
/// or a named gameplay root; Ignore leaves it; Manual holds the world delta; Character mode walks
/// the character above it and lets it go with one zero move; a version 1 animator record reads
/// with root motion off.
public sealed class RootMotionApplyTests
{
    [Fact]
    public void EntityModeWalksTheEntityByItsClipThroughItsParentOverManyLoops()
    {
        using Stage s = new Stage(2.0f, 0.0f, RootMotionMode.Entity);
        Float3 start = s.Level.GetWorldPosition(s.Walker);
        s.Run(3.0f);
        Float3 moved = s.Level.GetWorldPosition(s.Walker) - start;

        // Three loops: 6 m along the walker's +Z, which the parent's quarter turn points along +X.
        Assert.True(Close(Length(moved), 6.0f, 1e-3f));
        Assert.True(Close(moved.X, 6.0f, 1e-3f));
    }

    /// The model (the animator) is a child of the gameplay root; moving the animator's own entity
    /// would walk the model away from the root and its logic.
    [Fact]
    public void EntityModeMovesANamedGameplayRootTheModelRidingAlongUnderIt()
    {
        using Stage s = new Stage(2.0f, 0.0f, RootMotionMode.Entity);
        s.Animators.Edit(s.Walker).RootMotionTarget =
            new EntityRef(s.Level.GetEntityId(s.Parent));
        Float3 root = s.Level.GetWorldPosition(s.Parent);
        s.Run(1.0f);
        Assert.True(Close(Length(s.Level.GetWorldPosition(s.Parent) - root), 2.0f, 1e-3f));

        // The model stayed put under it.
        Assert.True(Length(s.Level.GetLocalTransform(s.Walker).Position) < 1.0e-6f);
    }

    [Fact]
    public void EntityModeTurnsWithATurnClip()
    {
        using Stage s = new Stage(0.0f, HalfPi, RootMotionMode.Entity);
        s.Run(2.0f);
        Float3 forward = RotateVector(s.Level.GetLocalTransform(s.Walker).Rotation,
            new Float3(0, 0, 1));

        // A half turn in two seconds.
        Assert.True(Close(forward.Z, -1.0f, 1e-3f));
    }

    [Fact]
    public void IgnoreLeavesTheEntityWhereItWasAndManualHoldsTheWorldDelta()
    {
        using (Stage ignore = new Stage(2.0f, 0.0f, RootMotionMode.Ignore))
        {
            Float3 before = ignore.Level.GetWorldPosition(ignore.Walker);
            ignore.Run(1.0f);
            Assert.True(
                Length(ignore.Level.GetWorldPosition(ignore.Walker) - before) < 1.0e-6f);
        }

        using Stage manual = new Stage(3.0f, 0.0f, RootMotionMode.Manual);
        Float3 still = manual.Level.GetWorldPosition(manual.Walker);
        manual.Run(0.5f, 0.1f);

        // Moved nothing.
        Assert.True(Length(manual.Level.GetWorldPosition(manual.Walker) - still) < 1.0e-6f);
        Float3 tick = manual.Animators.Get(manual.Walker).RootMotionState!.WorldTranslation;

        // 3 m/s for 0.1 s, the parent turning +Z to +X.
        Assert.True(Close(tick.X, 0.3f, 1e-3f));
        Assert.True(Abs(tick.Z) < 1.0e-4f);
        Assert.Equal(0.0f, manual.Animators.Get(manual.Walker).RootMotionState!.Yaw);
    }

    /// A pet entity (a scene root) is turned by its logic every frame; its model under it plays a
    /// Walk whose root travels 0.55 m over 1.0417 s, at speed 1.45, in Entity mode aimed at the
    /// pet. It must walk the way the pet faces, at about 0.8 m/s.
    [Fact]
    public void APetTurnedByItsScriptEachFrameWalksTheWayItFaces()
    {
        Skeleton skeleton = new Skeleton(1);
        skeleton.Bones[0].Index = 0;
        skeleton.Bones[0].ParentIndex = -1;
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        float duration = 1.0416666f;
        AnimationClip walk = new AnimationClip("Walk", duration, true);
        walk.RootMotion.Horizontal = true;
        for (int i = 0; i <= 50; i++)
        {
            float t = duration * i / 50.0f;
            walk.RootMotion.Times.Add(t);
            walk.RootMotion.Positions.Add(new Float3(0, 0, 0.55f * t / duration));
            walk.RootMotion.Yaws.Add(0.0f);
        }

        walk.GetOrCreatePositionTrack(0).AddKeyframe(0.0f, new Float3(0, 0, 0));
        walk.GetOrCreatePositionTrack(0).AddKeyframe(duration, new Float3(0, 0, 0));

        using Scene level = new Scene("pet");
        _ = level.AddSystem<MeshComponentManager>();
        AnimationScene.AddAnimationSceneManagers(level);
        EntityHandle pet = level.CreateEntity("Dog");
        EntityHandle model = level.CreateEntity("DogModel");
        level.SetParent(model, pet);
        ref SkeletalAnimationComponent a =
            ref level.GetSystem<SkeletalAnimationComponentManager>()!.Add(model);
        a.Skeleton.SetDirect(skeleton);
        a.Clip.SetDirect(walk);
        a.Speed = 1.45f;
        a.RootMotion = RootMotionMode.Entity;
        a.RootMotionTarget = new EntityRef(level.GetEntityId(pet));
        level.UpdateTransforms();
        float yaw = -88.0f * DegToRad;
        Float3 start = level.GetWorldPosition(pet);
        for (int frame = 0; frame < 120; frame++)
        {
            // The logic turns it, every frame.
            Transform t = level.GetLocalTransform(pet);
            t.Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), yaw);
            level.SetLocalTransform(pet, t);
            level.Update(1.0f / 60.0f);
        }

        Float3 moved = level.GetWorldPosition(pet) - start;
        Assert.True(Close(Length(moved), 0.55f / duration * 1.45f * 2.0f, 0.02f),
            $"moved {Length(moved)}");

        // Facing -88 degrees: toward -X.
        Assert.True(moved.X < -1.5f);
    }

    [Fact]
    public void CharacterModeWalksTheCharacterAboveItAndLetsItGo()
    {
        using Stage s = new Stage(2.0f, 0.5f, RootMotionMode.Character);
        Characters characters = s.Level.AddSystem<Characters>();

        // The character is the walker's parent.
        characters.Character = s.Parent;
        s.Run(0.5f, 0.1f);
        Assert.Equal(5, characters.Moves);
        Assert.False(characters.WrongEntity);

        // m/s, horizontal.
        Assert.True(Close(Length(characters.Last), 2.0f, 0.01f));
        Assert.Equal(0.0f, characters.Last.Y);

        // The character turns with the clip, from its quarter turn by half a second at 0.5 rad/s.
        Float3 facing = RotateVector(s.Level.GetLocalTransform(s.Parent).Rotation,
            new Float3(0, 0, 1));
        Assert.True(Close(Atan2(facing.X, facing.Z), HalfPi + 0.25f, 1e-3f));

        // Ignore: one zero move, then nothing more.
        s.Animators.Edit(s.Walker).RootMotion = RootMotionMode.Ignore;
        s.Run(0.1f, 0.1f);
        Assert.Equal(6, characters.Moves);
        Assert.Equal(0.0f, Length(characters.Last));
        s.Run(0.3f, 0.1f);
        Assert.Equal(6, characters.Moves);

        // Back on, then a caller switches it to Manual mode: one zero move again.
        s.Animators.Edit(s.Walker).RootMotion = RootMotionMode.Character;
        s.Run(0.1f, 0.1f);
        int walking = characters.Moves;
        Assert.True(Length(characters.Last) > 1.0f);
        s.Animators.Edit(s.Walker).RootMotion = RootMotionMode.Manual;
        s.Run(0.2f, 0.1f);
        Assert.Equal(walking + 1, characters.Moves);
        Assert.Equal(0.0f, Length(characters.Last));

        // Back on, then the animator removed: one zero move as it goes.
        s.Animators.Edit(s.Walker).RootMotion = RootMotionMode.Character;
        s.Run(0.1f, 0.1f);
        Assert.True(Length(characters.Last) > 1.0f);
        s.Level.GetSystem<SkeletalAnimationComponentManager>()!.Remove(s.Walker);
        Assert.Equal(0.0f, Length(characters.Last));
    }

    [Fact]
    public void AVersionOneAnimatorRecordReadsWithRootMotionOff()
    {
        XmlDocument document = new XmlDocument();
        Assert.True(document.Parse(
            "<root><object><string name=\"skeleton\">00000000-0000-0000-0000-000000000000</string>"
            + "<string name=\"clip\">00000000-0000-0000-0000-000000000000</string>"
            + "<f32 name=\"speed\">1.5</f32><f32 name=\"startTime\">0</f32>"
            + "<bool name=\"autoPlay\">true</bool>"
            + "<array name=\"meshEntities\" count=\"0\"/></object></root>").IsOk());
        XmlSerializer reader = new XmlSerializer(document);
        reader.PushVersionScope([new SerializedDataVersion(0, 1)]);
        SkeletalAnimationComponent c = new SkeletalAnimationComponent
        {
            MeshEntities = [],
        };
        reader.BeginObject();
        c.Serialize(reader);
        reader.EndObject();
        reader.PopVersionScope();

        // No rootMotion field asked of a version 1 record.
        Assert.True(reader.IsOk);
        Assert.True(Close(c.Speed, 1.5f, 1e-5f));
        Assert.Equal(RootMotionMode.Ignore, c.RootMotion);
    }

    /// The relative comparison this suite's cases use, which the Beef declared as a private static
    /// named Near; the suite's own Near takes absolute tolerances.
    private static bool Close(float a, float b, float relative) =>
        Abs(a - b) <= Max(relative * Max(Abs(a), Abs(b)), 1e-5f);

    /// A clip that walks `metres` a second along +Z and turns `turn` radians a second.
    private static void Walking(AnimationClip clip, float metres, float turn = 0.0f)
    {
        clip.Duration = 1.0f;
        clip.IsLooping = true;
        clip.RootMotion.Horizontal = true;
        clip.RootMotion.Yaw = turn != 0.0f;
        for (int i = 0; i <= 20; i++)
        {
            float t = i / 20.0f;
            clip.RootMotion.Times.Add(t);
            clip.RootMotion.Positions.Add(new Float3(0, 0, metres * t));
            clip.RootMotion.Yaws.Add(turn * t);
        }

        clip.GetOrCreatePositionTrack(0).AddKeyframe(0.0f, new Float3(0, 0, 0));
        clip.GetOrCreatePositionTrack(0).AddKeyframe(1.0f, new Float3(0, 0, 0));
    }

    /// The scene's character capability, as physics provides it, recording what it was told.
    private sealed class Characters : SceneSystem, ISceneCharacterMotion
    {
        public EntityHandle Character = EntityHandle.Invalid;
        public Float3 Last = new Float3(0, 0, 0);
        public int Moves;
        public bool WrongEntity;

        public override ISceneCharacterMotion AsCharacterMotion => this;

        public bool HasCharacter(EntityHandle entity) => entity == Character;

        public void MoveCharacter(EntityHandle entity, Float3 velocity)
        {
            WrongEntity = WrongEntity || (entity != Character);
            Last = velocity;
            Moves++;
        }
    }

    private sealed class Stage : IDisposable
    {
        public Stage(float metres, float turn, RootMotionMode mode)
        {
            Walking(Clip, metres, turn);
            Skeleton.Bones[0].Index = 0;
            Skeleton.Bones[0].ParentIndex = -1;
            Skeleton.FindRootBones();
            Skeleton.BuildChildIndices();
            _ = Level.AddSystem<MeshComponentManager>();
            AnimationScene.AddAnimationSceneManagers(Level);

            // A parent moved and turned a quarter: the walker's travel must come out in the world.
            Parent = Level.CreateEntity("Herd");
            Level.SetLocalTransform(Parent, new Transform(new Float3(10, 0, 0),
                Quaternion.FromAxisAngle(new Float3(0, 1, 0), HalfPi), new Float3(1, 1, 1)));
            Walker = Level.CreateEntity("Dog");
            Level.SetParent(Walker, Parent);
            ref SkeletalAnimationComponent a = ref Animators.Add(Walker);
            a.Skeleton.SetDirect(Skeleton);
            a.Clip.SetDirect(Clip);
            a.RootMotion = mode;
            Level.UpdateTransforms();
        }

        public AnimationClip Clip { get; } = new AnimationClip("Walk");

        public Skeleton Skeleton { get; } = new Skeleton(1);

        public Scene Level { get; } = new Scene("rm");

        public EntityHandle Parent { get; }

        public EntityHandle Walker { get; }

        public SkeletalAnimationComponentManager Animators =>
            Level.GetSystem<SkeletalAnimationComponentManager>()!;

        public void Run(float seconds, float dt = 1.0f / 30.0f)
        {
            for (float t = 0.0f; t < (seconds - 1.0e-4f); t += dt)
            {
                Level.Update(dt);
            }
        }

        /// The scene first: its animator borrows the skeleton and the clip.
        public void Dispose() => Level.Dispose();
    }
}
