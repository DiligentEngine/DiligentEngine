using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Sequencing;

/// What a play reports, for whoever started it to pass on (as entity events, or on the run's
/// event bus).
public interface ISequenceListener
{
    /// An event key was passed. <paramref name="target"/> is the event track's entity,
    /// unassigned when the track is bound to no one.
    void OnSequenceEvent(EntityHandle target, string name, string value);

    /// The playhead reached the hold marker <paramref name="marker"/> and stopped there.
    void OnSequenceHeld(string marker);

    /// The playhead reached the end (not on a stop).
    void OnSequenceFinished();
}

/// One step of a play, as each track sees it. Events fire for keys in (PreviousTime, Time]; a
/// play's first step, and the step after a loop wraps, start before 0 so a key at 0 fires.
public struct SequenceStep
{
    public float Time;
    public float PreviousTime;

    /// The playhead moved without playing what lies between (a seek, a scrub): nothing in between
    /// fires.
    public bool Jumped;

    /// The editor posing the scene: tracks apply their values but send no events and start no
    /// sounds.
    public bool Preview;
}

/// One track's work in one play: made when the play begins, told each step, released when the
/// play ends, and DISPOSED when the play lets go of it.
///
/// Disposable because the Beef had a destructor: a runner holding something outside the scene (a
/// nested sequence's resource hold, a voice) gave it back there, and the play deleted every
/// runner whether it had released them or not. Dispose is that destructor, and the play calls it
/// wherever the Beef deleted.
public abstract class SequenceTrackRunner : IDisposable
{
    /// Asked at the runner's hold time and each step after: whether its hold still stands. The
    /// play goes on once it answers false, or when the play is resumed.
    public virtual bool IsHolding => false;

    public abstract void Evaluate(SequenceStep sequenceStep);

    /// The play ended or stopped: let go of what this runner holds (a voice, an override).
    /// <paramref name="restore"/>: also put back every value it changed, as it was before its
    /// first change.
    public abstract void Release(bool restore);

    /// The play was paused or resumed (not held: at a hold the playhead waits while what plays, a
    /// line of dialogue, carries on). Most runners have nothing that runs on its own between
    /// steps; a sound's voice does.
    public virtual void SetPaused(bool paused)
    {
    }

    /// The first time in (after, upTo] at which this runner holds the play (a line of dialogue
    /// shown until it is read), or a negative time for none. The play stops there, as at a hold
    /// marker, once the step to it has been applied.
    public virtual float HoldTime(float after, float upTo) => -1.0f;

    /// Lets go of what this runner holds outside the scene, whether or not it was released. A
    /// runner with nothing of its own needs nothing here.
    ///
    /// No finalizer and no `Dispose(bool)`: a runner holds managed things (a resource hold, a
    /// nested play), never an unmanaged handle, so the pattern CA1816 asks for would be
    /// ceremony over nothing. SuppressFinalize is here because the rule is right about derived
    /// types: one that ever does introduce a finalizer gets the suppression for free.
    public virtual void Dispose() => GC.SuppressFinalize(this);
}

/// What a track is given to begin in a play.
public struct SequenceTrackContext
{
    /// BORROWED.
    public Scene? Scene;

    /// The track's bound entity; unassigned when it is bound to no one.
    public EntityHandle Entity;

    /// BORROWED; may be null: nothing is reported.
    public ISequenceListener? Listener;

    /// BORROWED: the play the track runs in (its cast, the plays it is nested in).
    public SequencePlay? Play;
}

/// What the track kinds' key edits share. A kind's keys are its own type, so the move sorts their
/// times and says the order; the kind puts its keys in it.
public static class SequenceKeys
{
    /// The keys at <paramref name="indices"/> of keys timed <paramref name="times"/> (sorted)
    /// moved by <paramref name="delta"/>, never before 0, then sorted again (a moved key keeps
    /// its place among equals): <paramref name="times"/> becomes the new times in order,
    /// <paramref name="order"/> the old index of the key now at each place, and
    /// <paramref name="moved"/> each moved key's new index, in the order of
    /// <paramref name="indices"/>.
    public static void MoveInTime(List<float> times, ReadOnlySpan<int> indices, float delta,
        List<int> order, List<int> moved)
    {
        ArgumentNullException.ThrowIfNull(times);
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(moved);

        order.Clear();
        for (int i = 0; i < times.Count; i++)
        {
            order.Add(i);
            foreach (int at in indices)
            {
                if (at == i)
                {
                    times[i] = System.Math.Max(0.0f, times[i] + delta);
                }
            }
        }

        // Insertion sort: stable, and the keys are few.
        for (int i = 1; i < order.Count; i++)
        {
            int index = order[i];
            int j = i;
            while ((j > 0) && (times[order[j - 1]] > times[index]))
            {
                order[j] = order[j - 1];
                j--;
            }

            order[j] = index;
        }

        List<float> sorted = new List<float>(times.Count);
        foreach (int index in order)
        {
            sorted.Add(times[index]);
        }

        times.Clear();
        times.AddRange(sorted);

        moved.Clear();
        foreach (int at in indices)
        {
            for (int i = 0; i < order.Count; i++)
            {
                if (order[i] == at)
                {
                    moved.Add(i);
                }
            }
        }
    }

