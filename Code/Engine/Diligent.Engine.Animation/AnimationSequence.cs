using System;
using System.Collections.Generic;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Sequencing;
using static Diligent.Core.Math;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Animation;

/// One clip on a clip track's timeline.
[Reflect]
public struct ClipSection
{
    [DisplayName("Clip")]
    public Ref<AnimationClip> Clip = new Ref<AnimationClip>(Guid.Empty);

    /// On the sequence's timeline.
    [DisplayName("Start")]
    public float Start = 0.0f;

    /// 0: the clip once from its offset, at its speed.
    [DisplayName("Length")]
    [Description("Seconds on the timeline; 0 plays the clip once from its offset")]
    public float Length = 0.0f;

    /// Into the clip, where the section starts it.
    [DisplayName("Offset")]
    public float Offset = 0.0f;

    [DisplayName("Speed")]
    public float Speed = 1.0f;

    /// Seconds over the pose underneath.
    [DisplayName("Blend In")]
    public float BlendIn = 0.2f;

    /// Seconds back to it before the section ends (0: holds to the end).
    [DisplayName("Blend Out")]
    public float BlendOut = 0.2f;

    /// Repeat the clip over the section; otherwise it stays on its last frame.
    [DisplayName("Loop")]
    public bool Loop = false;

    public ClipSection()
    {
    }

    /// The section's length on the timeline: Length, or the clip once from its offset.
    public readonly float SectionLength
    {
        get
        {
            if (Length > 0.0f)
            {
                return Length;
            }

            AnimationClip? loaded = Clip.Get;
            if ((loaded == null) || (Speed <= 0.0f))
            {
                return 0.0f;
            }

            return Max(0.0f, loaded.Duration - Offset) / Speed;
        }
    }
}

/// Plays skeletal clips on the bound entity over its own pose, a section at a time (of two
/// overlapping, the later one), each blended in and out through the entity's PoseOverlay. The
/// sequence drives the overlay (its clip time and weight each step), so a seek or a scrub lands
/// on the frame; the animation graph or clip underneath keeps running and shows again as a
/// section blends out.
[DisplayName("Clip")]
[Reflect]
public sealed class ClipSequenceTrack : SequenceTrack
{
    /// After properties (an actor's transform keys), before cameras and events.
    public const int ClipOrder = 100;

    /// By start.
    [DisplayName("Clips")]
    public List<ClipSection> Sections { get; } = [];

    public override float Duration
    {
        get
        {
            float last = 0.0f;
            foreach (ClipSection section in Sections)
            {
                last = Max(last, section.Start + section.SectionLength);
            }

            return last;
        }
    }

    public override int Order => ClipOrder;

    // === Editing: each clip a section ===

    public override int SectionCount => Sections.Count;

    /// Labelled by its clip's name ("Clip" until one is chosen).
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

