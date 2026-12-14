using Diligent.Animation;
using Diligent.Core;
using Diligent.Engine.Animation;
using Diligent.Engine.Physics;
using Diligent.Engine.Render;
using Diligent.Physics;
using Diligent.Scenes;
using Xunit;

using Math = Diligent.Core.Math;

namespace Diligent.Engine.Integration.Tests;

/// Root motion through a real character: an animator in Character mode walks the character above it
/// by the clip, through the scene's character capability, so it still collides; it stops at a wall,
/// stands when the clip stops, and is let go on Ignore.
public sealed class RootMotionCharacterTests
{
    [Fact]
    public void ACharacterWalkedByItsClipStopsAtAWallAndWhenTheClipDoes()
    {
        Skeleton skeleton = new Skeleton(1);
        skeleton.Bones[0].Index = 0;
        skeleton.Bones[0].ParentIndex = -1;
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        AnimationClip walk = new AnimationClip("Walk", 1.0f, true);
        walk.RootMotion.Horizontal = true;
        for (int i = 0; i <= 10; i++)
        {
            walk.RootMotion.Times.Add(i * 0.1f);
            walk.RootMotion.Positions.Add(new Float3(0, 0, 0.2f * i));
            walk.RootMotion.Yaws.Add(0.0f);
        }

        walk.GetOrCreatePositionTrack(0).AddKeyframe(0.0f, new Float3(0, 0, 0));
        walk.GetOrCreatePositionTrack(0).AddKeyframe(1.0f, new Float3(0, 0, 0));

        using Scene level = new Scene("walk");

        // The backend a host's physics_jolt plugin registers.
        JoltPhysics.Register();
        PhysicsScene.AddPhysicsSceneManagers(level);
        _ = level.AddSystem<MeshComponentManager>();
        AnimationScene.AddAnimationSceneManagers(level);
        RigidBodyComponentManager bodies = level.GetSystem<RigidBodyComponentManager>()!;
        CharacterComponentManager characters = level.GetSystem<CharacterComponentManager>()!;

        void Box(string name, Float3 at, Float3 half)
        {
            EntityHandle e = level.CreateEntity(name);
            level.SetLocalPosition(e, at);
            ref RigidBodyComponent body = ref bodies.Add(e);
            body.Motion = MotionKind.Static;
            body.Layer = PhysicsLayer.Static;
            body.HalfExtents = half;
        }

        Box("floor", new Float3(0, -0.5f, 0), new Float3(50, 0.5f, 50));

        // Its near face at z = 3.75.
        Box("wall", new Float3(0, 1, 4), new Float3(5, 1, 0.25f));

        EntityHandle hero = level.CreateEntity("Hero");
        level.SetLocalPosition(hero, new Float3(0, 0.9f, 0));
        _ = characters.Add(hero);

        // The model under it, its origin at the feet; the animator walks 2 m a second along +Z.
        EntityHandle model = level.CreateEntity("Model");
        level.SetParent(model, hero);
        level.SetLocalPosition(model, new Float3(0, -0.9f, 0));
        SkeletalAnimationComponentManager animators =
            level.GetSystem<SkeletalAnimationComponentManager>()!;
        {
            ref SkeletalAnimationComponent animator = ref animators.Add(model);
            animator.Skeleton.SetDirect(skeleton);
            animator.Clip.SetDirect(walk);
            animator.RootMotion = RootMotionMode.Character;
        }

        level.UpdateTransforms();
        level.Start();
        level.SetSimulationEnabled(true);
        const float Dt = 1.0f / 60.0f;

        void Frame()
        {
            level.FixedUpdate(Dt);
            level.Update(Dt);
        }

        // Where the controller has it: the entity's transform is written by the render time
        // interpolation, which a bare fixed and frame loop never runs.
        float HeroZ() => characters.Get(hero).CurrPosition.Z;

        // A second: about 2 m.
        for (int i = 0; i < 60; i++)
        {
            Frame();
        }

        float afterOne = HeroZ();
        Assert.True(Math.Abs(afterOne - 2.0f) < 0.2f, $"after a second at {afterOne}");

        // Three more: it would be at 8 m through the wall.
        for (int i = 0; i < 180; i++)
        {
            Frame();
        }

        float atWall = HeroZ();
        Assert.True(atWall < 3.75f, $"stopped by the wall, at {atWall}");
        Assert.True(atWall > 3.75f - 0.35f - 0.1f, $"against it, at {atWall}");

        // The clip stops: the character stands rather than walking on by the last move.
        animators.Edit(model).Player!.Stop();
        for (int i = 0; i < 30; i++)
        {
            Frame();
        }

        Assert.True(Math.Abs(characters.Get(hero).MoveVelocity.Z) < 1e-5f);

        // And switched to Ignore, the animator lets the character go.
        animators.Edit(model).Player!.Play(walk);
        Frame();
        Assert.True(characters.Get(hero).MoveVelocity.Z > 1.0f);
        animators.Edit(model).RootMotion = RootMotionMode.Ignore;
        Frame();
        Assert.True(Math.Abs(characters.Get(hero).MoveVelocity.Z) < 1e-5f);
    }
}
