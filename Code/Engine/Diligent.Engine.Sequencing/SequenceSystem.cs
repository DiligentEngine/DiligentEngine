using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Messaging;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Sequencing.Resource;

namespace Diligent.Engine.Sequencing;

/// A scene's player of sequences: it holds every play running in its scene and steps them each
/// frame, in the order they started, right after the behaviors. What a play reports goes to its
/// owner as entity events, or, with no owner, out on the run's bus as a SequenceNotice (every scene
/// in the run hears that bus, so the notice names its play). An event track bound to an actor posts
/// to that actor.
public sealed class SequenceSystem : SceneSystem, IDisposable
{
    /// After the behaviors (BehaviorSystem's -110) and the sequence components (-100), so a play a
    /// game or a component starts or resumes this frame steps this frame, and before what reads
    /// what plays write.
    public const int SequenceUpdateOrder = -99;

    /// In the order they started.
    private readonly List<Running> m_plays = [];

    /// BORROWED, from the last resolve; null until then.
    private ResourceManager? m_resources;

    private uint m_nextId = 1;

    public override int UpdateOrder => SequenceUpdateOrder;

    public override bool IsSimulationOnly => true;

    /// The manager plays by asset id load through.
    public ResourceManager? Resources => m_resources;

    public int PlayCount => m_plays.Count;

    /// How a play ends, by name: "release" (the default), "hold", "restore".
    public static Diligent.Sequencing.SequenceFinish ParseFinish(string name) => name switch
    {
        "hold" => Diligent.Sequencing.SequenceFinish.Hold,
        "restore" => Diligent.Sequencing.SequenceFinish.Restore,
        _ => Diligent.Sequencing.SequenceFinish.Release,
    };

    public override void ResolveResources(ResourceManager manager) => m_resources = manager;

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Matches the base, which walks a settings block's fields; this override walks none.")]
    public override void CollectResourceIds(HashSet<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(outIds);

        // What plays stays loaded while the scene is.
        foreach (Running running in m_plays)
        {
            if (running.Sequence != Guid.Empty)
            {
                _ = outIds.Add(running.Sequence);
            }
        }
    }

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A sequence drives its targets by reflection by design; see open question 6.")]
    public override void OnSceneStopped() => StopAll();

    /// Starts a play of the asset `sequence`, loaded through the manager the scene was resolved
    /// with. 0 when there is no manager or no such sequence. For a sequence with no parts to fill:
    /// one with parts is made, bound, then started (Make).
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A sequence drives its targets by reflection by design; see open question 6.")]
    public uint Play(Guid sequence,
        Diligent.Sequencing.SequenceFinish finish = Diligent.Sequencing.SequenceFinish.Release,
        EntityHandle owner = default)
    {
        uint id = Make(sequence, finish, owner);
        if (id != 0)
        {
            _ = Start(id);
        }

        return id;
    }

    /// A play of the asset `sequence` made and not started: its parts are filled (Find(id).Bind)
    /// before Start begins it at time 0, so time 0 is applied on them. It waits, stepping nothing,
    /// until Start or Stop. Its id, or 0 when there is no manager or no such sequence.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A sequence drives its targets by reflection by design; see open question 6.")]
    public uint Make(Guid sequence,
        Diligent.Sequencing.SequenceFinish finish = Diligent.Sequencing.SequenceFinish.Release,
        EntityHandle owner = default)
    {
        if ((m_resources == null) || (sequence == Guid.Empty))
        {
            return 0;
        }

        Proxy<SequenceResource> proxy = m_resources.Bind<SequenceResource>(sequence);
        SequenceResource? resource = proxy.Get;
        if (resource == null)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Sequence: no sequence asset with id {sequence}");
            return 0;
        }

