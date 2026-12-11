using System;

namespace Diligent.Engine.Sequencing;

/// The names a play reports under. As entity events (an owner's, or an event track's actor) a
/// behavior hears them as OnSequenceEvent(name, value), OnSequenceHeld(marker) and
/// OnSequenceFinished(); on the run's bus the same handlers hear them with a SequenceNotice.
public static class SequenceEvents
{
    public const string Event = "sequenceEvent";
    public const string Held = "sequenceHeld";
    public const string Finished = "sequenceFinished";

    public const string EventBus = "SequenceEvent";
    public const string HeldBus = "SequenceHeld";
    public const string FinishedBus = "SequenceFinished";
}

/// What a play with no owner reports on the run's bus: which play (its id), which sequence, and the
/// event's own name and value (an event key's; a hold's marker name).
///
/// The Beef INTERNED the name and the value for the life of the process, because they were views of
/// text a script might keep past its handler. A C# string is a reference the collector keeps alive,
/// so the interning table (its `SequenceText`) does not come: the notice carries the strings.
public readonly struct SequenceNotice
{
    public SequenceNotice()
    {
        Name = string.Empty;
        Value = string.Empty;
    }

    public SequenceNotice(int play, Guid sequence, string name, string value)
    {
        Play = play;
        Sequence = sequence;
        Name = name ?? string.Empty;
        Value = value ?? string.Empty;
    }

    /// The play's id, as its SequencePlay's Id answers.
    public int Play { get; }

    /// The sequence asset played.
    public Guid Sequence { get; }

    /// The event's name, or the hold's marker name; empty for the end.
    public string Name { get; }

    /// The event's value; empty for a hold and the end.
    public string Value { get; }
}
