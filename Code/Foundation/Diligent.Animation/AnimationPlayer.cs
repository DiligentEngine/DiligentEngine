using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Animation;

/// Single clip playback for ONE skeleton instance: the clock, the looping, the events, and the
/// skinning matrices it all turns into.
///
/// Its PoseOverlay lays one-shots and crossfades over the clip's pose, before the pose modifiers.
///
/// The skeleton and the clip are BORROWED. A skeleton is shared by every instance wearing it, and
/// a clip by every instance playing it.
public sealed class AnimationPlayer
{
    private readonly Skeleton m_skeleton;
    private readonly List<BoneTransform> m_localPoses = [];

    /// The sampled pose after the modifiers. The sampled pose itself is never modified, so a
    /// modifier never compounds on its own last result.
    private readonly List<BoneTransform> m_finalPoses = [];

    /// ARRAYS, not lists: a consumer that holds the matrices past the call needs
    /// `ReadOnlyMemory` (a scene's skinning palette is two of them, which is what drawing
    /// borrows), and a List cannot produce one without copying. The length is the skeleton's
    /// bone count and never changes, so an array is the honest shape anyway.
    private readonly Float4x4[] m_skinningMatrices;

    /// Last frame's, which is what a motion vector is the difference of.
    private readonly Float4x4[] m_prevSkinningMatrices;

    /// BORROWED.
    private AnimationClip? m_currentClip;

    private float m_currentTime;
    private float m_prevTime;
    private PlaybackState m_state = PlaybackState.Stopped;

    /// The matrices are recomputed LAZILY, since a scrub and a set of a bone both move the pose
    /// and only the frame that draws it needs the answer.
    private bool m_matricesDirty = true;

    /// The palette came from m_finalPoses (an overlay or modifiers).
    private bool m_usingFinal;

    /// Since the last ConsumeOneShotEnded.
    private bool m_oneShotEnded;

    /// Since the last ConsumeRootMotion.
    private RootMotionDelta m_rootMotion;

    /// The Beef OWNED this and deleted the previous one on a set; a C# delegate is the
    /// collector's. Still REPLACED rather than added to: one player drives one thing.
    private AnimationEventHandler? m_eventHandler;

    public AnimationPlayer(Skeleton skeleton)
    {
        ArgumentNullException.ThrowIfNull(skeleton);

        m_skeleton = skeleton;

        int boneCount = skeleton.BoneCount;
        m_skinningMatrices = new Float4x4[boneCount];
        m_prevSkinningMatrices = new Float4x4[boneCount];
        for (int i = 0; i < boneCount; i++)
        {
            m_localPoses.Add(default);
            m_finalPoses.Add(default);
            m_skinningMatrices[i] = Float4x4.Identity();
            m_prevSkinningMatrices[i] = Float4x4.Identity();
        }

        ResetToBind();
    }

    /// The playback rate. Negative runs the clip backwards.
    public float Speed { get; set; } = 1.0f;

    public Skeleton GetSkeleton => m_skeleton;

    public AnimationClip? CurrentClip => m_currentClip;

    public PlaybackState State => m_state;

    public float CurrentTime => m_currentTime;

    /// What plays over the clip: one-shots and crossfades.
    public PoseOverlay Overlay { get; } = new PoseOverlay();

    /// The modifiers run between the sample and the palette (inverse kinematics), BORROWED.
    public PoseModifierStack Modifiers { get; } = new PoseModifierStack();

    /// The matrices as last evaluated, without evaluating again: what drawing reads, so a reader
    /// never steps the modifiers (foot IK's ground probes) or races another reader.
    public Span<Float4x4> EvaluatedSkinningMatrices => m_skinningMatrices;

    /// The same matrices as MEMORY, for a consumer that holds them past the call: a scene's
    /// skinning palette (SkinningPalette.Current), which drawing borrows for the frame. The Beef
    /// handed out the list's pointer for this.
    public ReadOnlyMemory<Float4x4> EvaluatedSkinningMemory => m_skinningMatrices;

    /// Last frame's, as memory (SkinningPalette.Previous).
    public ReadOnlyMemory<Float4x4> PrevSkinningMemory => m_prevSkinningMatrices;

    /// Scrubbing marks the matrices dirty rather than recomputing them, so a drag through a
    /// timeline costs one evaluation at the end and not one per mouse move.
    public void SetCurrentTime(float time)
    {
        if (m_currentTime != time)
        {
            m_currentTime = time;
            m_matricesDirty = true;
        }
    }