        ClipSection section = Sections[index];
        start = section.Start;
        length = section.SectionLength;
        AnimationClip? clip = section.Clip.Get;
        label = ((clip != null) && (clip.Name.Length != 0)) ? clip.Name : "Clip";
    }

    /// A start moved later moves the clip's offset with it (at its speed), so what plays stays
    /// put.
    public override void SetSection(int index, float start, float length)
    {
        if (index >= Sections.Count)
        {
            return;
        }

        // Read, modify, WRITE BACK: the Beef edited the element by reference.
        ClipSection section = Sections[index];
        float at = Max(0.0f, start);
        section.Offset = Max(0.0f, section.Offset + ((at - section.Start) * section.Speed));
        section.Start = at;
        section.Length = Max(0.0f, length);
        Sections[index] = section;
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

        ClipSection section = new ClipSection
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
            ClipSection section = Sections[i];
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
        new ClipRunner(this, context.Scene!, context.Entity);

    public override void ResolveResources(ResourceManager manager)
    {
        for (int i = 0; i < Sections.Count; i++)
        {
            ClipSection section = Sections[i];
            section.Clip.Bind(manager);
            Sections[i] = section;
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
        List<float> speeds = [];
        List<float> blendIns = [];
        List<float> blendOuts = [];
        List<byte> loops = [];
        if (!reading)
        {
            foreach (ClipSection section in Sections)
            {
                clips.Add(section.Clip.Id);
                starts.Add(section.Start);
                lengths.Add(section.Length);
                offsets.Add(section.Offset);
                speeds.Add(section.Speed);
                blendIns.Add(section.BlendIn);
                blendOuts.Add(section.BlendOut);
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
        ar.Key("sectionSpeed");
        SerializeList(ar, speeds);
        ar.Key("sectionBlendIn");
        SerializeList(ar, blendIns);
        ar.Key("sectionBlendOut");
        SerializeList(ar, blendOuts);
        ar.Key("sectionLoop");
        SerializeList(ar, loops);
        if (!reading)
        {
            return;
        }

        Sections.Clear();
        int count = clips.Count;
        if ((starts.Count < count) || (lengths.Count < count) || (offsets.Count < count)
            || (speeds.Count < count) || (blendIns.Count < count) || (blendOuts.Count < count)
            || (loops.Count < count))
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            ClipSection section = new ClipSection
            {
                Start = starts[i],
                Length = lengths[i],
                Offset = offsets[i],
                Speed = speeds[i],
                BlendIn = blendIns[i],
                BlendOut = blendOuts[i],
                Loop = loops[i] != 0,
            };
            section.Clip.SetId(clips[i]);
            Sections.Add(section);
        }
    }

    /// Drives the entity's overlay while a section runs; between sections, and when the play lets
    /// go, the overlay blends back to the pose underneath. The overlay is found each step, never
    /// kept: a player is rebuilt when its skeleton changes.
    private sealed class ClipRunner : SequenceTrackRunner
    {
        /// BORROWED, both.
        private readonly ClipSequenceTrack m_track;
        private readonly Scene m_scene;
        private readonly EntityHandle m_entity;

        /// The section driving the overlay; -1: none.
        private int m_section = -1;

        public ClipRunner(ClipSequenceTrack track, Scene scene, EntityHandle entity)
        {
            m_track = track;
            m_scene = scene;
            m_entity = entity;
        }

        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
            "The base says a kind may reflect; this one does not, and must say so to match.")]
        public override void Evaluate(SequenceStep sequenceStep)
        {
            PoseOverlay? overlay = AnimationOverlays.Of(m_scene, m_entity);

            // No player yet: nothing to show it on.
            if (overlay == null)
            {
                return;
            }

            int index = m_track.SectionAt(sequenceStep.Time);
            AnimationClip? clip = (index >= 0) ? m_track.Sections[index].Clip.Get : null;
            if (clip == null)
            {
                // The section blended itself out.
                if ((m_section >= 0) && overlay.IsDriven)
                {
                    overlay.StopOneShot(0.0f);
                }

                m_section = -1;
                return;
            }

            ClipSection section = m_track.Sections[index];
            float local = sequenceStep.Time - section.Start;
            float clipTime = section.Offset + (local * section.Speed);
            if (section.Loop && (clip.Duration > 0.0f))
            {
                clipTime -= Floor(clipTime / clip.Duration) * clip.Duration;
            }
            else
            {
                clipTime = Min(clipTime, clip.Duration);
            }

            float weight = 1.0f;
            if (section.BlendIn > 0.0f)
            {
                weight = Min(weight, local / section.BlendIn);
            }

            if (section.BlendOut > 0.0f)
            {
                weight = Min(weight, (section.SectionLength - local) / section.BlendOut);
            }

            overlay.DriveOneShot(clip, clipTime, weight);
            m_section = index;
        }

        /// A pose laid over the entity: nothing to put back, whatever `restore` asks. Stopped
        /// mid-section, it eases back over the section's blend out.
        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
            "The base says a kind may reflect; this one does not, and must say so to match.")]
        public override void Release(bool restore)
        {
            if (m_section < 0)
            {
                return;
            }

            PoseOverlay? overlay = AnimationOverlays.Of(m_scene, m_entity);
            if ((overlay != null) && overlay.IsDriven && (m_section < m_track.Sections.Count))
            {
                overlay.StopOneShot(m_track.Sections[m_section].BlendOut);
            }

            m_section = -1;
        }
    }
}

/// The overlay over an entity's pose: its animation graph's, else its skeletal animation's.
public static class AnimationOverlays
{
    /// Null when it has neither (or its player is not built yet). Ask again rather than keep it:
    /// a player is rebuilt when its skeleton changes.
    public static PoseOverlay? Of(Scene scene, EntityHandle entity)
    {
        ArgumentNullException.ThrowIfNull(scene);

        AnimationGraphComponentManager? graphs =
            scene.GetSystem<AnimationGraphComponentManager>();
        if (graphs != null)
        {
            ref AnimationGraphComponent component = ref graphs.Edit(entity);
            if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref component)
                && (component.Player != null))
            {
                return component.Player.Overlay;
            }
        }

        SkeletalAnimationComponentManager? skeletal =
            scene.GetSystem<SkeletalAnimationComponentManager>();
        if (skeletal != null)
        {
            ref SkeletalAnimationComponent component = ref skeletal.Edit(entity);
            if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref component)
                && (component.Player != null))
            {
                return component.Player.Overlay;
            }
        }

        return null;
    }
}

/// The animation's sequence track kinds, as a resource module so every composition that reads
/// sequences with the animation knows them; the sequence libraries know nothing of animation.
public static class AnimationSequenceTracks
{
    private static ResourceModule? s_module;

    public static ResourceModule Module =>
        s_module ??= new ResourceModule("animation.sequence", () => Register(), null);

    /// Idempotent; call before reading a sequence that may hold one.
    public static void Register()
    {
        SequenceTracks.RegisterTypes();
        SequenceTracks.Register<ClipSequenceTrack>();
    }
}
