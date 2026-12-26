using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Core.Logging;
using Diligent.Scenes;
using Diligent.Sprites;
using Diligent.Sprites.Resource;

namespace Diligent.Engine.Render;

/// The pool of sprite animators, which plays each one's clip on its entity's sprite.
///
/// A clip plays only while the scene simulates, so an editor's still scene keeps the frame its
/// sprite was given. An animator waits while its sprite's atlas loads; one whose atlas has no
/// clip of the name says so once and stops.
public sealed class SpriteAnimatorComponentManager : SerializableComponentManager<SpriteAnimatorComponent>
{
    private readonly List<SpriteClipEvent> m_passed = [];
    private readonly HashSet<string> m_warned = new(StringComparer.Ordinal);

    // ---- the control surface ----

    /// Plays `clip` of the sprite's atlas from its start, or the animator's own clip when none is
    /// named. Starting over is what playing the clip already playing does.
    public void Play(EntityHandle entity, string clip = "")
    {
        ArgumentNullException.ThrowIfNull(clip);

        ref SpriteAnimatorComponent animator = ref Edit(entity);
        if (Unsafe.IsNullRef(ref animator))
        {
            return;
        }

        animator.Playing = (clip.Length != 0) ? clip : animator.Clip;
        animator.Time = 0.0f;
        animator.State = SpriteAnimatorState.Playing;
        animator.Started = true;
    }

    /// Stops where it is, the sprite keeping the frame it shows.
    public void Stop(EntityHandle entity)
    {
        ref SpriteAnimatorComponent animator = ref Edit(entity);
        if (!Unsafe.IsNullRef(ref animator))
        {
            animator.State = SpriteAnimatorState.Idle;
            animator.Started = true;
        }
    }

    public bool IsPlaying(EntityHandle entity) =>
        StateOf(entity) == SpriteAnimatorState.Playing;

    /// Whether a clip played once has reached its end.
    public bool HasEnded(EntityHandle entity) => StateOf(entity) == SpriteAnimatorState.Ended;

    /// The clip playing or last played; empty when none has.
    public string PlayingClip(EntityHandle entity)
    {
        ref readonly SpriteAnimatorComponent animator = ref Get(entity);
        return Unsafe.IsNullRef(in animator) ? string.Empty : animator.Playing;
    }

    public SpriteAnimatorState StateOf(EntityHandle entity)
    {
        ref readonly SpriteAnimatorComponent animator = ref Get(entity);
        return Unsafe.IsNullRef(in animator) ? SpriteAnimatorState.Idle : animator.State;
    }

    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        Scene? scene = Scene;
        if ((phase != ScenePhase.PostUpdate) || (scene == null) || !scene.SimulationEnabled)
        {
            return;
        }

        SpriteComponentManager? sprites = scene.GetSystem<SpriteComponentManager>();
        if (sprites == null)
        {
            return;
        }

        ForEachEdit((ref SpriteAnimatorComponent animator, EntityHandle owner) =>
            Tick(scene, sprites, ref animator, owner, deltaTime));
    }

    private void Tick(Scene scene, SpriteComponentManager sprites,
        ref SpriteAnimatorComponent animator, EntityHandle owner, float deltaTime)
    {
        if (!animator.Started)
        {
            animator.Started = true;
            if (animator.PlayOnStart && (animator.Clip.Length != 0))
            {
                animator.Playing = animator.Clip;
                animator.Time = 0.0f;
                animator.State = SpriteAnimatorState.Playing;
            }
        }

        if ((animator.State != SpriteAnimatorState.Playing) || !scene.IsEffectivelyActive(owner))
        {
            return;
        }

        ref SpriteComponent sprite = ref sprites.Edit(owner);
        if (Unsafe.IsNullRef(ref sprite))
        {
            return;
        }

        // Its atlas still loading: the clip waits rather than running unseen.
        SpriteAtlas? atlas = sprite.Atlas.Get;
        if (atlas == null)
        {
            return;
        }

        SpriteClip? clip = atlas.FindClip(animator.Playing);
        if (clip == null)
        {
            if (m_warned.Add(animator.Playing))
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Sprite animator on '{scene.GetEntityName(owner)}': its atlas has no clip '{animator.Playing}'");
            }

            animator.State = SpriteAnimatorState.Idle;
            return;
        }

        float from = animator.Time;
        float to = from + (deltaTime * Math.Max(animator.Speed, 0.0f));
        int frame = SpriteClipClock.FrameAt(clip, from, out _);
        m_passed.Clear();
        SpriteClipClock.EventsBetween(clip, from, to, m_passed);

        // The frame on screen for this tick is the one the tick began on, so the first tick shows
        // the first frame and a frame's events come with it.
        if (frame >= 0)
        {
            sprite.Frame = clip.Frames[frame];
        }

        animator.Time = to;
        _ = SpriteClipClock.FrameAt(clip, to, out bool ended);
        if (ended)
        {
            animator.State = SpriteAnimatorState.Ended;
            sprite.Frame = (clip.Frames.Count != 0) ? clip.Frames[^1] : sprite.Frame;
        }

        if (!scene.WantsEntityEvents)
        {
            return;
        }

        foreach (SpriteClipEvent passed in m_passed)
        {
            scene.PostEntityEvent(new EntityEvent(owner, SpriteEntityEvents.ClipEvent,
                [EntityEventArg.FromString(passed.Name), EntityEventArg.FromString(clip.Name)]));
        }

        if (ended)
        {
            scene.PostEntityEvent(new EntityEvent(owner, SpriteEntityEvents.Finished,
                [EntityEventArg.FromString(clip.Name)]));
        }
    }
}
