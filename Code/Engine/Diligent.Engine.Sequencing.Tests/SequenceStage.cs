using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.PropertyAnimation;
using Diligent.Run;
using Diligent.Scenes;
using Diligent.Sequencing;
using Diligent.Sequencing.Resource;

namespace Diligent.Engine.Sequencing.Tests;

/// One bus report: its event's name and its notice.
public struct HeardNotice
{
    public string Event;
    public SequenceNotice Notice;
}

/// Each entity event: its target, name, how many values and the first as text.
public sealed class EntityEventLog : IEntityEventSink
{
    public List<Entry> Entries { get; } = [];

    public void OnEntityEvent(Scene scene, EntityEvent entityEvent)
    {
        Entry entry = new Entry
        {
            Target = entityEvent.Target,
            Name = entityEvent.Name,
            Args = entityEvent.Args.Length,
            First = string.Empty,
        };
        if (!entityEvent.Args.IsEmpty
            && (entityEvent.Args[0].Kind == EntityEventArgKind.String))
        {
            entry.First = entityEvent.Args[0].String;
        }

        Entries.Add(entry);
    }

    public struct Entry
    {
        public EntityHandle Target;
        public string Name;
        public int Args;
        public string First;
    }
}

/// A run and a scene with the player of sequences and an actor, its bus heard.
public sealed class SequenceStage : IDisposable
{
    public SequenceStage()
    {
        World = new Scene("sequences");
        World.SetRun(Run);
        SequenceDomain.AddSequenceSceneSystems(World);
        Sequences = World.GetSystem<SequenceSystem>()!;
        Actor = World.CreateEntity("Actor");
        foreach (string name in new string[]
        {
            SequenceEvents.EventBus,
            SequenceEvents.HeldBus,
            SequenceEvents.FinishedBus,
        })
        {
            string eventName = name;
            _ = Run.Events.Subscribe(new StringHash(name), payload =>
            {
                HeardNotice heard = new HeardNotice { Event = eventName };
                if (payload is SequenceNotice notice)
                {
                    heard.Notice = notice;
                }

                Heard.Add(heard);
            });
        }

        World.Start();
        World.SetSimulationEnabled(true);
    }

    public RunBase Run { get; } = new RunBase("sequences");

    public Scene World { get; }

    public SequenceSystem Sequences { get; }

    public EntityHandle Actor { get; }

    public List<HeardNotice> Heard { get; } = [];

    public float X => World.GetLocalTransform(Actor).Position.X;

    /// "Actor" walks X from 0 to 10 over one second; a cue at 0.5 (bound to the actor when
    /// `boundCue`), a hold named "line" at 0.25 when `hold`.
    public static SequenceResource Walk(bool boundCue = false, bool hold = false)
    {
        SequenceResource walk = new SequenceResource();
        Sequence s = walk.Sequence;
        s.Bindings.Add(new SequenceBinding("Actor"));
        PropertySequenceTrack move = new PropertySequenceTrack { Binding = 0 };
        move.Property.Target = TrackTargets.Transform;
        move.Property.PropertyPath = "Position";
        move.Property.Kind = TrackValueKind.Float3;
        move.Property.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
        move.Property.Channels[0].AddKey(new CurveKey(1.0f, 10.0f));
        s.Tracks.Add(move);
        EventSequenceTrack cues = new EventSequenceTrack { Binding = boundCue ? 0 : -1 };
        cues.Keys.Add(new SequenceEventKey(0.5f, "cue", "gate"));
        s.Tracks.Add(cues);
        if (hold)
        {
            s.Markers.Add(new SequenceMarker(0.25f, "line", true));
        }

        s.Duration = 1.0f;
        return walk;
    }

    public static Guid Id(uint value) =>
        new Guid((int)value, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);

    public static bool Near(float a, float b) => MathF.Abs(a - b) < 1e-3f;

    public void Frame(float dt)
    {
        World.Update(dt);
        Run.Events.Drain();
    }

    /// The scene goes before the run it reports into.
    public void Dispose()
    {
        World.Dispose();
        Run.Dispose();
    }
}