        return Add(resource, sequence, proxy.Handle, finish, owner);
    }

    /// Starts the play numbered `id` at time 0 (again from the start when it has begun). False once
    /// it has ended.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A sequence drives its targets by reflection by design; see open question 6.")]
    public bool Start(uint id)
    {
        Diligent.Sequencing.SequencePlay? play = Find(id);
        if (play == null)
        {
            return false;
        }

        play.Play();
        return true;
    }

    /// Starts a play of `resource` (BORROWED: it must outlive the play), named `id` in notices.
    /// `owner`, when assigned, is told what the play reports as entity events; otherwise it goes on
    /// the run's bus. `hold`, when given, keeps the sequence loaded while it plays. `prepare`, when
    /// given, sets the play up (its cast, its speed) before it starts, so time 0 is applied on what
    /// it fills. The play is at time 0 when this returns. Its id, or 0 when there is no sequence.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A sequence drives its targets by reflection by design; see open question 6.")]
    public uint Play(SequenceResource resource, Guid id,
        Diligent.Sequencing.SequenceFinish finish = Diligent.Sequencing.SequenceFinish.Release,
        EntityHandle owner = default, ResourceHandle? hold = null,
        Action<Diligent.Sequencing.SequencePlay>? prepare = null)
    {
        uint playId = Add(resource, id, hold, finish, owner);
        if (playId == 0)
        {
            return 0;
        }

        prepare?.Invoke(Find(playId)!);
        _ = Start(playId);
        return playId;
    }

    /// The play numbered `id`, or null once it has ended.
    public Diligent.Sequencing.SequencePlay? Find(uint id)
    {
        foreach (Running running in m_plays)
        {
            if (running.Id == id)
            {
                return running.Play;
            }
        }

        return null;
    }

    /// Ends the play numbered `id` (its finish decides what it puts back).
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A sequence drives its targets by reflection by design; see open question 6.")]
    public void Stop(uint id)
    {
        for (int i = 0; i < m_plays.Count; i++)
        {
            if (m_plays[i].Id == id)
            {
                Running running = m_plays[i];
                m_plays.RemoveAt(i);
                running.Play.Stop();
                running.Release();
                return;
            }
        }
    }

    /// Ends every play (a skip, a level unloading).
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A sequence drives its targets by reflection by design; see open question 6.")]
    public void StopAll()
    {
        // Last first, so values two plays changed go back to what was there before both.
        for (int i = m_plays.Count - 1; i >= 0; i--)
        {
            m_plays[i].Play.Stop();
            m_plays[i].Release();
        }

        m_plays.Clear();
    }

    /// The scene is going away: nothing is put back or let go of in it.
    ///
    /// The Beef did this in the system's destructor; the scene disposes its systems at its own
    /// teardown, which is where that work belongs here.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A sequence drives its targets by reflection by design; see open question 6.")]
    public void Dispose()
    {
        foreach (Running running in m_plays)
        {
            running.Play.Abandon();
            running.Release();
        }

        m_plays.Clear();
    }

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A sequence drives its targets by reflection by design; see open question 6.")]
    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if ((phase != ScenePhase.Update) || (m_plays.Count == 0))
        {
            return;
        }

        // Reports are queued (entity events and the bus both deliver later), so no play starts or
        // ends during this loop; one finished here leaves the list after it.
        foreach (Running running in m_plays)
        {
            running.Play.Advance(deltaTime);
        }

        for (int i = m_plays.Count - 1; i >= 0; i--)
        {
            Diligent.Sequencing.SequencePlay play = m_plays[i].Play;
            if (play.IsFinished && (play.Finish != Diligent.Sequencing.SequenceFinish.Hold))
            {
                // Already let go when it finished.
                m_plays[i].Release();
                m_plays.RemoveAt(i);
            }
        }
    }

    /// A play of `resource` added, not started.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A sequence drives its targets by reflection by design; see open question 6.")]
    private uint Add(SequenceResource resource, Guid id, ResourceHandle? handle,
        Diligent.Sequencing.SequenceFinish finish, EntityHandle owner)
    {
        if ((Scene == null) || (resource == null))
        {
            return 0;
        }

        Running running = new Running
        {
            Id = m_nextId++,
            Sequence = id,
        };
        if (handle != null)
        {
            running.Hold = new ResourceHold(handle);
        }

        running.Reporter = new Reporter(Scene, running.Id, id, owner);
        running.Play = new Diligent.Sequencing.SequencePlay(Scene, resource.Sequence)
        {
            Finish = finish,
        };
        running.Play.SetListener(running.Reporter);
        m_plays.Add(running);
        return running.Id;
    }

    /// One play: its sequence held loaded while it runs, what it reports to, and the play.
    private sealed class Running
    {
        /// Keeps the sequence loaded while it plays; null for a sequence made in code.
        public ResourceHold? Hold;

        public uint Id;

        public Guid Sequence;

        public Reporter Reporter = null!;

        public Diligent.Sequencing.SequencePlay Play = null!;

        /// The Beef freed the hold in the Running's destructor, after the play reading the sequence
        /// was gone; here the caller that drops the play releases it.
        public void Release()
        {
            Hold?.Dispose();
            Hold = null;
        }
    }

    /// Tells whoever started a play what it reports: its owner as entity events, or the run's bus
    /// as notices. An event track bound to an actor posts to that actor.
    private sealed class Reporter : Diligent.Sequencing.ISequenceListener
    {
        /// BORROWED.
        private readonly Scene m_scene;
        private readonly uint m_play;
        private readonly Guid m_sequence;
        private readonly EntityHandle m_owner;

        public Reporter(Scene scene, uint play, Guid sequence, EntityHandle owner)
        {
            m_scene = scene;
            m_play = play;
            m_sequence = sequence;
            m_owner = owner;
        }

        public void OnSequenceEvent(EntityHandle target, string name, string value)
        {
            if (m_scene.IsValid(target))
            {
                Post(target, SequenceEvents.Event, name, value);
                return;
            }

            Report(SequenceEvents.Event, SequenceEvents.EventBus, name, value);
        }

        public void OnSequenceHeld(string marker) =>
            Report(SequenceEvents.Held, SequenceEvents.HeldBus, marker, string.Empty);

        public void OnSequenceFinished() =>
            Report(SequenceEvents.Finished, SequenceEvents.FinishedBus, string.Empty,
                string.Empty);

        private void Report(string entityEvent, string busEvent, string name, string value)
        {
            if (m_scene.IsValid(m_owner))
            {
                Post(m_owner, entityEvent, name, value);
                return;
            }

            EventBus? bus = m_scene.Events;
            bus?.Publish(new StringHash(busEvent),
                new SequenceNotice((int)m_play, m_sequence, name, value));
        }

        /// The values an entity behavior's handler receives: the name and value for an event, the
        /// marker for a hold, nothing more for the end.
        private void Post(EntityHandle target, string entityEvent, string name, string value)
        {
            if (!m_scene.WantsEntityEvents)
            {
                return;
            }

            EntityEventArg[] args =
            [
                EntityEventArg.FromString(name),
                EntityEventArg.FromString(value),
            ];
            int count = 0;
            if (string.Equals(entityEvent, SequenceEvents.Event, StringComparison.Ordinal))
            {
                count = 2;
            }
            else if (string.Equals(entityEvent, SequenceEvents.Held, StringComparison.Ordinal))
            {
                count = 1;
            }

            m_scene.PostEntityEvent(new EntityEvent(target, entityEvent, args.AsSpan(0, count)));
        }
    }
}
