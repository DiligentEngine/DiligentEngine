using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Scenes;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Sequencing;

/// Where the motion kinds play among the others: after the property tracks, so a look or a shake
/// lands on the place and turn the keys set; before the camera cuts.
public static class MotionTrackOrder
{
    public const int ShowHide = 100;
    public const int LookAt = 200;
    public const int Shake = 300;
}

/// The entity shown or hidden from a time on.
[Reflect]
public sealed class ShowHideKey
{
    public ShowHideKey()
    {
    }

    public ShowHideKey(float time, bool shown)
    {
        Time = time;
        Shown = shown;
    }

    [DisplayName("Time")]
    public float Time;

    [DisplayName("Shown")]
    public bool Shown = true;
}

/// Shows or hides its part (the entity's active flag) from each key's time on; before the first
/// key the entity is as it was. A restoring finish puts back what it was.
[DisplayName("Show/Hide")]
[Reflect]
public sealed class ShowHideSequenceTrack : SequenceTrack
{
    /// By time.
    [DisplayName("Keys")]
    public List<ShowHideKey> Keys = [];

    public override float Duration => (Keys.Count == 0) ? 0.0f : Keys[^1].Time;

    public override int Order => MotionTrackOrder.ShowHide;

    public override int KeyChannelCount => 1;

    public override string GetKeyChannelName(int channel) => "shown";

    public override void GetKeyTimes(int channel, List<float> outTimes)
    {
        ArgumentNullException.ThrowIfNull(outTimes);

        outTimes.Clear();
        foreach (ShowHideKey key in Keys)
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

    /// A new key flips what the keys say at its time, the first hiding, so keying twice hides then
    /// shows.
    public override int InsertKey(int channel, float time)
    {
        float at = System.Math.Max(0.0f, time);
        int index = 0;
        while ((index < Keys.Count) && (Keys[index].Time <= at))
        {
            index++;
        }

        bool shown = (index != 0) && !Keys[index - 1].Shown;
        Keys.Insert(index, new ShowHideKey(at, shown));
        return index;
    }

    public override object? KeyFields(int channel, int key) =>
        ((channel == 0) && (key >= 0) && (key < Keys.Count)) ? Keys[key] : null;

    /// What the keys say at `time`: -1 before the first, else 0 hidden or 1 shown.
    public int ShownAt(float time)
    {
        int shown = -1;
        foreach (ShowHideKey key in Keys)
        {
            if (key.Time > time)
            {
                break;
            }

            shown = key.Shown ? 1 : 0;
        }

        return shown;
    }

    public override SequenceTrackRunner? Begin(SequenceTrackContext context) =>
        (context.Scene == null) ? null : new ShowHideRunner(this, context.Scene, context.Entity);

    public override void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        base.Serialize(ar);
        bool reading = ar.Mode == SerializeMode.Read;
        List<float> times = [];
        List<bool> shown = [];
        if (!reading)
        {
            foreach (ShowHideKey key in Keys)
            {
                times.Add(key.Time);
                shown.Add(key.Shown);
            }
        }

        ar.Key("keyTime");
        SerializeList(ar, times);
        ar.Key("keyShown");
        SerializeList(ar, shown);
        if (reading)
        {
            Keys.Clear();
            int count = System.Math.Min(times.Count, shown.Count);
            for (int i = 0; i < count; i++)
            {
                Keys.Add(new ShowHideKey(times[i], shown[i]));
            }
        }
    }

    private sealed class ShowHideRunner : SequenceTrackRunner
    {
        /// BORROWED, both.
        private readonly ShowHideSequenceTrack m_track;
        private readonly Scene m_scene;
        private readonly EntityHandle m_entity;
        private readonly bool m_was;
        private bool m_wrote;

        public ShowHideRunner(ShowHideSequenceTrack track, Scene scene, EntityHandle entity)
        {
            m_track = track;
            m_scene = scene;
            m_entity = entity;
            m_was = scene.IsActive(entity);
        }

        public override void Evaluate(SequenceStep sequenceStep)
        {
            int shown = m_track.ShownAt(sequenceStep.Time);
            bool wanted = (shown < 0) ? m_was : (shown == 1);
            if ((shown >= 0) || m_wrote)
            {
                m_scene.SetActive(m_entity, wanted);
                m_wrote = true;
            }
        }

        public override void Release(bool restore)
        {
            if (restore && m_wrote && m_scene.IsValid(m_entity))
            {
                m_scene.SetActive(m_entity, m_was);
            }
        }
    }
}

/// A span in which a look-at track's part faces another part.
[Reflect]
public sealed class LookAtSection
{
    public LookAtSection()
    {
    }

