using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Run;
using Diligent.Scenes;
using Diligent.Sequencing;
using static Diligent.Core.Serialization.Serializing;

namespace Dialogue;

/// One line on the timeline: a speaker of the track's cast, a mood, and its text, written here or
/// taken by line id from a dialogue file.
public sealed class DialogueLineSection
{
    [DisplayName("Start")]
    public float Start;

    [DisplayName("Length")]
    [Description("Seconds on the timeline; the play holds at its end until the line is advanced")]
    public float Length = 2.0f;

    [DisplayName("Speaker")]
    [Description("The speaker's id in the track's cast")]
    public string Speaker = string.Empty;

    /// Empty: the speaker's first.
    [DisplayName("Mood")]
    public string Mood = string.Empty;

    /// The line as written, `{Action}` and all, unless it comes from a dialogue file.
    [DisplayName("Text")]
    public string Text = string.Empty;

    [DisplayName("Dialogue File")]
    [Description("A dialogue file to take the line from, by its line id, in place of the text")]
    public Ref<DialogueResource> Dialogue = new Ref<DialogueResource>(Guid.Empty);

    [DisplayName("Line Id")]
    public string LineId = string.Empty;

    /// The line's text: the dialogue file's line `LineId` when one is named and loaded, else
    /// `Text`.
    public string ShownText
    {
        get
        {
            if (LineId.Length != 0)
            {
                DialogueResource? file = Dialogue.Get;
                if (file != null)
                {
                    string found = file.Text(LineId);
                    if (found.Length != 0)
                    {
                        return found;
                    }
                }
            }

            return Text;
        }
    }
}

/// Lines of dialogue on a sequence's timeline, for a linear cutscene staged as a sequence rather
/// than as a conversation (Dialogue Lines in the sequence panel's Track menu). When the playhead
/// enters a section, the run's dialogue runner shows the line as it shows a conversation's; at the
/// section's end the play holds until the line is advanced (a track runner's hold), so the cutscene
/// waits for the player to read it. The editor's posing shows no lines. A line refused (a
/// conversation is playing) holds nothing.
[DisplayName("Dialogue Lines")]
public sealed class DialogueLineTrack : SequenceTrack
{
    /// After what the lines stage has moved, before the events.
    public const int TrackOrder = 900;

    /// Whose speakers the lines name.
    [DisplayName("Cast")]
    public Ref<DialogueCastResource> Cast = new Ref<DialogueCastResource>(Guid.Empty);

    /// By start.
    [DisplayName("Lines")]
    public List<DialogueLineSection> Sections = [];

    public override float Duration
    {
        get
        {
            float last = 0.0f;
            foreach (DialogueLineSection section in Sections)
            {
                last = System.Math.Max(last, section.Start + section.Length);
            }

            return last;
        }
    }

    public override int Order => TrackOrder;

    public override bool NeedsBinding => false;

    public override int SectionCount => Sections.Count;

    /// The section running at `time` (its end included); of two overlapping, the later; null
    /// between sections.
    public DialogueLineSection? SectionAt(float time)
    {
        DialogueLineSection? found = null;
        foreach (DialogueLineSection section in Sections)
        {
            if ((time >= section.Start) && (time <= section.Start + section.Length)
                && ((found == null) || (section.Start >= found.Start)))
            {
                found = section;
            }
        }

        return found;
    }

    // === Editing: each line a section ===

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