    /// Plays a clip, which is BORROWED. Restarting puts the clock back to the beginning.
    public void Play(AnimationClip? clip, bool restart = true)
    {
        m_currentClip = clip;
        if (restart)
        {
            m_currentTime = 0.0f;
            m_prevTime = 0.0f;
        }

        m_state = PlaybackState.Playing;
        m_matricesDirty = true;
    }

    /// Plays clip (BORROWED), easing from the pose shown now into it over seconds instead of
    /// snapping (0: Play).
    public void CrossFadeTo(AnimationClip clip, float seconds)
    {
        if ((seconds > 0.0f) && (m_currentClip != null))
        {
            Overlay.FadeFrom(GetFinalPoses(), seconds);
        }

        Play(clip);
    }

    /// Whether a one-shot ended since the last call. Reading it resets it.
    public bool ConsumeOneShotEnded()
    {
        bool ended = m_oneShotEnded;
        m_oneShotEnded = false;
        return ended;
    }

    public void Stop()
    {
        m_state = PlaybackState.Stopped;
        m_currentTime = 0.0f;
        m_prevTime = 0.0f;
        m_currentClip = null;
        ResetToBind();
    }

    public void Pause()
    {
        if (m_state == PlaybackState.Playing)
        {
            m_state = PlaybackState.Paused;
        }
    }

    public void Resume()
    {
        if (m_state == PlaybackState.Paused)
        {
            m_state = PlaybackState.Playing;
        }
    }

    /// Replaces whatever was there: one player drives one thing.
    public void SetEventHandler(AnimationEventHandler? handler) => m_eventHandler = handler;

    /// Puts every local pose back to the skeleton's bind pose.
    public void ResetToBind()
    {
        Span<BoneTransform> local = CollectionsMarshal.AsSpan(m_localPoses);
        for (int i = 0; (i < m_skeleton.BoneCount) && (i < local.Length); i++)
        {
            Bone? bone = m_skeleton.GetBone(i);
            local[i] = (bone != null) ? bone.LocalBindPose : new BoneTransform();
        }

        m_matricesDirty = true;
    }

    /// Advances the clock, fires whatever was crossed, then wraps or stops.
    public void Update(float deltaTime)
    {
        bool playing = (m_state == PlaybackState.Playing) && (m_currentClip != null);
        bool overlaid = Overlay.Active;
        if (!playing && !overlaid)
        {
            return;
        }

        // This frame's matrices become last frame's BEFORE the clock moves, which is what makes a
        // motion vector the difference between two drawn frames.
        for (int i = 0; i < m_skinningMatrices.Length; i++)
        {
            m_prevSkinningMatrices[i] = m_skinningMatrices[i];
        }

        if (overlaid)
        {
            m_oneShotEnded = Overlay.Update(deltaTime, m_eventHandler) || m_oneShotEnded;
            m_matricesDirty = true;
        }

        if (!playing)
        {
            return;
        }

        AnimationClip clip = m_currentClip!;
        float prevTime = m_prevTime;
        float startTime = m_currentTime;
        m_currentTime += deltaTime * Speed;

        // Root motion over the step, from the unwrapped times: a wrap is split at the end.
        m_rootMotion = RootMotion.Compose(m_rootMotion,
            RootMotion.ClipRootMotion(clip, startTime, m_currentTime, clip.IsLooping));

        // The events fire BEFORE the wrap, so a crossing of the end is still visible as one.
        if ((m_eventHandler != null) && (clip.Events.Count != 0))
        {
            clip.FireEvents(prevTime, m_currentTime, m_eventHandler);
        }

        if (clip.IsLooping)
        {
            if (clip.Duration > 0.0f)
            {
                while (m_currentTime >= clip.Duration)
                {
                    m_currentTime -= clip.Duration;
                }

                while (m_currentTime < 0.0f)
                {
                    m_currentTime += clip.Duration;
                }
            }
        }
        else if (m_currentTime >= clip.Duration)
        {
            m_currentTime = clip.Duration;
            m_state = PlaybackState.Stopped;
        }
        else if (m_currentTime < 0.0f)
        {
            m_currentTime = 0.0f;
            m_state = PlaybackState.Stopped;
        }

        m_prevTime = m_currentTime;
        m_matricesDirty = true;
    }