    public LookAtSection(float start, float duration, string target)
    {
        Start = start;
        Duration = duration;
        Target = target;
    }

    [DisplayName("Start")]
    public float Start;

    [DisplayName("Duration")]
    public float Duration = 1.0f;

    /// The part looked at, by its name in the sequence.
    [DisplayName("Target")]
    public string Target = string.Empty;
}

/// Turns its part to face another part of the sequence for each section: the entity's forward,
/// minus Z as a camera looks, toward the target's place, upright. Between sections the turn the
/// other tracks gave it stands; a restoring finish puts back the turn it had.
[DisplayName("Look At")]
[Reflect]
public sealed class LookAtSequenceTrack : SequenceTrack
{
    /// By start.
    [DisplayName("Sections")]
    public List<LookAtSection> Sections = [];

    public override float Duration
    {
        get
        {
            float last = 0.0f;
            foreach (LookAtSection section in Sections)
            {
                last = System.Math.Max(last, section.Start + section.Duration);
            }

            return last;
        }
    }

    public override int Order => MotionTrackOrder.LookAt;

    public override int SectionCount => Sections.Count;

    public override void GetSection(int index, out float start, out float length,
        out string label)
    {
        bool valid = index < Sections.Count;
        start = valid ? Sections[index].Start : 0.0f;
        length = valid ? Sections[index].Duration : 0.0f;
        label = (valid && (Sections[index].Target.Length != 0))
            ? "Look at " + Sections[index].Target
            : "Look at";
    }

    public override void SetSection(int index, float start, float length)
    {
        if (index < Sections.Count)
        {
            Sections[index].Start = System.Math.Max(0.0f, start);
            Sections[index].Duration = System.Math.Max(0.0f, length);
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

        Sections.Insert(at, new LookAtSection(System.Math.Max(0.0f, time), 1.0f, string.Empty));
        return at;
    }

    /// The section running at `time`, its end included; null between sections.
    public LookAtSection? SectionAt(float time)
    {
        foreach (LookAtSection section in Sections)
        {
            if ((time >= section.Start) && (time <= section.Start + section.Duration))
            {
                return section;
            }
        }

        return null;
    }

    /// The turn whose forward (minus Z) points along `direction`, upright: yaw about Y, then
    /// pitch about X. Identity for no direction.
    public static Quaternion Facing(Float3 direction)
    {
        float length = Diligent.Core.Math.Length(direction);
        if (length < 1e-6f)
        {
            return Quaternion.Identity;
        }

        Float3 d = direction / length;
        float yaw = MathF.Atan2(-d.X, -d.Z);
        float pitch = MathF.Asin(System.Math.Clamp(d.Y, -1.0f, 1.0f));
        return Diligent.Core.Math.FromYawPitchRoll(yaw, pitch, 0.0f);
    }

    public override SequenceTrackRunner? Begin(SequenceTrackContext context)
    {
        if ((context.Scene == null) || (context.Play == null))
        {
            return null;
        }

        return new LookAtRunner(this, context.Scene, context.Entity, context.Play);
    }

    public override void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        base.Serialize(ar);
        bool reading = ar.Mode == SerializeMode.Read;
        List<float> starts = [];
        List<float> durations = [];
        List<string> targets = [];
        if (!reading)
        {
            foreach (LookAtSection section in Sections)
            {
                starts.Add(section.Start);
                durations.Add(section.Duration);
                targets.Add(section.Target);
            }
        }

        ar.Key("sectionStart");
        SerializeList(ar, starts);
        ar.Key("sectionDuration");
        SerializeList(ar, durations);
        ar.Key("sectionTarget");
        SerializeList(ar, targets);
        if (reading)
        {
            Sections.Clear();
            int count = System.Math.Min(starts.Count, System.Math.Min(durations.Count, targets.Count));
            for (int i = 0; i < count; i++)
            {
                Sections.Add(new LookAtSection(starts[i], durations[i], targets[i]));
            }
        }
    }

    private sealed class LookAtRunner : SequenceTrackRunner
    {
        /// BORROWED, all three.
        private readonly LookAtSequenceTrack m_track;
        private readonly Scene m_scene;
        private readonly SequencePlay m_play;
        private readonly EntityHandle m_entity;
        private readonly Quaternion m_was;
        private readonly HashSet<string> m_warned = [];
        private bool m_wrote;

        public LookAtRunner(LookAtSequenceTrack track, Scene scene, EntityHandle entity,
            SequencePlay play)
        {
            m_track = track;
            m_scene = scene;
            m_entity = entity;
            m_play = play;
            m_was = scene.GetLocalTransform(entity).Rotation;
        }