        DialogueLineSection section = Sections[index];
        start = section.Start;
        length = section.Length;
        label = (section.Speaker.Length != 0)
            ? string.Create(CultureInfo.InvariantCulture,
                $"{section.Speaker}: {section.ShownText}")
            : section.ShownText;
    }

    public override void SetSection(int index, float start, float length)
    {
        if (index >= Sections.Count)
        {
            return;
        }

        Sections[index].Start = System.Math.Max(0.0f, start);
        Sections[index].Length = System.Math.Max(0.0f, length);
    }

    public override void RemoveSection(int index)
    {
        if (index >= Sections.Count)
        {
            return;
        }

        Sections.RemoveAt(index);
    }

    /// A line of no text yet, two seconds long, at `time`.
    public override int AddSection(float time)
    {
        int at = 0;
        while ((at < Sections.Count) && (Sections[at].Start <= time))
        {
            at++;
        }

        Sections.Insert(at, new DialogueLineSection
        {
            Start = System.Math.Max(0.0f, time),
        });

        return at;
    }

    [RequiresUnreferencedCode("A sequence track binds its targets by reflection; see the sequence track's own note.")]
    public override SequenceTrackRunner Begin(SequenceTrackContext context) =>
        new LineRunner(this, context.Scene);

    public override void ResolveResources(ResourceManager manager)
    {
        Cast.Bind(manager);
        foreach (DialogueLineSection section in Sections)
        {
            if (section.Dialogue.Id != Guid.Empty)
            {
                section.Dialogue.Bind(manager);
            }
        }
    }

    /// The sections as parallel lists. A damaged record (lists of different lengths) reads as no
    /// sections rather than wrong ones.
    public override void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        base.Serialize(ar);
        bool reading = ar.Mode == SerializeMode.Read;
        Guid castId = Cast.Id;
        SerializeValue(ar, "cast", ref castId);
        List<float> starts = [];
        List<float> lengths = [];
        List<string> speakers = [];
        List<string> moods = [];
        List<string> texts = [];
        List<Guid> dialogues = [];
        List<string> lineIds = [];
        if (!reading)
        {
            foreach (DialogueLineSection section in Sections)
            {
                starts.Add(section.Start);
                lengths.Add(section.Length);
                speakers.Add(section.Speaker);
                moods.Add(section.Mood);
                texts.Add(section.Text);
                dialogues.Add(section.Dialogue.Id);
                lineIds.Add(section.LineId);
            }
        }

        ar.Key("sectionStart");
        SerializeList(ar, starts);
        ar.Key("sectionLength");
        SerializeList(ar, lengths);
        ar.Key("sectionSpeaker");
        SerializeList(ar, speakers);
        ar.Key("sectionMood");
        SerializeList(ar, moods);
        ar.Key("sectionText");
        SerializeList(ar, texts);
        ar.Key("sectionDialogue");
        SerializeList(ar, dialogues);
        ar.Key("sectionLineId");
        SerializeList(ar, lineIds);
        if (!reading)
        {
            return;
        }

        Cast.SetId(castId);
        Sections.Clear();
        int count = starts.Count;
        if ((lengths.Count < count) || (speakers.Count < count) || (moods.Count < count)
            || (texts.Count < count) || (dialogues.Count < count) || (lineIds.Count < count))
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            DialogueLineSection section = new DialogueLineSection
            {
                Start = starts[i],
                Length = lengths[i],
                Speaker = speakers[i],
                Mood = moods[i],
                Text = texts[i],
                LineId = lineIds[i],
            };

            section.Dialogue.SetId(dialogues[i]);
            Sections.Add(section);
        }
    }

    /// Shows each section's line through the run's dialogue runner as the playhead enters it, and
    /// holds the play at its end while the line is shown.
    private sealed class LineRunner : SequenceTrackRunner
    {
        /// BORROWED, both.
        private readonly DialogueLineTrack m_track;

        private readonly Scene? m_scene;

        /// Whose line it is.
        private DialogueLineSection? m_section;

        private uint m_line;

        public LineRunner(DialogueLineTrack track, Scene? scene)
        {
            m_track = track;
            m_scene = scene;
        }

        public override bool IsHolding => Runner?.IsShowing(m_line) ?? false;

        private DialogueRunService? Runner =>
            (m_scene != null) ? RunServices.Get<DialogueRunService>(m_scene.Run) : null;

        [RequiresUnreferencedCode("A sequence track binds its targets by reflection; see the sequence track's own note.")]
        public override void Evaluate(SequenceStep sequenceStep)
        {
            if (sequenceStep.Preview)
            {
                // The editor posing the scene shows no lines.
                return;
            }

            DialogueLineSection? section = m_track.SectionAt(sequenceStep.Time);
            if (section == m_section)
            {
                // A line advanced inside its section is not shown again.
                return;
            }

            EndLine();
            m_section = section;
            DialogueRunService? runner = Runner;
            if ((section != null) && (runner != null))
            {
                m_line = runner.ShowLine(m_track.Cast.Get, section.Speaker, section.Mood,
                    section.ShownText, section.LineId);
            }
        }

        [RequiresUnreferencedCode("A sequence track binds its targets by reflection; see the sequence track's own note.")]
        public override void Release(bool restore)
        {
            EndLine();
            m_section = null;
        }

        public override float HoldTime(float after, float upTo)
        {
            float first = -1.0f;
            foreach (DialogueLineSection section in m_track.Sections)
            {
                float end = section.Start + section.Length;
                if ((end > after) && (end <= upTo) && ((first < 0.0f) || (end < first)))
                {
                    first = end;
                }
            }

            return first;
        }

        private void EndLine()
        {
            if (m_line != 0)
            {
                Runner?.EndLine(m_line);
            }

            m_line = 0;
        }
    }
}
