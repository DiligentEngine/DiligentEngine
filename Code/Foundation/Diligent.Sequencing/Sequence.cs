using System;
using System.Collections.Generic;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Sequencing;

/// A named point on a sequence's timeline. A hold stops the playhead there until the play is
/// resumed (a line of dialogue waiting for a press).
public sealed class SequenceMarker
{
    public SequenceMarker()
    {
    }

    public SequenceMarker(float time, string name, bool hold)
    {
        Time = time;
        Name = name;
        Hold = hold;
    }

    public float Time { get; set; }

    public string Name { get; set; } = string.Empty;

    public bool Hold { get; set; }
}

/// One name in a sequence's cast ("Mentor", "Camera"). Whoever starts a play fills it with an
/// entity; tracks refer to it by its index.
public sealed class SequenceBinding
{
    public SequenceBinding()
    {
    }

    public SequenceBinding(string name)
    {
        Name = name;
    }

    public string Name { get; set; } = string.Empty;
}

/// A timeline that drives several entities at once: tracks of keys or sections, each bound by
/// name to one of the sequence's cast, and markers, some of which hold the playhead until the game
/// says go on. Authored or cooked; shared, unchanged, by every play of it.
public sealed class Sequence
{
    public float Duration { get; set; }

    /// The editor's snapping and display only; evaluation is continuous.
    public float FrameRate { get; set; } = 30.0f;

    public List<SequenceBinding> Bindings { get; } = [];

    public List<SequenceTrack> Tracks { get; } = [];

    /// By time.
    public List<SequenceMarker> Markers { get; } = [];

