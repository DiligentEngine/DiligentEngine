using System;
using System.Collections.Generic;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Engine.Animation;

/// What an animator does with the root motion its clips carry.
[Reflect]
public enum RootMotionMode : byte
{
    /// Nothing: the character stays where its game puts it (the default).
    Ignore,

    /// The animator's entity, or its RootMotionTarget, moves and turns by it (a non physics
    /// actor).
    Entity,

    /// The nearest character at or above it walks by it (it still collides) and turns.
    Character,

    /// Held for scene.Animation.RootMotionTranslation and RootMotionYaw.
    Manual,
}

/// An animator's root motion as of its last tick: Manual mode holds it to be read, the others
/// use it.
public struct RootMotionRuntime
{
    /// The last tick's travel, in the world.
    public Float3 WorldTranslation = new Float3(0, 0, 0);

    /// And its turn about up, radians.
    public float Yaw = 0.0f;

    /// A character's move is ours to zero when we stop.
    public bool DrivingCharacter = false;

    public EntityHandle Character = EntityHandle.Invalid;

    public RootMotionRuntime()
    {
    }
}

/// An animator's tick of root motion, by its mode. The delta is in the skeleton's model space
/// (the first mesh entity's world), so it is carried into the world through that, whatever lies
/// between the animator and its mesh (an armature at rest).
public static class RootMotionApply
{
    /// A character we were walking stops: one zero move, so it does not walk on by our last.
    public static void Release(Scene scene, ref RootMotionRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(scene);

        if (runtime.DrivingCharacter && scene.IsValid(runtime.Character))
        {
            Mover(scene)?.MoveCharacter(runtime.Character, new Float3(0, 0, 0));
        }

        runtime.DrivingCharacter = false;
        runtime.Character = EntityHandle.Invalid;
    }

    public static void Apply(Scene scene, EntityHandle owner, List<EntityRef>? meshes,
        EntityRef target, RootMotionMode mode, ref RootMotionRuntime runtime,
        RootMotionDelta delta, float deltaTime)
    {
        ArgumentNullException.ThrowIfNull(scene);

        Float4x4 model = scene.ComposeWorldMatrix(ModelEntity(scene, meshes, owner));
        Float3 upWorld = TransformDirection(new Float3(0, 1, 0), model);
        runtime.WorldTranslation = TransformDirection(delta.Translation, model);
        runtime.Yaw = delta.Yaw;
        if (mode != RootMotionMode.Character)
        {
            Release(scene, ref runtime);
        }

        if (mode == RootMotionMode.Entity)
        {
            // The named entity (a gameplay root holding the model), else the animator's own:
            // moved in its parent's space, turned about the model's up.
            EntityHandle moved = owner;
            if (!target.IsNil)
            {
                EntityHandle named = scene.FindEntity(target.Id);
                if (!scene.IsValid(named))
                {
                    return;
                }

                moved = named;
            }

            EntityHandle parent = scene.GetParent(moved);
            Float3 local = scene.IsValid(parent)
                ? TransformDirection(runtime.WorldTranslation,
                    Inverse(scene.ComposeWorldMatrix(parent)))
                : runtime.WorldTranslation;
            Transform t = scene.GetLocalTransform(moved);
            t.Position += local;
            scene.SetLocalTransform(moved, t);
            Turn(scene, moved, delta.Yaw, upWorld);
            return;
        }

        if (mode != RootMotionMode.Character)
        {
            return;
        }

        ISceneCharacterMotion? mover = Mover(scene);
        EntityHandle e = owner;
        for (int depth = 0; (mover != null) && scene.IsValid(e) && (depth < 1024); depth++)
        {
            if (mover.HasCharacter(e))
            {
                break;
            }

            e = scene.GetParent(e);
        }

        if ((mover == null) || !scene.IsValid(e) || !mover.HasCharacter(e))
        {
            Release(scene, ref runtime);
            return;
        }

        if (runtime.DrivingCharacter && (runtime.Character != e))
        {
            Release(scene, ref runtime);
        }

        // A velocity for the next fixed step: the controller collides and slides, one step late.
        Float3 velocity = (deltaTime > 0.0f)
            ? runtime.WorldTranslation * (1.0f / deltaTime)
            : new Float3(0, 0, 0);
        velocity.Y = 0.0f;
        mover.MoveCharacter(e, velocity);
        runtime.DrivingCharacter = true;
        runtime.Character = e;
        Turn(scene, e, delta.Yaw, upWorld);
    }

    private static ISceneCharacterMotion? Mover(Scene scene)
    {
        foreach (SceneSystem system in scene.Systems)
        {
            ISceneCharacterMotion? mover = system.AsCharacterMotion;
            if (mover != null)
            {
                return mover;
            }
        }

        return null;
    }

    /// The entity whose world is the skeleton's model space: the first mesh it feeds, else its
    /// own.
    private static EntityHandle ModelEntity(Scene scene, List<EntityRef>? meshes,
        EntityHandle owner)
    {
        if (meshes != null)
        {
            foreach (EntityRef mesh in meshes)
            {
                EntityHandle e = scene.FindEntity(mesh.Id);
                if (scene.IsValid(e))
                {
                    return e;
                }
            }
        }

        return owner;
    }

    /// Turns `entity` by `yaw` about the model's up (`upWorld`), seen in its own frame.
    private static void Turn(Scene scene, EntityHandle entity, float yaw, Float3 upWorld)
    {
        if (yaw == 0.0f)
        {
            return;
        }

        Float3 axis = TransformDirection(upWorld, Inverse(scene.ComposeWorldMatrix(entity)));
        axis = (LengthSquared(axis) > 1.0e-12f) ? Normalized(axis) : new Float3(0, 1, 0);
        Transform t = scene.GetLocalTransform(entity);
        t.Rotation = Normalized(t.Rotation * Quaternion.FromAxisAngle(axis, yaw));
        scene.SetLocalTransform(entity, t);
    }
}
