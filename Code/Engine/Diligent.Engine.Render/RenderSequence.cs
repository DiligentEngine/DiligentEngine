using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Sequencing;
using static Diligent.Core.Math;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Render;

/// A span of a camera cut track's timeline: its camera is the view from Start for Duration
/// seconds.
[Reflect]
public struct CameraCutSection
{
    [DisplayName("Start")]
    public float Start;

    [DisplayName("Duration")]
    public float Duration;

    public CameraCutSection(float start, float duration)
    {
        Start = start;
        Duration = duration;
    }
}

/// Cuts the scene's view to the bound camera for each of its sections; between sections, and once
/// the play lets go, the view goes back to whoever had it. A claim on the CameraComponentManager,
/// which the camera pick reads before the primary camera. The camera knows nothing of it; the
/// render starts the view's history fresh when the camera it is drawn from changes.
[DisplayName("Camera Cut")]
[Reflect]
public sealed class CameraCutSequenceTrack : SequenceTrack
{
    /// After properties (a camera's own transform keys) and animation, before events.
    public const int CutOrder = 500;

    /// By start.
    [DisplayName("Shots")]
    public List<CameraCutSection> Sections { get; } = [];

    public override float Duration
    {
        get
        {
            float last = 0.0f;
            foreach (CameraCutSection section in Sections)
            {
                last = Max(last, section.Start + section.Duration);
            }

            return last;
        }
    }

    public override int Order => CutOrder;

    // === Editing: each shot a section ===

    public override int SectionCount => Sections.Count;

    public override void GetSection(int index, out float start, out float length,
        out string label)
    {
        start = (index < Sections.Count) ? Sections[index].Start : 0.0f;
        length = (index < Sections.Count) ? Sections[index].Duration : 0.0f;
        label = (Name.Length == 0) ? "Shot" : Name;
    }

    public override void SetSection(int index, float start, float length)
    {
        if (index < Sections.Count)
        {
            Sections[index] = new CameraCutSection(Max(0.0f, start), Max(0.0f, length));
        }
    }

    public override void RemoveSection(int index)
    {
        if (index < Sections.Count)
        {
            Sections.RemoveAt(index);
        }
    }

    /// A second's shot at `time`.
    public override int AddSection(float time)
    {
        int at = 0;
        while ((at < Sections.Count) && (Sections[at].Start <= time))
        {
            at++;
        }

        Sections.Insert(at, new CameraCutSection(Max(0.0f, time), 1.0f));
        return at;
    }

    /// Whether a section runs at `time`: its end included, so a play that ends on a cut and holds
    /// keeps it.
    public bool CutsAt(float time)
    {
        foreach (CameraCutSection section in Sections)
        {
            if ((time >= section.Start) && (time <= section.Start + section.Duration))
            {
                return true;
            }
        }

        return false;
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "The base says a kind may reflect; this one does not, and must say so to match.")]
    public override SequenceTrackRunner? Begin(SequenceTrackContext context)
    {
        CameraComponentManager? cameras = context.Scene?.GetSystem<CameraComponentManager>();
        if ((cameras == null) || !cameras.Has(context.Entity))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Sequence: camera cut track '{Name}' is bound to an entity with no camera - skipped");
            return null;
        }

        return new CameraCutRunner(this, cameras, context.Entity, context.Play);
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
            foreach (CameraCutSection section in Sections)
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
                Sections.Add(new CameraCutSection(starts[i], durations[i]));
            }
        }
    }

    /// Holds the view while a section runs, and lets go between sections and at the end.
    private sealed class CameraCutRunner : SequenceTrackRunner
    {
        /// BORROWED, all three.
        private readonly CameraCutSequenceTrack m_track;
        private readonly CameraComponentManager m_cameras;
        private readonly SequencePlay? m_play;
        private readonly EntityHandle m_camera;
        private bool m_claiming;

        public CameraCutRunner(CameraCutSequenceTrack track, CameraComponentManager cameras,
            EntityHandle camera, SequencePlay? play)
        {
            m_track = track;
            m_cameras = cameras;
            m_camera = camera;
            m_play = play;
        }

        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
            "The base says a kind may reflect; this one does not, and must say so to match.")]
        public override void Evaluate(SequenceStep sequenceStep)
        {
            if (m_track.CutsAt(sequenceStep.Time))
            {
                if (!m_claiming)
                {
                    m_cameras.ViewClaims.Claim(this, (m_play != null) ? m_play.StartOrder : 0,
                        m_camera);
                    m_claiming = true;
                }
            }
            else if (m_claiming)
            {
                m_cameras.ViewClaims.Release(this);
                m_claiming = false;
            }
        }

        /// The view is a claim: nothing to put back, whatever `restore` asks.
        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
            "The base says a kind may reflect; this one does not, and must say so to match.")]
        public override void Release(bool restore)
        {
            if (!m_claiming)
            {
                return;
            }

            m_cameras.ViewClaims.Release(this);
            m_claiming = false;
        }
    }
}

