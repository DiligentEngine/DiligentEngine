using System;
using System.Collections.Generic;
using Diligent.Core.Logging;
using Diligent.Scenes;

namespace Diligent.Sequencing;

/// One running instance of a sequence on a scene: its time, which entity fills each name, and a
/// runner per track that applies the track at each step and releases what it did when the play
/// ends. The editor's preview and the game's player both go through a play, so a sequence looks
/// the same in both. The sequence and the scene are BORROWED and must outlive the play. Stop a
/// play to release what it changed; letting one go releases nothing (as Abandon).
public sealed class SequencePlay
{
    /// Plays begin on any scene's thread.
    private static long s_startOrders;

    private readonly Scene m_scene;
    private readonly Sequence m_sequence;

    /// Per binding.
    private readonly List<EntityHandle> m_bound = [];

    /// In evaluation order; the runners are the play's. Letting the play go drops them without
    /// releasing them: it may be the scene going away.
    private readonly List<Running> m_runners = [];

    /// Per track: its missing binding was told this play.
    private readonly List<bool> m_warned = [];

    /// The runners keeping the play held; BORROWED (m_runners holds them).
    private readonly List<SequenceTrackRunner> m_holders = [];

    /// BORROWED.
    private ISequenceListener? m_listener;

    /// BORROWED: the play this one is nested in, or null.
    private SequencePlay? m_parent;

    private float m_time;

    /// See StartOrder.
    private ulong m_startOrder;

    /// The runners exist.
    private bool m_begun;

    /// Between Play (or Seek, Pose) and Stop.
    private bool m_running;
    private bool m_paused;
    private bool m_held;
    private bool m_finished;

    /// The next step starts before 0, so what is at 0 fires.
    private bool m_fromStart;

    public SequencePlay(Scene scene, Sequence sequence)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(sequence);

        m_scene = scene;
        m_sequence = sequence;
        for (int i = 0; i < sequence.Bindings.Count; i++)
        {
            m_bound.Add(EntityHandle.Invalid);
        }

