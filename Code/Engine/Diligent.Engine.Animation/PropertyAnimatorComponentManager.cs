using Diligent.Core.Logging;
using Diligent.PropertyAnimation;
using Diligent.Scenes;
using static Diligent.Core.Math;
using static Diligent.Profiling.GlobalProfiler;

namespace Diligent.Engine.Animation;

/// Ticks every property animator in the animation phase, before extraction: advance the clock
/// under the loop mode, then write each track's sampled value through its binding.
///
/// The LIVE component is re-resolved for every write rather than held: a pool swaps its last
/// component into a hole on removal, so a reference taken once would end up writing into
/// another entity's component.
///
/// SIMULATION GATED, for the same reason the skeletal manager is: a clip visibly animating in
/// an editor's edit mode is wrong. It does NOT gate an animation panel's preview, which writes
/// property values directly rather than through this tick.
public class PropertyAnimatorComponentManager
    : ResourceBindingComponentManager<PropertyAnimatorComponent>
{
    /// The entity's local transform is not a reflected COMPONENT, being baked into the scene,
    /// so a track names it with this RESERVED type name (TrackTargets.Transform).
    public const string TransformComponentName = TrackTargets.Transform;

    public override bool IsSimulationOnly => true;

    // A property animation writes a reflected property: that is what the feature IS, and the
    // seam is open question 6. Tick and BuildBindings below say so with
    // RequiresUnreferencedCode; this override cannot, since the base's OnUpdate does not, so the
    // boundary stops here and says why.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A property animator drives a property by reflection by design; see open question 6.")]
    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if ((phase != ScenePhase.PostUpdate) || (Scene == null))
        {
            return;
        }

        using (ProfileScope("PropertyAnimation.Update"))
        {
            ForEachEdit((ref PropertyAnimatorComponent component, EntityHandle owner) =>
                Tick(ref component, owner, deltaTime));
        }
    }

    protected override void OnComponentCreated(ref PropertyAnimatorComponent component,
        EntityHandle entity)
    {
        component.Bindings = [];
        component.Written = [];
    }

    /// The Beef deleted the bindings it had made; a C# target goes when nothing names it, so the
    /// hook drops the lists and the bound clip.
    protected override void OnComponentDestroyed(ref PropertyAnimatorComponent component,
        EntityHandle entity)
    {
        component.Bindings = null;
        component.Written = null;
        component.BoundClip = null;
    }

    /// Advances the clock under the loop mode, answering the evaluation time. The speed may be
    /// negative, which is what plays a clip backwards.
    private static float Advance(ref PropertyAnimatorComponent animator, float duration,
        float deltaTime)
    {
        if (duration <= 0.0f)
        {
            return 0.0f;
        }

        float direction = (animator.LoopMode == PropertyLoopMode.PingPong)
            ? animator.PingPongDirection
            : 1.0f;
        animator.Time += deltaTime * animator.Speed * direction;

        switch (animator.LoopMode)
        {
            case PropertyLoopMode.Once:
                if (animator.Time >= duration)
                {
                    animator.Time = duration;
                    animator.Playing = false;
                }
                else if (animator.Time < 0.0f)
                {
                    animator.Time = 0.0f;
                    animator.Playing = false;
                }

                break;

            case PropertyLoopMode.Loop:
                // The floor wraps a negative clock as well as an overrun one.
                animator.Time -= duration * Floor(animator.Time / duration);
                break;

            case PropertyLoopMode.PingPong:
                // Fold back into the clip, flipping at each end. BOUNDED, so an enormous delta
                // settles rather than spinning.
                for (int guard = 0;
                    ((animator.Time > duration) || (animator.Time < 0.0f)) && (guard < 64);
                    guard++)
                {
                    if (animator.Time > duration)
                    {
                        animator.Time = (2.0f * duration) - animator.Time;
                        animator.PingPongDirection = -1;
                    }
                    else if (animator.Time < 0.0f)
                    {
                        animator.Time = -animator.Time;
                        animator.PingPongDirection = 1;
                    }
                }

                break;

            default:
                break;
        }

        return animator.Time;
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Writes a property by reflection; see open question 6.")]
    private void Tick(ref PropertyAnimatorComponent animator, EntityHandle owner,
        float deltaTime)
    {
        // Frozen: no advance and no writes.
        if (!Scene!.IsEffectivelyActive(owner))
        {
            return;
        }

        PropertyAnimationClip? clip = animator.Clip.Get;
        if (clip == null)
        {
            return;
        }

        // (Re)build the bindings when the clip OBJECT changes: the first tick, an editor pick,
        // a hot reload. Automatic playback starts the new clip from the top.
        if (!ReferenceEquals(clip, animator.BoundClip))
        {
            animator.BoundClip = clip;
            BuildBindings(ref animator, clip);
            if (animator.AutoPlay)
            {
                animator.Playing = true;
                animator.Time = 0.0f;
                animator.PingPongDirection = 1;
            }
        }

        if (!animator.Playing)
        {
            return;
        }

        float evalTime = Advance(ref animator, clip.Duration, deltaTime);
        int trackCount = System.Math.Min(animator.Bindings!.Count, clip.Tracks.Count);

        for (int i = 0; i < trackCount; i++)
        {
            // A channel the track does not drive keeps the live value, so a position only track
            // does not teleport the rotation to identity; a component removed this frame is
            // skipped and its target kept, since it may come back before the clip ends.
            TrackTarget target = animator.Bindings[i];
            if (!target.IsResolved)
            {
                continue;
            }

            if ((i < animator.Written!.Count) && !animator.Written[i])
            {
                // A clip never puts back what it wrote, so what the source does around the
                // writes (a scene's settings taken off their profile) is kept as it is. The
                // Beef deleted the token it got; nothing owns it here.
                _ = target.Source?.BeginWrites(Scene, target);
                animator.Written[i] = true;
            }

            _ = TrackTargets.Apply(Scene, target, owner, clip.Tracks[i], evalTime);
        }
    }

    /// Resolves each track's target ONCE. A track whose type or path will not resolve, or whose
    /// kind does not match its property, is disabled with one warning: it would be a silent write
    /// failure every frame.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Writes a property by reflection; see open question 6.")]
    private void BuildBindings(ref PropertyAnimatorComponent animator,
        PropertyAnimationClip clip)
    {
        animator.Bindings!.Clear();
        animator.Written!.Clear();

        foreach (PropertyTrack track in clip.Tracks)
        {
            TrackTarget target = new TrackTarget();
            animator.Bindings.Add(target);
            animator.Written.Add(false);
            TrackTargets.Resolve(Scene!, track, target);
            switch (target.Status)
            {
                case TrackTargetStatus.Resolved:
                    break;

                case TrackTargetStatus.UnknownSource:
                    GlobalLogger.Log(LogLevel.Warning,
                        $"PropertyAnimation: no target source '{track.Source}' is registered, so the track is disabled");
                    break;

                case TrackTargetStatus.UnknownTarget:
                    GlobalLogger.Log(LogLevel.Warning,
                        $"PropertyAnimation: the scene has no {track.Source} '{track.Target}', so the track is disabled");
                    break;

                case TrackTargetStatus.UnknownProperty:
                    GlobalLogger.Log(LogLevel.Warning,
                        $"PropertyAnimation: the track property '{track.PropertyPath}' was not found on '{track.Target}', so it is disabled");
                    break;

                case TrackTargetStatus.KindMismatch:
                    GlobalLogger.Log(LogLevel.Warning,
                        $"PropertyAnimation: the track '{track.Target}.{track.PropertyPath}' does not match the property's type, so it is disabled");
                    break;

                default:
                    break;
            }
        }
    }
}
