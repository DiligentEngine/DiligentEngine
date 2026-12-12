using System;
using System.Runtime.CompilerServices;
using Diligent.Animation;
using Diligent.Engine.Animation;
using Diligent.Models.Resource;
using Diligent.Scenes;

using static Diligent.Core.Math;

namespace Diligent.Editor.ModelPreview;

// The animation bar's state, kept apart from the window (the import window's model preview).
// ModelInstances.Instantiate puts a skeletal animation component on the root of the model it places,
// and ClipPlayback drives that component: which of the model's clips plays, play and pause, stop
// (rewind and pause), stepping a frame while paused, scrubbing to a time, looping and speed. The
// component's manager builds the player on its first tick and starts the clip it was handed, so
// selecting a clip takes effect on the next scene update; the other controls act on the player at
// once.
//
// THE BEEF HELD THE COMPONENT AS A POINTER (`SkeletalAnimationComponent*`), null when the entity has
// none. A C# component manager hands out a `ref` and a null ref for an absent one, so each body that
// touches the animator takes the ref and asks `Unsafe.IsNullRef`; `HasAnimator` is that question
// where the Beef compared the pointer with null.

public sealed class ClipPlayback
{
    /// The frame rate Step moves by: the rate the importer samples clips at.
    public const float StepFps = 30.0f;

    /// BORROWED: the scene and the model outlive this.
    private readonly Scene m_scene;
    private readonly EntityHandle m_root;
    private readonly ModelResource m_model;

    private int m_selected = -1;
    private bool m_looping = true;

    /// Drives the animator on `root` (the entity Instantiate made), playing the clips of `model`.
    /// When there is no animator (the model has no clips, or the scene has no animation managers)
    /// there is nothing to drive, and HasClips is false.
    public ClipPlayback(Scene scene, EntityHandle root, ModelResource model)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(model);
        m_scene = scene;
        m_root = root;
        m_model = model;
        ref SkeletalAnimationComponent animator = ref Animator();
        if (!Unsafe.IsNullRef(ref animator))
        {
            AnimationClip? playing = animator.Clip.Get;
            for (int i = 0; i < m_model.Animations.Count; i++)
            {
                if ((playing != null) && ReferenceEquals(m_model.Animations[i].Get, playing))
                {
                    m_selected = i;
                }
            }
        }

        // The preview loops clips whatever the file says.
        AnimationClip? clip = Clip(m_selected);
        if (clip != null)
        {
            clip.IsLooping = m_looping;
        }
    }

    public bool HasClips => HasAnimator && (m_model.Animations.Count > 0);

    public int ClipCount => m_model.Animations.Count;

    public int Selected => m_selected;

    public bool Playing
    {
        get
        {
            AnimationPlayer? player = Player;
            return (player != null) && (player.State == PlaybackState.Playing);
        }
    }

    public float Time => Player?.CurrentTime ?? 0.0f;

    public float Duration
    {
        get
        {
            AnimationPlayer? player = Player;
            AnimationClip? clip = player?.CurrentClip ?? Clip(m_selected);
            return clip?.Duration ?? 0.0f;
        }
    }

    public bool Looping => m_looping;

    public float Speed
    {
        get
        {
            ref SkeletalAnimationComponent animator = ref Animator();
            return Unsafe.IsNullRef(ref animator) ? 1.0f : animator.Speed;
        }
    }

    /// The player, or null until the animator's manager builds it on its first tick.
    public AnimationPlayer? Player
    {
        get
        {
            ref SkeletalAnimationComponent animator = ref Animator();
            return Unsafe.IsNullRef(ref animator) ? null : animator.Player;
        }
    }

    private bool HasAnimator
    {
        get
        {
            ref SkeletalAnimationComponent animator = ref Animator();
            return !Unsafe.IsNullRef(ref animator);
        }
    }

    /// The clip's name as the cook made it, without the model prefix ("model.").
    public string ClipName(int index)
    {
        AnimationClip? clip = Clip(index);
        if (clip == null)
        {
            return string.Empty;
        }

        string name = clip.Name;
        int dot = name.IndexOf('.', StringComparison.Ordinal);
        return (dot >= 0) ? name[(dot + 1)..] : name;
    }

    /// Plays clip `index` from its start, beginning on the next scene update.
    public void Select(int index)
    {
        ref SkeletalAnimationComponent animator = ref Animator();
        AnimationClip? clip = Clip(index);
        if (Unsafe.IsNullRef(ref animator) || (clip == null))
        {
            return;
        }

        m_selected = index;
        clip.IsLooping = m_looping;
        animator.Clip.SetDirect(clip);
        animator.AutoPlay = true;
        animator.StartTime = 0.0f;
    }

    /// Plays from the current time, or pauses. A clip that does not loop and has reached its end
    /// starts again from the beginning.
    public void SetPlaying(bool playing)
    {
        AnimationPlayer? player = Player;
        if (player == null)
        {
            return;
        }

        if (!playing)
        {
            player.Pause();
            return;
        }

        if (player.State == PlaybackState.Paused)
        {
            player.Resume();
        }
        else if ((player.State == PlaybackState.Stopped) && (player.CurrentClip != null))
        {
            // Restart at the end.
            player.Play(player.CurrentClip, Time >= Duration);
        }
    }

    /// Rewinds to the clip's start and pauses.
    public void Stop()
    {
        AnimationPlayer? player = Player;
        if (player == null)
        {
            return;
        }

        player.Pause();
        player.SetCurrentTime(0.0f);
    }

    /// Moves `frames` frames forward (backward when negative) and pauses there.
    public void Step(int frames)
    {
        if (Player == null)
        {
            return;
        }

        SetPlaying(false);
        Scrub(Time + (frames / StepFps));
    }

    /// Jumps to `seconds` into the clip, clamped to its length. If the clip was playing it continues
    /// from there.
    public void Scrub(float seconds) =>
        Player?.SetCurrentTime(Clamp(seconds, 0.0f, Duration));

    /// Whether the clip starts over at its end, rather than stopping there. This changes the
    /// preview's copy of the clip; the file is untouched.
    public void SetLooping(bool looping)
    {
        m_looping = looping;
        AnimationClip? clip = Clip(m_selected);
        if (clip != null)
        {
            clip.IsLooping = looping;
        }
    }

    public void SetSpeed(float speed)
    {
        ref SkeletalAnimationComponent animator = ref Animator();
        if (!Unsafe.IsNullRef(ref animator))
        {
            animator.Speed = speed;
        }
    }

    private ref SkeletalAnimationComponent Animator()
    {
        SkeletalAnimationComponentManager? animators =
            m_scene.GetSystem<SkeletalAnimationComponentManager>();
        if ((animators == null) || !m_scene.IsValid(m_root))
        {
            return ref Unsafe.NullRef<SkeletalAnimationComponent>();
        }

        return ref animators.Edit(m_root);
    }

    private AnimationClip? Clip(int index) =>
        ((index >= 0) && (index < m_model.Animations.Count)) ? m_model.Animations[index].Get : null;
}
