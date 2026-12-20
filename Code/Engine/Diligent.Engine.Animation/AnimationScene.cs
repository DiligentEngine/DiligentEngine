using System;
using Diligent.Scenes;

namespace Diligent.Engine.Animation;

/// THE animation manager set for a scene.
///
/// Injected by the subsystem at runtime AND by a headless consumer that never has one, so a
/// manager added here reaches both rather than only the path someone remembered.
public static class AnimationScene
{
    public static void AddAnimationSceneManagers(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        _ = scene.AddSystem<AnimationGraphComponentManager>();
        _ = scene.AddSystem<SkeletalAnimationComponentManager>();
        _ = scene.AddSystem<InstancedSkinningComponentManager>();
        _ = scene.AddSystem<PropertyAnimatorComponentManager>();

        // Inverse kinematics: pose modifiers on the players above.
        _ = scene.AddSystem<TwoBoneIkComponentManager>();
        _ = scene.AddSystem<AimIkComponentManager>();
        _ = scene.AddSystem<FootIkComponentManager>();

        // Entities that follow a bone, and the effects clip events play at one.
        _ = scene.AddSystem<BoneAttachmentComponentManager>();
        _ = scene.AddSystem<AnimationEffectsComponentManager>();
    }
}