    /// Samples the clip when its time moved, lays the overlay over a copy of it, runs the pose
    /// modifiers over that, and computes the skinning matrices. With modifiers or an overlay it
    /// runs every call: their targets and blends move whether or not the clip does. The sampled
    /// pose stays as sampled (GetLocalPoses); the shown one is GetFinalPoses.
    public void Evaluate()
    {
        bool modifying = !Modifiers.IsEmpty;
        bool overlaid = Overlay.Active;
        if (!m_matricesDirty && !modifying && !overlaid)
        {
            return;
        }

        Span<BoneTransform> local = CollectionsMarshal.AsSpan(m_localPoses);
        if (m_matricesDirty && (m_currentClip != null))
        {
            AnimationSampler.SampleClip(m_currentClip, m_skeleton, m_currentTime, local);
        }

        Span<Float4x4> matrices = m_skinningMatrices;
        m_usingFinal = modifying || overlaid;
        if (m_usingFinal)
        {
            Span<BoneTransform> final = CollectionsMarshal.AsSpan(m_finalPoses);
            local.CopyTo(final);

            // One-shots and crossfades, before the modifiers.
            Overlay.Apply(m_skeleton, final);
            Modifiers.Apply(m_skeleton, final);
            m_skeleton.ComputeSkinningMatrices(final, matrices);
        }
        else
        {
            m_skeleton.ComputeSkinningMatrices(local, matrices);
        }

        m_matricesDirty = false;
    }

    /// The root motion the clip carried since the last call, composed over every Update between:
    /// zero when the clip extracts none. Reading it resets it.
    public RootMotionDelta ConsumeRootMotion()
    {
        RootMotionDelta delta = m_rootMotion;
        m_rootMotion = default;
        return delta;
    }

    /// The pose the palette was last built from: the sampled pose with the overlay laid over it
    /// and changed by the modifiers, or the sampled pose itself when there are neither.
    public Span<BoneTransform> GetFinalPoses() =>
        m_usingFinal
            ? CollectionsMarshal.AsSpan(m_finalPoses)
            : CollectionsMarshal.AsSpan(m_localPoses);

    /// The matrices to upload, evaluated first if anything moved.
    public Span<Float4x4> GetSkinningMatrices()
    {
        Evaluate();
        return m_skinningMatrices;
    }

    public Span<Float4x4> GetPrevSkinningMatrices() => m_prevSkinningMatrices;

    /// Pushes matrices computed elsewhere, which is how a graph drives a player's output without
    /// the player sampling anything itself.
    public void OverrideSkinningMatrices(ReadOnlySpan<Float4x4> current,
        ReadOnlySpan<Float4x4> prev)
    {
        int currentCount = int.Min(current.Length, m_skinningMatrices.Length);
        for (int i = 0; i < currentCount; i++)
        {
            m_skinningMatrices[i] = current[i];
        }

        int prevCount = int.Min(prev.Length, m_prevSkinningMatrices.Length);
        for (int i = 0; i < prevCount; i++)
        {
            m_prevSkinningMatrices[i] = prev[i];
        }

        m_matricesDirty = false;
    }

    public Span<BoneTransform> GetLocalPoses() => CollectionsMarshal.AsSpan(m_localPoses);

    public AnimationPose GetPose() => new AnimationPose(GetLocalPoses());

    /// Sets one bone directly, which is what procedural animation writes through.
    public void SetBonePose(int boneIndex, BoneTransform pose)
    {
        if ((boneIndex >= 0) && (boneIndex < m_localPoses.Count))
        {
            m_localPoses[boneIndex] = pose;
            m_matricesDirty = true;
        }
    }

    /// Blends another clip ON TOP of the poses already there, which is how a one shot is layered
    /// over whatever is playing.
    public void BlendAnimation(AnimationClip? clip, float time, float weight)
    {
        if ((clip == null) || (weight <= 0.0f))
        {
            return;
        }

        BoneTransform[] blend = new BoneTransform[m_skeleton.BoneCount];
        AnimationSampler.SampleClip(clip, m_skeleton, time, blend);

        int count = int.Min(m_localPoses.Count, blend.Length);
        for (int i = 0; i < count; i++)
        {
            m_localPoses[i] = BoneTransform.Lerp(m_localPoses[i], blend[i], weight);
        }

        m_matricesDirty = true;
    }
}