        for (int i = 0; i < sequence.Tracks.Count; i++)
        {
            m_warned.Add(false);
        }
    }

    public SequenceFinish Finish { get; set; } = SequenceFinish.Release;

    public bool Loop { get; set; }

    /// 0 and up.
    public float Speed { get; set; } = 1.0f;

    public bool IsPlaying => m_running && !m_finished;

    public bool IsPaused => m_paused;

    /// Held at a hold marker, or by a runner keeping a hold.
    public bool IsHeld => m_held || (m_holders.Count != 0);

    public bool IsFinished => m_finished;

    public float Time => m_time;

    public float Duration => m_sequence.Duration;

    public Sequence Played => m_sequence;

    /// The play this one is nested in, or null.
    public SequencePlay? Parent => m_parent;

    /// When the play began, against every other play: of two plays claiming what plays share (the
    /// view's camera, its fade), the one begun later wins. A nested play answers its outermost
    /// play's.
    public ulong StartOrder
    {
        get
        {
            SequencePlay outer = this;
            while (outer.m_parent != null)
            {
                outer = outer.m_parent;
            }

            return outer.m_startOrder;
        }
    }

    public void SetListener(ISequenceListener? listener) => m_listener = listener;

    public void SetParent(SequencePlay? parent) => m_parent = parent;

    /// Whether this play, or one it is nested in, plays <paramref name="sequence"/>.
    public bool Plays(Sequence sequence)
    {
        for (SequencePlay? play = this; play != null; play = play.m_parent)
        {
            if (ReferenceEquals(play.m_sequence, sequence))
            {
                return true;
            }
        }

        return false;
    }

    /// The entity that fills the binding <paramref name="name"/>; unassigned when there is none.
    public EntityHandle BoundEntity(string name)
    {
        int index = m_sequence.FindBinding(name);
        return (index >= 0) ? m_bound[index] : EntityHandle.Invalid;
    }

    /// Fills the binding <paramref name="name"/> with <paramref name="entity"/>. False when the
    /// sequence has no such binding. A play running takes it at once: the tracks bound to it
    /// begin again on the new entity.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Begins tracks, which resolve their targets by reflection; see open question 6.")]
    public bool Bind(string name, EntityHandle entity)
    {
        int index = m_sequence.FindBinding(name);
        if (index < 0)
        {
            return false;
        }

        m_bound[index] = entity;
        if (!m_begun)
        {
            return true;
        }

        // The tracks bound to it begin again on the new entity; what they did to the old one
        // stays.
        for (int t = 0; t < m_sequence.Tracks.Count; t++)
        {
            SequenceTrack track = m_sequence.Tracks[t];
            if ((track == null) || (track.Binding != index))
            {
                continue;
            }

            for (int r = 0; r < m_runners.Count; r++)
            {
                if (m_runners[r].Track == t)
                {
                    _ = m_holders.Remove(m_runners[r].Runner);
                    m_runners[r].Runner.Release(false);
                    m_runners[r].Runner.Dispose();
                    m_runners.RemoveAt(r);
                    break;
                }
            }

            m_warned[t] = false;
            BeginTrack(t);
        }

        return true;
    }

    /// Starts from the beginning and applies time 0 at once.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Begins tracks, which resolve their targets by reflection; see open question 6.")]
    public void Play()
    {
        if (m_begun)
        {
            Release(false);
        }

        Begin();
        m_running = true;
        m_paused = false;
        m_held = false;
        m_holders.Clear();
        m_finished = false;
        m_time = 0.0f;
        m_fromStart = true;
        if (!PlayTo(0.0f) && (m_sequence.Duration <= 0.0f))
        {
            Finished();
        }
    }

    /// Ends the play: every runner lets go, and puts values back when the finish is Restore.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Releases tracks, which write their targets by reflection; see open question 6.")]
    public void Stop()
    {
        if (m_begun)
        {
            Release(Finish == SequenceFinish.Restore);
        }

        m_running = false;
        m_paused = false;
        m_held = false;
        m_holders.Clear();
        m_finished = false;
    }

    /// Ends the play without letting the runners touch the scene: for a scene being torn down,
    /// whose other systems may already be gone.
    public void Abandon()
    {
        ClearRunners();
        m_begun = false;
        m_running = false;
        m_paused = false;
        m_held = false;
        m_holders.Clear();
        m_finished = false;
    }

    /// Stops the playhead, and tells the runners (a sound's voice pauses with it).
    public void Pause()
    {
        if (m_paused)
        {
            return;
        }

        m_paused = true;
        foreach (Running running in m_runners)
        {
            running.Runner.SetPaused(true);
        }
    }

    /// Continues after a pause, or from a hold (a marker's, or one a runner keeps).
    public void Resume()
    {
        m_held = false;
        m_holders.Clear();
        if (!m_paused)
        {
            return;
        }

        m_paused = false;
        foreach (Running running in m_runners)
        {
            running.Runner.SetPaused(false);
        }
    }

    /// Moves the playhead to <paramref name="time"/> without playing what lies between; a hold it
    /// was at is let go. Starts the play first when it is not running.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Begins and evaluates tracks, which reflect over their targets; see open question 6.")]
    public void Seek(float time) => Jump(time, false);

    /// The editor's preview: applies <paramref name="time"/> with no events and no sounds.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Begins and evaluates tracks, which reflect over their targets; see open question 6.")]
    public void Pose(float time) => Jump(time, true);

    /// Advances by <paramref name="deltaTime"/> seconds (times speed): stops at a hold, wraps or
    /// ends at the end. A hold a runner keeps ends by itself, when the runner lets go.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Evaluates tracks, which reflect over their targets; see open question 6.")]
    public void Advance(float deltaTime)
    {
        if (!m_running || m_finished || m_paused || m_held || !HoldersLetGo())
        {
            return;
        }

        float duration = m_sequence.Duration;
        float target = m_time + System.Math.Max(0.0f, deltaTime * Speed);

        // A step longer than the sequence wraps at most a few times; what it would skip beyond
        // that is not played.
        for (int wraps = 0; ; wraps++)
        {
            if (PlayTo(System.Math.Min(target, duration)))
            {
                return; // held
            }

            if (target < duration)
            {
                return;
            }

            if (!Loop || (duration <= 0.0f))
            {
                Finished();
                return;
            }

            target -= duration;
            if (wraps >= 3)
            {
                while (target >= duration)
                {
                    target -= duration;
                }
            }

            m_time = 0.0f;
            m_fromStart = true;
        }
    }

    /// Applies <paramref name="step"/> as given, holds and the end left to whoever steps it: a
    /// nested sequence follows its parent's playhead this way. Begins the runners first when
    /// needed.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Begins and evaluates tracks, which reflect over their targets; see open question 6.")]
    public void EvaluateStep(SequenceStep step)
    {
        if (!m_begun)
        {
            Begin();
        }

        m_running = true;
        m_time = step.Time;
        Evaluate(step);
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Begins and evaluates tracks, which reflect over their targets; see open question 6.")]
    private void Jump(float time, bool preview)
    {
        if (!m_begun)
        {
            Begin();
        }

        m_running = true;
        m_held = false;
        m_holders.Clear();
        m_finished = false;
        m_fromStart = false;
        m_time = System.Math.Clamp(time, 0.0f, m_sequence.Duration);
        Evaluate(new SequenceStep
        {
            Time = m_time,
            PreviousTime = m_time,
            Jumped = true,
            Preview = preview,
        });
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Begins tracks, which resolve their targets by reflection; see open question 6.")]
    private void Begin()
    {
        m_startOrder = (ulong)System.Threading.Interlocked.Increment(ref s_startOrders);
        ClearRunners();
        for (int t = 0; t < m_warned.Count; t++)
        {
            m_warned[t] = false;
        }

        for (int t = 0; t < m_sequence.Tracks.Count; t++)
        {
            BeginTrack(t);
        }

        m_begun = true;
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Begins a track, which resolves its target by reflection; see open question 6.")]
    private void BeginTrack(int index)
    {
        SequenceTrack track = m_sequence.Tracks[index];
        if ((track == null) || track.Muted)
        {
            return;
        }

        EntityHandle entity = EntityHandle.Invalid;
        bool bound = (track.Binding >= 0) && (track.Binding < m_bound.Count);
        if (bound)
        {
            entity = m_bound[track.Binding];
        }

        if (track.NeedsBinding && !m_scene.IsValid(entity))
        {
            if (!m_warned[index])
            {
                m_warned[index] = true;
                string bindingName = bound
                    ? m_sequence.Bindings[track.Binding].Name
                    : "(none)";
                GlobalLogger.Log(LogLevel.Warning,
                    $"Sequence: track '{track.Name}' has no entity for '{bindingName}', skipped");
            }

            return;
        }

        SequenceTrackRunner? runner = track.Begin(new SequenceTrackContext
        {
            Scene = m_scene,
            Entity = entity,
            Listener = m_listener,
            Play = this,
        });
        if (runner == null)
        {
            return;
        }

        // Kept in evaluation order: by the kind's order, then by the track's place.
        int at = 0;
        while (at < m_runners.Count)
        {
            SequenceTrack other = m_sequence.Tracks[m_runners[at].Track];
            if ((other.Order > track.Order)
                || ((other.Order == track.Order) && (m_runners[at].Track > index)))
            {
                break;
            }

            at++;
        }

        m_runners.Insert(at, new Running(index, runner));
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Releases tracks, which write their targets by reflection; see open question 6.")]
    private void Release(bool restore)
    {
        // Last first, so a value two tracks changed is restored to what was there before both.
        for (int r = m_runners.Count - 1; r >= 0; r--)
        {
            m_runners[r].Runner.Release(restore);
        }

        ClearRunners();
        m_begun = false;
    }

    /// Where the Beef deleted each runner: disposed, so one holding something outside the scene
    /// gives it back, and WITHOUT releasing, because this is also the teardown path (Abandon),
    /// where the scene's other systems may already be gone.
    private void ClearRunners()
    {
        m_holders.Clear();
        foreach (Running running in m_runners)
        {
            running.Runner.Dispose();
        }

        m_runners.Clear();
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Evaluates tracks, which write their targets by reflection; see open question 6.")]
    private void Evaluate(SequenceStep step)
    {
        foreach (Running running in m_runners)
        {
            running.Runner.Evaluate(step);
        }
    }

    /// Plays from the playhead to <paramref name="to"/>, stopping at the first hold on the way (a
    /// marker, or a runner whose hold still stands there). True when it stopped at one. Step by
    /// step: each step ends at the first hold on the way; a runner's hold that no longer stands
    /// when it is reached (the line was read already) is passed, and the play goes on from there.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Evaluates tracks, which write their targets by reflection; see open question 6.")]
    private bool PlayTo(float to)
    {
        List<SequenceTrackRunner> holding = [];
        while (true)
        {
            float previous = m_fromStart ? -1.0f : m_time;
            float stop = to;
            SequenceMarker? hold = null;
            foreach (SequenceMarker marker in m_sequence.Markers)
            {
                if (marker.Hold && (marker.Time > previous) && (marker.Time <= stop)
                    && ((hold == null) || (marker.Time < hold.Time)))
                {
                    hold = marker;
                    stop = marker.Time;
                }
            }

            holding.Clear();
            foreach (Running running in m_runners)
            {
                float at = running.Runner.HoldTime(previous, to);
                if ((at <= previous) || (at > stop))
                {
                    continue;
                }

                if (at < stop)
                {
                    stop = at;
                    hold = null;
                    holding.Clear();
                }

                holding.Add(running.Runner);
            }

            m_time = stop;
            m_fromStart = false;
            Evaluate(new SequenceStep
            {
                Time = stop,
                PreviousTime = previous,
            });

            foreach (SequenceTrackRunner runner in holding)
            {
                if (runner.IsHolding)
                {
                    m_holders.Add(runner);
                }
            }

            if (hold != null)
            {
                m_held = true;

                // Only a marker's hold is told: a runner shows its own.
                m_listener?.OnSequenceHeld(hold.Name);
            }

            if (m_held || (m_holders.Count != 0))
            {
                return true;
            }

            if (stop >= to)
            {
                return false;
            }
        }
    }

    /// Lets go of the runners' holds whose runners no longer keep them; true when none is left.
    private bool HoldersLetGo()
    {
        for (int h = m_holders.Count - 1; h >= 0; h--)
        {
            if (!m_holders[h].IsHolding)
            {
                m_holders.RemoveAt(h);
            }
        }

        return m_holders.Count == 0;
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Releases tracks, which write their targets by reflection; see open question 6.")]
    private void Finished()
    {
        m_finished = true;
        m_listener?.OnSequenceFinished();
        switch (Finish)
        {
            case SequenceFinish.Release:
                Release(false);
                break;

            case SequenceFinish.Restore:
                Release(true);
                break;

            case SequenceFinish.Hold:
            default:
                break;
        }
    }

    private readonly record struct Running(int Track, SequenceTrackRunner Runner);
}
