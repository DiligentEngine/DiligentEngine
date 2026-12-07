using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Scenes;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Sequencing;

/// A named event at a time, with a text value (a cue the game hears).
[Reflect]
public sealed class SequenceEventKey
{
    public SequenceEventKey()
    {
    }

    public SequenceEventKey(float time, string name, string value = "")
    {
        Time = time;
        Name = name;
        Value = value;
    }

    [DisplayName("Time")]
    public float Time { get; set; }

    [DisplayName("Name")]
    public string Name { get; set; } = string.Empty;

    [DisplayName("Value")]
    public string Value { get; set; } = string.Empty;
}

/// Events at times, reported to the play's listener with the track's entity when it is bound.
/// Fired only when played through: never on a seek, a scrub or in the editor's preview.
[DisplayName("Event")]
[Reflect]
public sealed class EventSequenceTrack : SequenceTrack
{
    /// By time.
    [DisplayName("Events")]
    public List<SequenceEventKey> Keys { get; } = [];

    public override float Duration
    {
        get
        {
            float last = 0.0f;
            foreach (SequenceEventKey key in Keys)
            {
                last = System.Math.Max(last, key.Time);
            }

            return last;
        }
    }

    public override int Order => SequenceTrackOrder.Event;

    public override bool NeedsBinding => false;

    // === Editing: one channel of events ===

    public override int KeyChannelCount => 1;

    public override string GetKeyChannelName(int channel) => "events";

    public override void GetKeyTimes(int channel, List<float> outTimes)
    {
        ArgumentNullException.ThrowIfNull(outTimes);

        outTimes.Clear();
        foreach (SequenceEventKey key in Keys)
        {
            outTimes.Add(key.Time);
        }
    }

    public override void MoveKeys(int channel, ReadOnlySpan<int> keys, float delta,
        List<int> moved)
    {
        List<float> times = [];
        GetKeyTimes(channel, times);
        List<int> order = [];
        SequenceKeys.MoveInTime(times, keys, delta, order, moved);
        SequenceKeys.Reorder(Keys, order);
        for (int i = 0; i < times.Count; i++)
        {
            Keys[i].Time = times[i];
        }
    }

    public override void DeleteKeys(int channel, ReadOnlySpan<int> keys)
    {
        for (int i = Keys.Count - 1; i >= 0; i--)
        {
            if (SequenceKeys.Contains(keys, i))
            {
                Keys.RemoveAt(i);
            }
        }
    }

    /// A new event is named "event", with no value: the inspector names it.
    public override int InsertKey(int channel, float time)
    {
        float at = System.Math.Max(0.0f, time);
        int index = 0;
        while ((index < Keys.Count) && (Keys[index].Time <= at))
        {
            index++;
        }

        Keys.Insert(index, new SequenceEventKey(at, "event"));
        return index;
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "The base says a kind may reflect; this one does not, and must say so to match.")]
    public override SequenceTrackRunner Begin(SequenceTrackContext context) =>
        new EventRunner(this, context.Entity, context.Listener);

    public override void Serialize(ISerializer ar)
    {
        base.Serialize(ar);

        bool reading = ar.Mode == SerializeMode.Read;
        List<float> times = [];
        List<string> names = [];
        List<string> values = [];
        if (!reading)
        {
            foreach (SequenceEventKey key in Keys)
            {
                times.Add(key.Time);
                names.Add(key.Name);
                values.Add(key.Value);
            }
        }

        ar.Key("keyTime");
        SerializeList(ar, times);
        ar.Key("keyName");
        SerializeList(ar, names);
        ar.Key("keyValue");
        SerializeList(ar, values);
        if (reading)
        {
            Keys.Clear();
            int count = System.Math.Min(times.Count, System.Math.Min(names.Count, values.Count));
            for (int i = 0; i < count; i++)
            {
                Keys.Add(new SequenceEventKey(times[i], names[i], values[i]));
            }
        }
    }

    /// Reports each key the playhead passes while playing.
    private sealed class EventRunner : SequenceTrackRunner
    {
        /// BORROWED, both.
        private readonly EventSequenceTrack m_track;
        private readonly ISequenceListener? m_listener;
        private readonly EntityHandle m_entity;

        public EventRunner(EventSequenceTrack track, EntityHandle entity,
            ISequenceListener? listener)
        {
            m_track = track;
            m_entity = entity;
            m_listener = listener;
        }

        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
            "The base says a kind may reflect; this one does not, and must say so to match.")]
        public override void Evaluate(SequenceStep sequenceStep)
        {
            if (sequenceStep.Jumped || sequenceStep.Preview || (m_listener == null))
            {
                return;
            }

            foreach (SequenceEventKey key in m_track.Keys)
            {
                if ((key.Time > sequenceStep.PreviousTime) && (key.Time <= sequenceStep.Time))
                {
                    m_listener.OnSequenceEvent(m_entity, key.Name, key.Value);
                }
            }
        }

        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
            "The base says a kind may reflect; this one does not, and must say so to match.")]
        public override void Release(bool restore)
        {
        }
    }
}
