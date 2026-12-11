using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Audio;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Sequencing;
using static Diligent.Core.Math;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Audio;

/// One sound on a sound track's timeline.
[Reflect]
public struct SoundSection
{
    [DisplayName("Sound")]
    public Ref<AudioClip> Clip = new Ref<AudioClip>(Guid.Empty);

    /// On the sequence's timeline.
    [DisplayName("Start")]
    public float Start;

    /// 0: the clip once from its offset.
    [DisplayName("Length")]
    [Description("Seconds on the timeline; 0 plays the sound once from its offset")]
    public float Length;

    /// Into the clip, where the section starts it.
    [DisplayName("Offset")]
    public float Offset;

    [DisplayName("Volume")]
    public float Volume = 1.0f;

    [DisplayName("Bus")]
    public AudioBus Bus = AudioBus.Effects;

    /// Repeat the clip over the section.
    [DisplayName("Loop")]
    public bool Loop;

    public SoundSection()
    {
    }

    /// The section's length on the timeline: Length, or the clip once from its offset.
    public float SectionLength
    {
        get
        {
            if (Length > 0.0f)
            {
                return Length;
            }

            AudioClip? loaded = Clip.Get;
            return (loaded != null) ? Max(0.0f, loaded.DurationSeconds - Offset) : 0.0f;
        }
    }
}

/// Plays sounds over the sequence, a section at a time (of two overlapping, the later one), each a
/// voice in the scene's group: at the bound entity, spatial, when the track is bound; flat when not.
/// A section entered part way starts its voice at that point, a voice that drifts from the playhead
/// is moved back to it, and a jump moves it at once; the voice pauses with the play, and plays on at
/// a hold (a line of dialogue finishes while the game waits).
[DisplayName("Sound")]
[Reflect]
public sealed class SoundSequenceTrack : SequenceTrack
{
    /// With properties and animation, before cameras and events.
    public const int TrackOrder = 200;

    /// How far a voice may wander from the playhead before it is moved back (a streamed clip seeks
    /// only to a block, so it is wider than a frame).
    public const float DriftSeconds = 0.1f;

    /// By start.
    [DisplayName("Sounds")]
    public List<SoundSection> Sections { get; } = [];

    public override float Duration
    {
        get
        {
            float last = 0.0f;
            foreach (SoundSection section in Sections)
            {
                last = Max(last, section.Start + section.SectionLength);
            }

            return last;
        }
    }

    public override int Order => TrackOrder;

    public override bool NeedsBinding => false;

    // === Editing: each sound a section ===

    public override int SectionCount => Sections.Count;

    public override void GetSection(int index, out float start, out float length,
        out string label)
    {
        start = 0.0f;
        length = 0.0f;
        label = string.Empty;
        if (index >= Sections.Count)
        {
            return;
        }

        start = Sections[index].Start;
        length = Sections[index].SectionLength;
        label = (Name.Length == 0) ? "Sound" : Name;
    }

    /// A start moved later moves the sound's offset with it, so what plays stays put.
    public override void SetSection(int index, float start, float length)
    {
        if (index >= Sections.Count)
        {
            return;
        }

        ref SoundSection section = ref CollectionsMarshal.AsSpan(Sections)[index];
        float at = Max(0.0f, start);
        section.Offset = Max(0.0f, section.Offset + (at - section.Start));
        section.Start = at;
        section.Length = Max(0.0f, length);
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

        SoundSection section = new SoundSection
        {
            Start = Max(0.0f, time),
            Length = 1.0f,
        };
        Sections.Insert(at, section);
        return at;
    }

