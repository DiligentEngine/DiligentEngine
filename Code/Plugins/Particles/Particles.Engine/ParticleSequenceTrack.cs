using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Sequencing;

using static Diligent.Core.Serialization.Serializing;

namespace Particles;

/// A span in which a particle track's effect plays.
[Reflect]
public struct ParticleSequenceSection
{
    [DisplayName("Start")]
    public float Start;

    [DisplayName("Duration")]
    public float Duration;

    public ParticleSequenceSection(float start, float duration)
    {
        Start = start;
        Duration = duration;
    }
}

/// Plays the effect on its part for each section: started fresh as a section begins, stopped as it
/// ends, so what is alive then finishes out. A part with no particle effect is skipped and said.
[DisplayName("Particles")]
[Reflect]
public sealed class ParticleSequenceTrack : SequenceTrack
{
    /// After the motion kinds (the effect starts where its part has been put), before the cuts.
    public const int ParticleOrder = 400;

    /// By start.
    [DisplayName("Plays")]
    public List<ParticleSequenceSection> Sections = [];

    public override float Duration
    {
        get
        {
            float last = 0.0f;
            foreach (ParticleSequenceSection section in Sections)
            {
                last = System.Math.Max(last, section.Start + section.Duration);
            }

            return last;
        }
    }

    public override int Order => ParticleOrder;

    public override int SectionCount => Sections.Count;

    public override void GetSection(int index, out float start, out float length,
        out string label)
    {
        start = (index < Sections.Count) ? Sections[index].Start : 0.0f;
        length = (index < Sections.Count) ? Sections[index].Duration : 0.0f;
        label = (Name.Length == 0) ? "Particles" : Name;
    }

    public override void SetSection(int index, float start, float length)
    {
        if (index < Sections.Count)
        {
            Sections[index] = new ParticleSequenceSection(System.Math.Max(0.0f, start), System.Math.Max(0.0f, length));
        }
    }

    public override void RemoveSection(int index)
    {
        if (index < Sections.Count)
        {
            Sections.RemoveAt(index);
        }
    }

    public override int AddSection(float time)
    {
        int at = 0;
        while ((at < Sections.Count) && (Sections[at].Start <= time))
        {
            at++;
        }

        Sections.Insert(at, new ParticleSequenceSection(System.Math.Max(0.0f, time), 1.0f));
        return at;
    }

    /// Whether a section runs at `time`, its end excluded, so back to back sections restart.
    public int SectionAt(float time)
    {
        for (int i = 0; i < Sections.Count; i++)
        {
            if ((time >= Sections[i].Start) && (time < Sections[i].Start + Sections[i].Duration))
            {
                return i;
            }
        }

        return -1;
    }

    public override SequenceTrackRunner? Begin(SequenceTrackContext context)
    {
        ParticleEffectComponentManager? effects =
            context.Scene?.GetSystem<ParticleEffectComponentManager>();
        if ((effects == null) || !effects.Has(context.Entity))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Sequence: particle track '{Name}' is bound to an entity with no particle effect - skipped");
            return null;
        }

        return new ParticleRunner(this, effects, context.Entity);
    }

    /// The sections as parallel lists (start, duration).
    public override void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        base.Serialize(ar);
        bool reading = ar.Mode == SerializeMode.Read;
        List<float> starts = [];
        List<float> durations = [];
        if (!reading)
        {
            foreach (ParticleSequenceSection section in Sections)
            {
                starts.Add(section.Start);
                durations.Add(section.Duration);
            }
        }

        ar.Key("sectionStart");
        SerializeList(ar, starts);
        ar.Key("sectionDuration");
        SerializeList(ar, durations);
        if (reading)
        {
            Sections.Clear();
            int count = System.Math.Min(starts.Count, durations.Count);
            for (int i = 0; i < count; i++)
            {
                Sections.Add(new ParticleSequenceSection(starts[i], durations[i]));
            }
        }
    }

    private sealed class ParticleRunner : SequenceTrackRunner
    {
        /// BORROWED, both.
        private readonly ParticleSequenceTrack m_track;
        private readonly ParticleEffectComponentManager m_effects;
        private readonly EntityHandle m_entity;
        private int m_playing = -1;

        public ParticleRunner(ParticleSequenceTrack track, ParticleEffectComponentManager effects,
            EntityHandle entity)
        {
            m_track = track;
            m_effects = effects;
            m_entity = entity;
        }

        public override void Evaluate(SequenceStep sequenceStep)
        {
            int section = m_track.SectionAt(sequenceStep.Time);
            if (section == m_playing)
            {
                return;
            }

            if (section >= 0)
            {
                m_effects.Restart(m_entity);
            }
            else
            {
                m_effects.Stop(m_entity);
            }

            m_playing = section;
        }

        /// An effect the play started stops, whatever the finish: what is alive finishes out.
        public override void Release(bool restore)
        {
            if ((m_playing >= 0) && m_effects.Has(m_entity))
            {
                m_effects.Stop(m_entity);
            }

            m_playing = -1;
        }
    }
}

/// The particles' sequence track kind, as a resource module so every composition that reads
/// sequences with the particles knows it; the sequence libraries know nothing of particles.
public static class ParticleSequenceTracks
{
    private static ResourceModule? s_module;

    public static ResourceModule Module =>
        s_module ??= new ResourceModule("particles.sequence", Register, null);

    /// Idempotent; call before reading a sequence that may hold one.
    public static void Register()
    {
        SequenceTracks.RegisterTypes();
        SequenceTracks.Register<ParticleSequenceTrack>();
    }
}