        public override void Evaluate(SequenceStep sequenceStep)
        {
            LookAtSection? section = m_track.SectionAt(sequenceStep.Time);
            if (section == null)
            {
                return;
            }

            EntityHandle target = m_play.BoundEntity(section.Target);
            if (!target.IsAssigned || !m_scene.IsValid(target))
            {
                if (m_warned.Add(section.Target))
                {
                    GlobalLogger.Log(LogLevel.Warning,
                        $"Sequence: look-at track '{m_track.Name}' has no entity for '{section.Target}', so it turns nothing");
                }

                return;
            }

            Quaternion world = Facing(m_scene.GetWorldPosition(target) - m_scene.GetWorldPosition(m_entity));
            EntityHandle parent = m_scene.GetParent(m_entity);
            Quaternion local = parent.IsAssigned
                ? Diligent.Core.Math.Inverse(m_scene.GetWorldRotation(parent)) * world
                : world;
            m_scene.SetLocalRotation(m_entity, local);
            m_wrote = true;
        }

        public override void Release(bool restore)
        {
            if (restore && m_wrote && m_scene.IsValid(m_entity))
            {
                m_scene.SetLocalRotation(m_entity, m_was);
            }
        }
    }
}

/// A span of a shake: how far and how fast its part trembles.
[Reflect]
public sealed class ShakeSection
{
    public ShakeSection()
    {
    }

    public ShakeSection(float start, float duration)
    {
        Start = start;
        Duration = duration;
    }

    [DisplayName("Start")]
    public float Start;

    [DisplayName("Duration")]
    public float Duration = 0.5f;

    /// The largest move along each axis, in the part's parent's units.
    [DisplayName("Amplitude")]
    public Float3 Amplitude = new Float3(0.1f, 0.1f, 0.0f);

    /// The largest turn about each axis, in degrees.
    [DisplayName("Rotation (degrees)")]
    public Float3 RotationDegrees = new Float3(1.0f, 1.0f, 0.5f);

    /// Trembles a second.
    [DisplayName("Frequency")]
    public float Frequency = 18.0f;
}

/// Shakes its part (a camera, most often) for each section: a tremble on top of the place and
/// turn everything else gave it, strongest at the section's start and gone by its end. The shake
/// is taken off before the next one goes on, unless something else moved the part in between, so a
/// behavior or a keyed track keeps driving it underneath.
[DisplayName("Shake")]
[Reflect]
public sealed class ShakeSequenceTrack : SequenceTrack
{
    /// By start.
    [DisplayName("Sections")]
    public List<ShakeSection> Sections = [];

    public override float Duration
    {
        get
        {
            float last = 0.0f;
            foreach (ShakeSection section in Sections)
            {
                last = System.Math.Max(last, section.Start + section.Duration);
            }

            return last;
        }
    }

    public override int Order => MotionTrackOrder.Shake;

    public override int SectionCount => Sections.Count;

    public override void GetSection(int index, out float start, out float length,
        out string label)
    {
        bool valid = index < Sections.Count;
        start = valid ? Sections[index].Start : 0.0f;
        length = valid ? Sections[index].Duration : 0.0f;
        label = (Name.Length == 0) ? "Shake" : Name;
    }