/// Fades the scene's view to Color by Amount (keys, 0 none to 1 all) for as long as the play runs:
/// from its first step to its release, the last key's amount holding after it. A claim on the
/// scene's PostProcessSystem, which the tonemap mixes over the graded image, under the HUD, so a
/// fade to black keeps the subtitles. Bound to no one.
[DisplayName("Fade")]
[Reflect]
public sealed class FadeSequenceTrack : SequenceTrack
{
    /// After the camera cuts, before events.
    public const int FadeOrder = 600;

    /// Its keys edited in the panel's curve view (KeyCurve): a Curve is an object, not a value the
    /// inspector's curve editor takes.
    [Hidden]
    public Curve Amount { get; } = new Curve();

    /// As authored (display values).
    [DisplayName("Color")]
    public Color Color = new Color(0.0f, 0.0f, 0.0f, 1.0f);

    public override float Duration => Amount.Duration;

    public override int Order => FadeOrder;

    public override bool NeedsBinding => false;

    // === Editing: the amount, one curve channel ===

    public override int KeyChannelCount => 1;

    public override string GetKeyChannelName(int channel) => "amount";

    public override void GetKeyTimes(int channel, List<float> outTimes)
    {
        ArgumentNullException.ThrowIfNull(outTimes);

        outTimes.Clear();
        foreach (CurveKey key in Amount.Keys)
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
        SequenceKeys.Reorder(Amount.Keys, order);
        for (int i = 0; i < times.Count; i++)
        {
            // A list of structs hands back a COPY on indexing, so the whole key is written back.
            // The Beef wrote through the element.
            CurveKey key = Amount.Keys[i];
            key.Time = times[i];
            Amount.Keys[i] = key;
        }

        Amount.ApplyTangentModes();
    }

    public override void DeleteKeys(int channel, ReadOnlySpan<int> keys)
    {
        for (int i = Amount.Keys.Count - 1; i >= 0; i--)
        {
            if (SequenceKeys.Contains(keys, i))
            {
                Amount.Keys.RemoveAt(i);
            }
        }

        Amount.ApplyTangentModes();
    }

    public override int InsertKey(int channel, float time)
    {
        float at = Max(0.0f, time);
        List<float> times = [];
        GetKeyTimes(channel, times);
        int existing = SequenceKeys.IndexAt(times, at);
        if (existing >= 0)
        {
            return existing;
        }

        CurveKey key = new CurveKey(at,
            Amount.IsEmpty ? 0.0f : Clamp(Amount.Evaluate(at), 0.0f, 1.0f),
            CurveKeyInterpolation.Linear)
        {
            TangentMode = CurveTangentMode.Auto,
        };
        Amount.AddKey(key);
        Amount.ApplyTangentModes();
        GetKeyTimes(channel, times);
        return SequenceKeys.IndexAt(times, at);
    }