    /// The binding named <paramref name="name"/>, or -1.
    public int FindBinding(string name)
    {
        for (int i = 0; i < Bindings.Count; i++)
        {
            if (string.Equals(Bindings[i].Name, name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// The longest of its tracks and its last marker.
    public float ComputeDuration()
    {
        float d = 0.0f;
        foreach (SequenceTrack track in Tracks)
        {
            if (track != null)
            {
                d = System.Math.Max(d, track.Duration);
            }
        }

        foreach (SequenceMarker marker in Markers)
        {
            d = System.Math.Max(d, marker.Time);
        }

        return d;
    }

    /// Reads or writes the sequence: its duration, frame rate, bindings, markers, and each track
    /// as its kind's type name followed by its fields, in a region of their own. A track of a kind
    /// this build cannot make is read as a KeptSequenceTrack and written back as it came.
    /// <paramref name="previousLayout"/> reads a sequence saved one data version back (each track
    /// through ReadPreviousLayout): the sequence asset's legacy reader.
    public void Serialize(ISerializer ar, bool previousLayout = false)
    {
        ArgumentNullException.ThrowIfNull(ar);

        bool reading = ar.Mode == SerializeMode.Read;
        float duration = Duration;
        SerializeValue(ar, "duration", ref duration);
        Duration = duration;
        float frameRate = FrameRate;
        SerializeValue(ar, "frameRate", ref frameRate);
        FrameRate = frameRate;

        List<string> bindingNames = [];
        List<float> markerTime = [];
        List<string> markerName = [];
        List<byte> markerHold = [];
        if (!reading)
        {
            foreach (SequenceBinding binding in Bindings)
            {
                bindingNames.Add(binding.Name);
            }

            foreach (SequenceMarker marker in Markers)
            {
                markerTime.Add(marker.Time);
                markerName.Add(marker.Name);
                markerHold.Add(marker.Hold ? (byte)1 : (byte)0);
            }
        }

        ar.Key("bindings");
        SerializeList(ar, bindingNames);
        ar.Key("markerTime");
        SerializeList(ar, markerTime);
        ar.Key("markerName");
        SerializeList(ar, markerName);
        ar.Key("markerHold");
        SerializeList(ar, markerHold);
        if (reading)
        {
            Bindings.Clear();
            foreach (string name in bindingNames)
            {
                Bindings.Add(new SequenceBinding(name));
            }

            Markers.Clear();
            int markers = System.Math.Min(markerTime.Count, System.Math.Min(markerName.Count,
                markerHold.Count));
            for (int i = 0; i < markers; i++)
            {
                Markers.Add(new SequenceMarker(markerTime[i], markerName[i],
                    markerHold[i] != 0));
            }
        }

        uint count = reading ? 0 : (uint)Tracks.Count;
        ar.Key("tracks");
        ar.BeginArray(ref count);
        if (reading)
        {
            Tracks.Clear();
        }

        for (uint i = 0; i < count; i++)
        {
            ar.BeginObject();
            SequenceTrack? track = reading ? null : Tracks[(int)i];
            // A kept track goes back as it came in the format it came from; in another it writes
            // its own form.
            KeptSequenceTrack? kept = reading ? null : (track as KeptSequenceTrack);
            bool verbatim = (kept != null) && (kept.Text == ar.IsText);
            string typeName = string.Empty;
            if (verbatim)
            {
                typeName = kept!.Kind;
            }
            else if (!reading)
            {
                typeName = track!.GetType().FullName ?? string.Empty;
            }

            Serializing.Serialize(ar, "type", ref typeName);
            // The fields in a region of their own, so a reader without the kind can keep them.
            ar.BeginFramedRegion();
            if (reading)
            {
                track = MakeTrack(TypeId.Of(typeName));
                if (track == null)
                {
                    // Made as every track is, through the registry (RegisterTypes adds it).
                    if ((MakeTrack(KeptSequenceTrack.TypeId) is not KeptSequenceTrack unknown)
                        || !ar.RawRemainder(unknown.Fields))
                    {
                        // A format that cannot keep a region: the fields cannot be skipped, so
                        // the whole payload is refused rather than read out of step.
                        ar.FailPayload(Core.ErrorCode.NotSupported);
                        ar.EndFramedRegion();
                        ar.EndObject();
                        break;
                    }

                    unknown.Kind = typeName;
                    unknown.Text = ar.IsText;
                    track = unknown;
                }
                else if (previousLayout)
                {
                    track.ReadPreviousLayout(ar);
                }
                else
                {
                    track.Serialize(ar);
                }
            }
            else if (verbatim)
            {
                _ = ar.RawRemainder(kept!.Fields);
            }
            else
            {
                track!.Serialize(ar);
            }

            ar.EndFramedRegion();
            ar.EndObject();
            if (reading)
            {
                // A binding index outside the cast is bound to no one.
                if (track!.Binding >= Bindings.Count)
                {
                    track.Binding = -1;
                }

                Tracks.Add(track);
            }
        }

        ar.EndArray();
    }

    /// A track of the kind <paramref name="typeId"/> names; null when the registry cannot make
    /// one. The Beef freed a type that made something other than a track; nothing to free here,
    /// so the cast is the whole of it.
    private static SequenceTrack? MakeTrack(ulong typeId) =>
        GlobalSerializableRegistry.Current.Create(typeId) as SequenceTrack;
}

/// How a play ends when it reaches the end. Its cases reflected, so an inspector and the scene
/// format reference name them.
[Reflect]
public enum SequenceFinish
{
    /// Let go of side effects (camera, sounds, fades); what moved stays where it is.
    Release,

    /// Keep everything as the last frame left it, until Stop.
    Hold,

    /// Put every value back as it was before the play, and let go.
    Restore,
}

/// The track kinds: each registered with the serializable registry (so a sequence that holds it
/// reads) and listed (so the editor's add-track menu offers it). A domain, a plugin or a game adds
/// its own with Register; nothing keeps a list to edit.
public static class SequenceTracks
{
    private static readonly List<Type> s_kinds = [];

    /// Every registered track kind, not KeptSequenceTrack.
    public static ReadOnlySpan<Type> Kinds => System.Runtime.InteropServices
        .CollectionsMarshal.AsSpan(s_kinds);

    /// Registers a track kind. Idempotent.
    ///
    /// The Beef re-registered the READER each time, so a kind whose reader a plugin host took
    /// back read again once the kind registered again. C#'s registry keeps the constructor an id
    /// already holds rather than replacing it, which comes to the same thing: after an Unregister
    /// the id is free, and this puts it back.
    public static void Register<T>()
        where T : SequenceTrack, new()
    {
        Type type = typeof(T);
        if (!s_kinds.Contains(type))
        {
            s_kinds.Add(type);
        }

        GlobalSerializableRegistry.Current.Register(TypeId.Of(type.FullName ?? string.Empty),
            () => new T());
    }

    /// Takes a track kind back (a plugin unloading): out of the list the editor offers, and its
    /// reader out of the registry.
    public static void Unregister<T>()
        where T : SequenceTrack
    {
        Type type = typeof(T);
        _ = s_kinds.Remove(type);
        GlobalSerializableRegistry.Current.Unregister(TypeId.Of(type.FullName ?? string.Empty));
    }

    /// The kinds here: property and event tracks, and the kept track's reader (read back from
    /// its own form; not a kind the editor offers). Idempotent; call before reading a sequence.
    public static void RegisterTypes()
    {
        Register<PropertySequenceTrack>();
        Register<EventSequenceTrack>();
        Register<ShowHideSequenceTrack>();
        Register<LookAtSequenceTrack>();
        Register<ShakeSequenceTrack>();
        GlobalSerializableRegistry.Current.Register(KeptSequenceTrack.TypeId,
            () => new KeptSequenceTrack());
    }

    /// Whether <paramref name="type"/> is a registered track kind.
    public static bool IsRegistered(Type type) => s_kinds.Contains(type);
}