    /// The section running at `time` (its end included); -1 between sections.
    public int SectionAt(float time)
    {
        int found = -1;
        for (int i = 0; i < Sections.Count; i++)
        {
            SoundSection section = Sections[i];
            if ((time >= section.Start) && (time <= section.Start + section.SectionLength)
                && ((found < 0) || (section.Start >= Sections[found].Start)))
            {
                found = i;
            }
        }

        return found;
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "The base says a kind may reflect; this one does not, and must say so to match.")]
    public override SequenceTrackRunner Begin(SequenceTrackContext context) =>
        new SoundRunner(this, context.Scene, context.Entity);

    public override void ResolveResources(ResourceManager manager)
    {
        Span<SoundSection> sections = CollectionsMarshal.AsSpan(Sections);
        for (int i = 0; i < sections.Length; i++)
        {
            sections[i].Clip.Bind(manager);
        }
    }

    /// The sections as parallel lists. A damaged record (lists of different lengths) reads as no
    /// sections rather than wrong ones.
    public override void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        base.Serialize(ar);
        bool reading = ar.Mode == SerializeMode.Read;
        List<Guid> clips = [];
        List<float> starts = [];
        List<float> lengths = [];
        List<float> offsets = [];
        List<float> volumes = [];
        List<byte> buses = [];
        List<byte> loops = [];
        if (!reading)
        {
            foreach (SoundSection section in Sections)
            {
                clips.Add(section.Clip.Id);
                starts.Add(section.Start);
                lengths.Add(section.Length);
                offsets.Add(section.Offset);
                volumes.Add(section.Volume);
                buses.Add((byte)section.Bus);
                loops.Add(section.Loop ? (byte)1 : (byte)0);
            }
        }

        ar.Key("sectionClip");
        SerializeList(ar, clips);
        ar.Key("sectionStart");
        SerializeList(ar, starts);
        ar.Key("sectionLength");
        SerializeList(ar, lengths);
        ar.Key("sectionOffset");
        SerializeList(ar, offsets);
        ar.Key("sectionVolume");
        SerializeList(ar, volumes);
        ar.Key("sectionBus");
        SerializeList(ar, buses);
        ar.Key("sectionLoop");
        SerializeList(ar, loops);
        if (!reading)
        {
            return;
        }

        Sections.Clear();
        int count = clips.Count;
        if ((starts.Count < count) || (lengths.Count < count) || (offsets.Count < count)
            || (volumes.Count < count) || (buses.Count < count) || (loops.Count < count))
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            SoundSection section = new SoundSection
            {
                Start = starts[i],
                Length = lengths[i],
                Offset = offsets[i],
                Volume = volumes[i],
                Bus = (buses[i] < AudioBusCount.Count) ? (AudioBus)buses[i] : AudioBus.Effects,
                Loop = loops[i] != 0,
            };
            section.Clip.SetId(clips[i]);
            Sections.Add(section);
        }
    }

    /// Keeps one voice on the playhead while a section runs; stops it between sections and when the
    /// play lets go.
    private sealed class SoundRunner : SequenceTrackRunner
    {
        /// BORROWED, both.
        private readonly SoundSequenceTrack m_track;
        private readonly Scene? m_scene;

        private readonly EntityHandle m_entity;

        /// The engine the voice is on.
        private AudioEngine? m_engine;

        private VoiceHandle m_voice;

        /// Whose voice it is; -1: none.
        private int m_section = -1;

        public SoundRunner(SoundSequenceTrack track, Scene? scene, EntityHandle entity)
        {
            m_track = track;
            m_scene = scene;
            m_entity = entity;
        }

        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
            "The base says a kind may reflect; this one does not, and must say so to match.")]
        public override void Evaluate(SequenceStep step)
        {
            AudioSceneSystem? audio = m_scene?.GetSystem<AudioSceneSystem>();
            AudioEngine? engine = audio?.Engine;

            // No scene audio, or the editor posing: silence.
            if ((engine == null) || (audio!.SceneGroup == 0) || step.Preview)
            {
                StopVoice();
                return;
            }

            int index = m_track.SectionAt(step.Time);
            AudioClip? clip = (index >= 0) ? m_track.Sections[index].Clip.Get : null;
            if (clip == null)
            {
                StopVoice();
                m_section = -1;
                return;
            }

            SoundSection section = m_track.Sections[index];

            // Where in the clip the playhead says the voice is; past the end of a clip played once,
            // nothing more to hear.
            float expected = section.Offset + (step.Time - section.Start);
            float clipSeconds = clip.DurationSeconds;
            if (section.Loop && (clipSeconds > 0.0f))
            {
                expected -= Floor(expected / clipSeconds) * clipSeconds;
            }

            bool audible = section.Loop || (expected < clipSeconds);
            m_engine = engine;
            if (index != m_section)
            {
                StopVoice();
                m_section = index;
                if (audible)
                {
                    Start(audio, clip, section, expected);
                }

                return;
            }

            if (!engine.IsValidHandle(m_voice))
            {
                // It played out, or was taken for another: a jump back into the clip brings it
                // back; plain play does not repeat it.
                if (step.Jumped && audible)
                {
                    Start(audio, clip, section, expected);
                }

                return;
            }

            // Ending on its own.
            if (!audible)
            {
                return;
            }

            if (engine.GetVoiceStatus(m_voice, out VoiceStatus status)
                && (step.Jumped || (Abs(status.CursorSeconds - expected) > DriftSeconds)))
            {
                engine.SeekVoice(m_voice, expected);
            }

            if (m_entity.IsAssigned && (m_scene != null) && m_scene.IsValid(m_entity))
            {
                engine.SetVoicePosition(m_voice, EntityPosition(), new Float3(0, 0, 0));
            }
        }

        /// A sound: nothing to put back, whatever `restore` asks.
        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
            "The base says a kind may reflect; this one does not, and must say so to match.")]
        public override void Release(bool restore)
        {
            StopVoice();
            m_section = -1;
        }

        public override void SetPaused(bool paused)
        {
            if ((m_engine != null) && m_engine.IsValidHandle(m_voice))
            {
                m_engine.SetPaused(m_voice, paused);
            }
        }

        private void Start(AudioSceneSystem audio, AudioClip clip, SoundSection section, float at)
        {
            AudioPlayParams parameters = new AudioPlayParams
            {
                Bus = section.Bus,
                Volume = section.Volume,
                Loop = section.Loop,
                SceneGroup = audio.SceneGroup,

                // A timeline's sound is its own, never merged.
                AllowDedupe = false,
                StartSeconds = at,
            };
            if (m_entity.IsAssigned && (m_scene != null) && m_scene.IsValid(m_entity))
            {
                parameters.Spatial = true;
                parameters.Position = EntityPosition();
            }

            m_voice = audio.Engine!.Play(clip, parameters);
        }

        private void StopVoice()
        {
            if ((m_engine != null) && m_engine.IsValidHandle(m_voice))
            {
                m_engine.Stop(m_voice);
            }

            m_voice = default;
        }

        private Float3 EntityPosition() =>
            TransformPoint(new Float3(0, 0, 0), m_scene!.GetWorldMatrix(m_entity));
    }
}