    public override Curve? KeyCurve(int channel) => Amount;

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "The base says a kind may reflect; this one does not, and must say so to match.")]
    public override SequenceTrackRunner? Begin(SequenceTrackContext context)
    {
        PostProcessSystem? post = context.Scene?.GetSystem<PostProcessSystem>();

        // A scene nothing renders: no view to fade.
        return (post == null) ? null : new FadeRunner(this, post, context.Play);
    }

    /// The colour, then the amount's keys as parallel lists.
    public override void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        base.Serialize(ar);
        SerializeValue(ar, "color", ref Color);
        bool reading = ar.Mode == SerializeMode.Read;
        List<float> times = [];
        List<float> values = [];
        List<float> tangentsIn = [];
        List<float> tangentsOut = [];
        List<byte> interpolations = [];
        List<byte> tangentModes = [];
        if (!reading)
        {
            foreach (CurveKey key in Amount.Keys)
            {
                times.Add(key.Time);
                values.Add(key.Value);
                tangentsIn.Add(key.TangentIn);
                tangentsOut.Add(key.TangentOut);
                interpolations.Add((byte)key.Interpolation);
                tangentModes.Add((byte)key.TangentMode);
            }
        }

        ar.Key("keyTime");
        SerializeList(ar, times);
        ar.Key("keyValue");
        SerializeList(ar, values);
        ar.Key("keyTangentIn");
        SerializeList(ar, tangentsIn);
        ar.Key("keyTangentOut");
        SerializeList(ar, tangentsOut);
        ar.Key("keyInterpolation");
        SerializeList(ar, interpolations);
        ar.Key("keyTangentMode");
        SerializeList(ar, tangentModes);
        if (!reading)
        {
            return;
        }

        Amount.Clear();
        int count = System.Math.Min(
            System.Math.Min(times.Count, values.Count),
            System.Math.Min(tangentsIn.Count, tangentsOut.Count));
        for (int i = 0; i < count; i++)
        {
            CurveKey key = new CurveKey
            {
                Time = times[i],
                Value = values[i],
                TangentIn = tangentsIn[i],
                TangentOut = tangentsOut[i],
            };
            if (i < interpolations.Count)
            {
                key.Interpolation = (CurveKeyInterpolation)interpolations[i];
            }

            if (i < tangentModes.Count)
            {
                key.TangentMode = (CurveTangentMode)tangentModes[i];
            }

            Amount.AddKey(key);
        }
    }

    /// Holds the fade from the play's first step until it lets go, at the amount the keys give.
    private sealed class FadeRunner : SequenceTrackRunner
    {
        /// BORROWED, all three.
        private readonly FadeSequenceTrack m_track;
        private readonly PostProcessSystem m_post;
        private readonly SequencePlay? m_play;

        public FadeRunner(FadeSequenceTrack track, PostProcessSystem post, SequencePlay? play)
        {
            m_track = track;
            m_post = post;
            m_play = play;
        }

        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
            "The base says a kind may reflect; this one does not, and must say so to match.")]
        public override void Evaluate(SequenceStep sequenceStep)
        {
            ScreenFade fade = new ScreenFade(m_track.Color,
                Clamp(m_track.Amount.Evaluate(sequenceStep.Time), 0.0f, 1.0f));
            m_post.FadeClaims.Claim(this, (m_play != null) ? m_play.StartOrder : 0, fade);
        }

        /// The fade is a claim: nothing to put back, whatever `restore` asks.
        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
            "The base says a kind may reflect; this one does not, and must say so to match.")]
        public override void Release(bool restore) => m_post.FadeClaims.Release(this);
    }
}

/// The render's sequence track kinds, as a resource module so every composition that reads
/// sequences with the render knows them; the sequence libraries know nothing of rendering.
public static class RenderSequenceTracks
{
    private static ResourceModule? s_module;

    public static ResourceModule Module =>
        s_module ??= new ResourceModule("render.sequence", () => Register(), null);

    /// Idempotent; call before reading a sequence that may hold one.
    public static void Register()
    {
        SequenceTracks.RegisterTypes();
        SequenceTracks.Register<CameraCutSequenceTrack>();
        SequenceTracks.Register<FadeSequenceTrack>();
    }
}