    /// <paramref name="keys"/> put in <paramref name="order"/> (the old index of the key at each
    /// place).
    public static void Reorder<T>(List<T> keys, List<int> order)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(order);

        List<T> old = [.. keys];
        for (int i = 0; i < order.Count; i++)
        {
            keys[i] = old[order[i]];
        }
    }

    /// Whether <paramref name="index"/> is among <paramref name="indices"/>.
    public static bool Contains(ReadOnlySpan<int> indices, int index)
    {
        foreach (int at in indices)
        {
            if (at == index)
            {
                return true;
            }
        }

        return false;
    }

    /// The index of the key at <paramref name="time"/> among <paramref name="times"/>; -1 when
    /// none.
    public static int IndexAt(List<float> times, float time)
    {
        ArgumentNullException.ThrowIfNull(times);

        for (int i = 0; i < times.Count; i++)
        {
            if (System.Math.Abs(times[i] - time) < 1e-5f)
            {
                return i;
            }
        }

        return -1;
    }
}

/// The base of every track kind. What an author sets on a track shows in the editor's inspector:
/// its name and muted flag here, a kind's own fields after them (reflected); the binding is the
/// panel's. A kind adds its keys or sections, serializes them after the base's fields, and makes
/// a runner for each play. A kind is registered (SequenceTracks.Register), so a sequence holding
/// it reads and whatever lists the kinds (the editor's add-track menu) finds it, with no list
/// anywhere to edit.
[Reflect]
public abstract class SequenceTrack : ISerializable
{
    // FIELDS, not properties: the editor's sequence inspector lists a track's rows by
    // reflecting them (FieldPropertySource reads fields), as the Beef's declarations were.

    /// Shown in the editor.
    [DisplayName("Name")]
    public string Name = string.Empty;

    /// Index into the sequence's bindings; -1: bound to no one.
    [Hidden]
    public int Binding = -1;

    [DisplayName("Muted")]
    public bool Muted;

    /// The time of the track's last key or the end of its last section.
    public abstract float Duration { get; }

    /// When the track runs within a step, lower first: properties, then what reads them
    /// (animation, cameras), events last.
    public virtual int Order => 0;

    /// Whether the track does nothing without an entity (a property track whose source needs
    /// one); an event track reports to the play instead.
    public virtual bool NeedsBinding => true;

    // === Editing, whatever the kind (the editor's panel and its tools) ===
    // A kind shows what it holds as key channels (a property's x, y and z; an event track's
    // events; a fade's amount) or as sections (a clip, a sound, a shot). Keys stay sorted by time
    // in each channel; a move says where each moved key went. A kind holding neither keeps the
    // defaults.

    public virtual int KeyChannelCount => 0;

    public virtual int SectionCount => 0;

    /// The track's runner for one play, OWNED by the caller; null when it has nothing to do there
    /// (a warning says why when that is a fault).
    public abstract SequenceTrackRunner? Begin(SequenceTrackContext context);

    /// Binds the assets the track refers to (a clip, a sound, a nested sequence), after a
    /// sequence is loaded.
    public virtual void ResolveResources(ResourceManager manager)
    {
    }

    /// The channel's name under the track ("x", "events", "amount").
    public virtual string GetKeyChannelName(int channel) => string.Empty;

    /// Its key times, sorted, into <paramref name="outTimes"/> (emptied first).
    public virtual void GetKeyTimes(int channel, List<float> outTimes)
    {
        ArgumentNullException.ThrowIfNull(outTimes);

        outTimes.Clear();
    }

