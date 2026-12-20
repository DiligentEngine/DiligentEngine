using System.Collections.Generic;
using Diligent.Engine.Render;
using Diligent.Engine.Scenes;
using Diligent.Render;
using Diligent.Runtime;
using Diligent.Scenes;
using static Diligent.Profiling.GlobalProfiler;

namespace Diligent.Engine.Animation;

/// The application level animation subsystem.
///
/// The managers are scene systems, and the scene's own tick drives them. What this does per
/// frame is post each running scene's ended one-shots and passed clip events to their entities
/// (AnimationEntityEvents), and draw the IK components that ask for it (DebugDraw) into each
/// running scene's debug list, which follows the navigation and physics precedent.
public sealed class AnimationSubsystem : Subsystem, ISceneObserver
{
    /// The watched scenes, BORROWED.
    private readonly List<Scene> m_scenes = [];

    /// Scratch: one scene's ended one-shots, drained from its managers.
    private readonly List<OneShotEnded> m_ended = [];

    /// Scratch: one scene's clip events, drained from its managers.
    private readonly List<ClipEventFired> m_events = [];

    public void OnSystemsReady(Scene scene) => m_scenes.Add(scene);

    public void OnDestroying(Scene scene)
    {
        for (int i = m_scenes.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(m_scenes[i], scene))
            {
                m_scenes.RemoveAt(i);
                return;
            }
        }
    }

    public override void Update(float deltaTime)
    {
        // Headless too: before the debug drawing, which needs a renderer.
        PostAnimationEvents();
        RenderSubsystem? render = Manager?.GetSubsystem<RenderSubsystem>();
        if (render == null)
        {
            return;
        }

        foreach (Scene scene in m_scenes)
        {
            TwoBoneIkComponentManager? twoBone = scene.GetSystem<TwoBoneIkComponentManager>();
            AimIkComponentManager? aim = scene.GetSystem<AimIkComponentManager>();
            FootIkComponentManager? feet = scene.GetSystem<FootIkComponentManager>();
            if (((twoBone == null) || (twoBone.Count == 0))
                && ((aim == null) || (aim.Count == 0))
                && ((feet == null) || (feet.Count == 0)))
            {
                continue;
            }

            using (ProfileScope("Animation.IkDebugDraw"))
            {
                DebugDraw draw = render.DebugScene(scene);
                twoBone?.DrawDebug(draw);
                aim?.DrawDebug(draw);
                feet?.DrawDebug(draw);
            }
        }
    }

    protected override void OnReady()
    {
        SceneSubsystem? scenes = Manager?.GetSubsystem<SceneSubsystem>();
        if (scenes == null)
        {
            return;
        }

        scenes.RegisterObserver(this, SceneLifecycleStage.SystemsReady);
        scenes.RegisterObserver(this, SceneLifecycleStage.Destroying);
    }

    protected override void OnShutdown() =>
        Manager?.GetSubsystem<SceneSubsystem>()?.UnregisterObserver(this);

    private void PostAnimationEvents()
    {
        foreach (Scene scene in m_scenes)
        {
            // Drained whether or not anything listens, so the managers' lists never grow.
            m_ended.Clear();
            scene.GetSystem<AnimationGraphComponentManager>()?.DrainEnded(m_ended);
            scene.GetSystem<SkeletalAnimationComponentManager>()?.DrainEnded(m_ended);
            m_events.Clear();
            scene.GetSystem<AnimationGraphComponentManager>()?.DrainEvents(m_events);
            scene.GetSystem<SkeletalAnimationComponentManager>()?.DrainEvents(m_events);
            scene.GetSystem<AnimationEffectsComponentManager>()?.Play(m_events);
            if (!scene.WantsEntityEvents)
            {
                continue;
            }

            foreach (OneShotEnded ended in m_ended)
            {
                EntityEventArg clip = EntityEventArg.FromGuid(ended.Clip);
                scene.PostEntityEvent(new EntityEvent(ended.Entity,
                    AnimationEntityEvents.Finished, new[] { clip }));
            }

            foreach (ClipEventFired fired in m_events)
            {
                EntityEventArg name = EntityEventArg.FromString(fired.Name);
                scene.PostEntityEvent(new EntityEvent(fired.Entity,
                    AnimationEntityEvents.ClipEvent, new[] { name }));
            }
        }

        m_ended.Clear();
        m_events.Clear();
    }
}