    public override void SetSection(int index, float start, float length)
    {
        if (index < Sections.Count)
        {
            Sections[index].Start = System.Math.Max(0.0f, start);
            Sections[index].Duration = System.Math.Max(0.0f, length);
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

        Sections.Insert(at, new ShakeSection(System.Math.Max(0.0f, time), 0.5f));
        return at;
    }

    /// The tremble at `time`: a move and a turn, none outside every section. Three sines a little
    /// apart per axis, so it never settles into a pattern, faded from full at the start to none at
    /// the end.
    public void ShakeAt(float time, out Float3 move, out Quaternion turn)
    {
        move = Float3.Zero;
        turn = Quaternion.Identity;
        foreach (ShakeSection section in Sections)
        {
            float into = time - section.Start;
            if ((into < 0.0f) || (into > section.Duration) || (section.Duration <= 0.0f))
            {
                continue;
            }

            float fade = 1.0f - (into / section.Duration);
            float phase = 2.0f * MathF.PI * section.Frequency * into;
            Float3 wave = new Float3(
                Wave(phase, 0.0f),
                Wave(phase * 1.13f, 1.7f),
                Wave(phase * 0.91f, 3.1f));
            move += new Float3(section.Amplitude.X * wave.X, section.Amplitude.Y * wave.Y,
                section.Amplitude.Z * wave.Z) * fade;
            turn = Diligent.Core.Math.FromYawPitchRoll(
                Diligent.Core.Math.DegreesToRadians(section.RotationDegrees.Y * wave.Z * fade),
                Diligent.Core.Math.DegreesToRadians(section.RotationDegrees.X * wave.X * fade),
                Diligent.Core.Math.DegreesToRadians(section.RotationDegrees.Z * wave.Y * fade)) * turn;
        }
    }

    private static float Wave(float phase, float offset) =>
        (MathF.Sin(phase + offset) + (0.5f * MathF.Sin((2.3f * phase) + (offset * 2.0f)))) / 1.5f;

    public override SequenceTrackRunner? Begin(SequenceTrackContext context) =>
        (context.Scene == null) ? null : new ShakeRunner(this, context.Scene, context.Entity);

    public override void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        base.Serialize(ar);
        bool reading = ar.Mode == SerializeMode.Read;
        List<float> starts = [];
        List<float> durations = [];
        List<Float3> amplitudes = [];
        List<Float3> rotations = [];
        List<float> frequencies = [];
        if (!reading)
        {
            foreach (ShakeSection section in Sections)
            {
                starts.Add(section.Start);
                durations.Add(section.Duration);
                amplitudes.Add(section.Amplitude);
                rotations.Add(section.RotationDegrees);
                frequencies.Add(section.Frequency);
            }
        }

        ar.Key("sectionStart");
        SerializeList(ar, starts);
        ar.Key("sectionDuration");
        SerializeList(ar, durations);
        ar.Key("sectionAmplitude");
        SerializeList(ar, amplitudes);
        ar.Key("sectionRotation");
        SerializeList(ar, rotations);
        ar.Key("sectionFrequency");
        SerializeList(ar, frequencies);
        if (reading)
        {
            Sections.Clear();
            int count = System.Math.Min(System.Math.Min(starts.Count, durations.Count),
                System.Math.Min(amplitudes.Count, System.Math.Min(rotations.Count, frequencies.Count)));
            for (int i = 0; i < count; i++)
            {
                Sections.Add(new ShakeSection(starts[i], durations[i])
                {
                    Amplitude = amplitudes[i],
                    RotationDegrees = rotations[i],
                    Frequency = frequencies[i],
                });
            }
        }
    }

    private sealed class ShakeRunner : SequenceTrackRunner
    {
        /// BORROWED, both.
        private readonly ShakeSequenceTrack m_track;
        private readonly Scene m_scene;
        private readonly EntityHandle m_entity;

        // What this runner left on the part, and the shake in it, so it can take the shake off.
        private bool m_shaking;
        private Transform m_left;
        private Float3 m_move;
        private Quaternion m_turn = Quaternion.Identity;

        public ShakeRunner(ShakeSequenceTrack track, Scene scene, EntityHandle entity)
        {
            m_track = track;
            m_scene = scene;
            m_entity = entity;
        }

        public override void Evaluate(SequenceStep sequenceStep)
        {
            Transform under = TakeOff();
            m_track.ShakeAt(sequenceStep.Time, out Float3 move, out Quaternion turn);
            if ((move == Float3.Zero) && (turn == Quaternion.Identity))
            {
                return;
            }

            Transform shaken = under;
            shaken.Position = under.Position + move;
            shaken.Rotation = turn * under.Rotation;
            m_scene.SetLocalTransform(m_entity, shaken);
            m_shaking = true;
            m_left = shaken;
            m_move = move;
            m_turn = turn;
        }

        /// A shake leaves nothing behind, whatever the finish.
        public override void Release(bool restore)
        {
            if (m_scene.IsValid(m_entity))
            {
                _ = TakeOff();
            }
        }

        /// The part without this runner's shake: its place and its turn each put back when still as
        /// the shake left them, and as they are when something else has set them since, which wrote
        /// over the shake.
        private Transform TakeOff()
        {
            Transform now = m_scene.GetLocalTransform(m_entity);
            if (!m_shaking)
            {
                return now;
            }

            m_shaking = false;

            // The place and the turn apart: a behavior that sets only the place leaves the shake's
            // turn to take off.
            Transform under = now;
            if (now.Position == m_left.Position)
            {
                under.Position = now.Position - m_move;
            }

            if (now.Rotation == m_left.Rotation)
            {
                under.Rotation = Diligent.Core.Math.Inverse(m_turn) * now.Rotation;
            }

            m_scene.SetLocalTransform(m_entity, under);
            return under;
        }
    }
}
