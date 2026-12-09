using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// A GUI's named values, which markup and scripts bind to. Each name is an observable value, so a
// binding that reads `score` follows it with no subscription; a name read before it is set is
// still followed, and takes its first value when one arrives.
//
// THE VALUES ARE PLAIN OBJECTS, where the Beef used corlib's System.Variant, and most of this
// file's comment went with that. The Beef had to say that a Variant is a bitwise value, so a copy
// shares an owned buffer with the one it came from; that text is COPIED into the model; that a
// read hands out a borrowed view; that a conversion returns a Variant the caller disposes; and
// that a value wider than a pointer is a buffer whoever creates it disposes. None of that applies
// to an object reference: a string and a boxed value are immutable, so a read IS the value and a
// write cannot be undone from outside.
//
// A node is a value too, held weakly by its Node.ElementRef, so the value reads as no node once
// the node is gone. The Beef also kept a reference on the element table while it held one, and
// that half is the collector's.

/// A GUI's named values. Shared by its context and every binding to it.
public partial class DataModel
{
    private readonly List<Entry> m_entries = [];

    /// The value named `name`, or null when unset; a read a binding records, set or not.
    public object? Get(ReadOnlySpan<char> name)
    {
        Entry entry = EntryFor(name);
        entry.Changed.Track();
        return entry.Value;
    }

    /// Sets `name`, which whatever reads it follows; false when it already held that value.
    public bool Set(ReadOnlySpan<char> name, object? value)
    {
        Entry entry = EntryFor(name);
        if (entry.HasValue && GuiValue.AreEqual(entry.Value, value))
        {
            return false;
        }

        entry.Value = value;
        entry.HasValue = true;
        entry.Changed.Notify();
        return true;
    }

    /// The value named `name`, read without a binding following it, as a tween does when it reads
    /// where it starts.
    public object? Peek(ReadOnlySpan<char> name)
    {
        foreach (Entry entry in m_entries)
        {
            if (name.Equals(entry.Name, StringComparison.Ordinal))
            {
                return entry.Value;
            }
        }

        return null;
    }

    /// The tween now moving `name`: a tween starting claims it, so the one before it sees it was
    /// replaced and stops where it is.
    public void ClaimTween(ReadOnlySpan<char> name, ulong owner) =>
        EntryFor(name).TweenOwner = owner;

    /// Which tween claimed `name`, or 0 when none has.
    public ulong TweenOwnerOf(ReadOnlySpan<char> name)
    {
        foreach (Entry entry in m_entries)
        {
            if (name.Equals(entry.Name, StringComparison.Ordinal))
            {
                return entry.TweenOwner;
            }
        }

        return 0;
    }

    public bool Has(ReadOnlySpan<char> name)
    {
        foreach (Entry entry in m_entries)
        {
            if (name.Equals(entry.Name, StringComparison.Ordinal))
            {
                return entry.HasValue;
            }
        }

        return false;
    }

    private Entry EntryFor(ReadOnlySpan<char> name)
    {
        foreach (Entry entry in m_entries)
        {
            if (name.Equals(entry.Name, StringComparison.Ordinal))
            {
                return entry;
            }
        }

        Entry made = new Entry
        {
            Name = new string(name),
        };
        m_entries.Add(made);
        return made;
    }

    private partial class Entry
    {
        public string Name { get; set; } = string.Empty;

        public object? Value { get; set; }

        public bool HasValue { get; set; }

        /// The tween moving it.
        public ulong TweenOwner { get; set; }

        public Observable Changed { get; } = new Observable();
    }
}