    /// Moves the keys at <paramref name="keys"/> (indices in the channel) by
    /// <paramref name="delta"/> seconds, never before 0, sorts the channel again and fills
    /// <paramref name="moved"/> with each one's new index, in order.
    public virtual void MoveKeys(int channel, ReadOnlySpan<int> keys, float delta,
        List<int> moved)
    {
        ArgumentNullException.ThrowIfNull(moved);

        moved.Clear();
    }

    public virtual void DeleteKeys(int channel, ReadOnlySpan<int> keys)
    {
    }

    /// Adds a key at <paramref name="time"/> holding the channel's value there (or a new key's
    /// default); its index, or -1 when the channel takes none.
    public virtual int InsertKey(int channel, float time) => -1;

    /// The channel's keys as a curve, when they are one (a property's part, a fade's amount): the
    /// editor's curve view edits it. BORROWED; null otherwise.
    public virtual Curve? KeyCurve(int channel) => null;

    /// The key `key` of `channel` as an object whose shown fields describe it (an event's name and
    /// value), for a tool or an inspector to read and set by name. BORROWED; null when a key is
    /// only its time and its curve's value.
    public virtual object? KeyFields(int channel, int key) => null;

    /// The rotation a key holds, when its channel keys rotations a curve cannot (a property
    /// track's Quaternion). False otherwise.
    public virtual bool TryGetKeyRotation(int channel, int key, out Quaternion rotation)
    {
        rotation = Quaternion.Identity;
        return false;
    }

    /// Sets the rotation `key` holds; false when its channel keys no rotations.
    public virtual bool SetKeyRotation(int channel, int key, Quaternion rotation) => false;

    /// The section's span, and what its bar says.
    public virtual void GetSection(int index, out float start, out float length,
        out string label)
    {
        start = 0.0f;
        length = 0.0f;
        label = string.Empty;
    }

    /// Sets the section's span. A start moved later trims what it plays from (a clip's or a
    /// sound's offset moves with it), so what plays stays where it was.
    public virtual void SetSection(int index, float start, float length)
    {
    }

    public virtual void RemoveSection(int index)
    {
    }

    /// Adds a section at <paramref name="time"/> (what it plays is chosen in the inspector); its
    /// index, or -1 when the kind takes no more.
    public virtual int AddSection(float time) => -1;

    public virtual void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        string name = Name;
        Serializing.Serialize(ar, "name", ref name);
        Name = name;
        int binding = Binding;
        SerializeValue(ar, "binding", ref binding);
        Binding = binding;
        bool muted = Muted;
        SerializeValue(ar, "muted", ref muted);
        Muted = muted;
    }

    /// Reads the track as saved one data version back (the sequence asset's legacy reader); a
    /// kind whose fields did not change reads them as now.
    public virtual void ReadPreviousLayout(ISerializer ar) => Serialize(ar);
}

/// A track whose kind this build cannot make, its plugin not loaded: kept as it was read and
/// written back unchanged, so the sequence loses nothing. It plays nothing. A sequence read again
/// once its plugin is loaded has the track as its own kind.
[DisplayName("Track of a plugin not loaded")]
[Reflect]
public sealed class KeptSequenceTrack : SequenceTrack
{
    public static ulong TypeId { get; } =
        Core.Serialization.TypeId.Of("Diligent.Sequencing.KeptSequenceTrack");

    /// The type name it was written under.
    [Hidden]
    public string Kind = string.Empty;

    /// <see cref="Fields"/> came from a text format (XML elements), else binary bytes.
    [Hidden]
    public bool Text;

    /// Everything after its type name, verbatim.
    [Hidden]
    public List<byte> Fields = [];

    public override float Duration => 0.0f;

    public override bool NeedsBinding => false;

    public override SequenceTrackRunner? Begin(SequenceTrackContext context) => null;

    /// Its own form, for a format other than the one its fields came from (the editor's binary
    /// undo of a sequence read as text): the kind, the format and the fields as bytes.
    public override void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        string kind = Kind;
        Serializing.Serialize(ar, "kind", ref kind);
        Kind = kind;
        bool text = Text;
        SerializeValue(ar, "text", ref text);
        Text = text;
        ar.Key("fields");
        SerializeList(ar, Fields);
    }
}

/// Evaluation orders of the kinds here; a domain's kind picks its own between them.
public static class SequenceTrackOrder
{
    public const int Property = 0;
    public const int Event = 1000;
}
