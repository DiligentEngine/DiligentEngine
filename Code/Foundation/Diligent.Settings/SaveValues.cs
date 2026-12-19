using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Settings;

public enum SaveValueKind : byte
{
    Bool,
    Int,
    Float,
    Text,

    /// A list of numbers, set and read whole (a recorded run).
    Floats,
}

/// A settings section whose fields are not known ahead: a game's saved values (a best time, a high
/// score, an unlocked level, its own options), each a key and a typed value.
///
/// A save file is then an ordinary settings file holding one SaveValues section, with the store's
/// envelope and unknown section passthrough. Kept sorted by key, so a saved file reads (and diffs)
/// the same way every time.
public sealed class SaveValues : ISerializable
{
    /// Kinds are written by name, so a save file reads in a text editor and a kind added later
    /// does not renumber the others.
    private static readonly string[] KindNames = ["bool", "int", "float", "text", "floats"];

    private readonly List<Entry> m_entries = [];

    /// Told of every change a setter makes, by its key, so the file holding these values is written
    /// and knows which values this run changed: the owner's (SaveFile's), and nothing else needs to
    /// remember to.
    private Action<string>? m_onChanged;

    public int Count => m_entries.Count;

    public Entry this[int index] => m_entries[index];

    /// Makes the section loadable by its type name. Safe to call again.
    public static void Register(SerializableRegistry? registry = null)
    {
        SerializableRegistry target = registry ?? GlobalSerializableRegistry.Current;
        target.Register(TypeId.Of("Diligent.Settings.SaveValues"), () => new SaveValues());
    }

    /// What a change calls with the changed key (the owner marking its file); null for none.
    /// Replaces any earlier one.
    public void SetOnChanged(Action<string>? onChanged) => m_onChanged = onChanged;

    public bool Has(string key) => Find(key) != null;

    // Each setter answers whether the stored value changed (a new key, another kind or another
    // value), and tells the owner when it did (SetOnChanged).

    public bool SetBool(string key, bool value)
    {
        Entry entry = Slot(key, out bool inserted);
        bool changed = inserted || (entry.m_kind != SaveValueKind.Bool)
            || (entry.m_bool != value);
        Reset(entry, SaveValueKind.Bool);
        entry.m_bool = value;
        return Report(changed, key);
    }

    public bool SetInt(string key, int value)
    {
        Entry entry = Slot(key, out bool inserted);
        bool changed = inserted || (entry.m_kind != SaveValueKind.Int)
            || (entry.m_int != value);
        Reset(entry, SaveValueKind.Int);
        entry.m_int = value;
        return Report(changed, key);
    }

    public bool SetFloat(string key, float value)
    {
        Entry entry = Slot(key, out bool inserted);
        bool changed = inserted || (entry.m_kind != SaveValueKind.Float)
            || (entry.m_float != value);
        Reset(entry, SaveValueKind.Float);
        entry.m_float = value;
        return Report(changed, key);
    }

    public bool SetText(string key, string value)
    {
        Entry entry = Slot(key, out bool inserted);
        bool changed = inserted || (entry.m_kind != SaveValueKind.Text)
            || !string.Equals(entry.m_text, value, StringComparison.Ordinal);
        Reset(entry, SaveValueKind.Text);
        entry.m_text = value;
        return Report(changed, key);
    }

    public bool SetFloats(string key, ReadOnlySpan<float> values)
    {
        Entry entry = Slot(key, out bool inserted);
        bool changed = inserted || (entry.m_kind != SaveValueKind.Floats)
            || (entry.m_floats.Count != values.Length);
        for (int i = 0; !changed && (i < values.Length); i++)
        {
            changed = entry.m_floats[i] != values[i];
        }

        Reset(entry, SaveValueKind.Floats);
        foreach (float value in values)
        {
            entry.m_floats.Add(value);
        }

        return Report(changed, key);
    }

    // A value read as another kind than it was written answers the fallback, except that an int
    // reads as a float: a whole number is still a number.

    public bool GetBool(string key, bool fallback)
    {
        Entry? entry = Find(key);
        return ((entry != null) && (entry.m_kind == SaveValueKind.Bool))
            ? entry.m_bool
            : fallback;
    }

    public int GetInt(string key, int fallback)
    {
        Entry? entry = Find(key);
        return ((entry != null) && (entry.m_kind == SaveValueKind.Int))
            ? entry.m_int
            : fallback;
    }

    public float GetFloat(string key, float fallback)
    {
        Entry? entry = Find(key);
        if (entry == null)
        {
            return fallback;
        }

        if (entry.m_kind == SaveValueKind.Float)
        {
            return entry.m_float;
        }

        return (entry.m_kind == SaveValueKind.Int) ? entry.m_int : fallback;
    }

    /// The text, or the fallback when there is none.
    public string GetText(string key, string fallback)
    {
        Entry? entry = Find(key);
        return ((entry != null) && (entry.m_kind == SaveValueKind.Text))
            ? entry.m_text
            : fallback;
    }

    /// The list into outValues (cleared first), answering whether there was one: false, the list
    /// left empty, when the key is absent or holds another kind. A list is not a number to
    /// GetFloat.
    public bool GetFloats(string key, List<float> outValues)
    {
        ArgumentNullException.ThrowIfNull(outValues);

        outValues.Clear();
        Entry? entry = Find(key);
        if ((entry == null) || (entry.m_kind != SaveValueKind.Floats))
        {
            return false;
        }

        outValues.AddRange(entry.m_floats);
        return true;
    }

    /// Answers whether there was a value to remove.
    public bool Remove(string key)
    {
        int at = LowerBound(key);
        if ((at < m_entries.Count)
            && string.Equals(m_entries[at].Key, key, StringComparison.Ordinal))
        {
            m_entries.RemoveAt(at);
            return Report(true, key);
        }

        return false;
    }

    /// Answers whether there was anything to clear.
    public bool Clear()
    {
        bool had = m_entries.Count != 0;
        List<Entry> removed = [.. m_entries];
        m_entries.Clear();
        foreach (Entry entry in removed)
        {
            _ = Report(true, entry.m_key);
        }

        return had;
    }

    /// Makes `key` what it is in `from`: its value copied, or removed when `from` has none. Answers
    /// whether this changed. How two copies' stores meet: each copy's changed values over the
    /// other's.
    public bool SetFrom(SaveValues from, string key)
    {
        ArgumentNullException.ThrowIfNull(from);
        if (ReferenceEquals(from, this))
        {
            return false;
        }

        Entry? source = from.Find(key);
        if (source == null)
        {
            return Remove(key);
        }

        return source.m_kind switch
        {
            SaveValueKind.Bool => SetBool(key, source.m_bool),
            SaveValueKind.Int => SetInt(key, source.m_int),
            SaveValueKind.Float => SetFloat(key, source.m_float),
            SaveValueKind.Text => SetText(key, source.m_text),
            _ => SetFloats(key, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(source.m_floats)),
        };
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        bool writing = ar.Mode == SerializeMode.Write;
        uint count = writing ? (uint)m_entries.Count : 0;
        ar.Key("values");
        ar.BeginArray(ref count);
        if (!writing)
        {
            m_entries.Clear();
        }

        for (uint i = 0; i < count; i++)
        {
            Entry entry = writing ? m_entries[(int)i] : new Entry();
            string kind = KindNames[(int)entry.m_kind];
            ar.BeginObject();

            string key = entry.m_key;
            Serializing.Serialize(ar, "key", ref key);
            entry.m_key = key;
            Serializing.Serialize(ar, "kind", ref kind);

            if (!writing)
            {
                if (!KindFromName(kind, out SaveValueKind read))
                {
                    // A kind this build does not know (a newer build wrote it): that value is
                    // skipped, the rest of the save still reads, and the next write drops it.
                    // Exact in a keyed format (a save file is XML), which reads the next entry by
                    // its own key; a positional payload cannot size a value it does not know.
                    ar.EndObject();
                    continue;
                }

                entry.m_kind = read;
            }

            switch (entry.m_kind)
            {
                case SaveValueKind.Bool:
                    SerializeValue(ar, "value", ref entry.m_bool);
                    break;
                case SaveValueKind.Int:
                    SerializeValue(ar, "value", ref entry.m_int);
                    break;
                case SaveValueKind.Float:
                    SerializeValue(ar, "value", ref entry.m_float);
                    break;
                case SaveValueKind.Text:
                {
                    string text = entry.m_text;
                    Serializing.Serialize(ar, "value", ref text);
                    entry.m_text = text;
                    break;
                }

                case SaveValueKind.Floats:
                    ar.Key("value");
                    SerializeList(ar, entry.m_floats);
                    break;
                default:
                    break;
            }

            ar.EndObject();

            if (!writing)
            {
                // A file edited by hand may be out of order or repeat a key: insert in order, the
                // later value winning.
                int at = LowerBound(entry.m_key);
                if ((at < m_entries.Count)
                    && string.Equals(m_entries[at].Key, entry.m_key, StringComparison.Ordinal))
                {
                    m_entries[at] = entry;
                }
                else
                {
                    m_entries.Insert(at, entry);
                }
            }
        }

        ar.EndArray();
    }

    private static bool KindFromName(string name, out SaveValueKind kind)
    {
        for (int i = 0; i < KindNames.Length; i++)
        {
            if (string.Equals(KindNames[i], name, StringComparison.Ordinal))
            {
                kind = (SaveValueKind)i;
                return true;
            }
        }

        kind = SaveValueKind.Int;
        return false;
    }

    private static void Reset(Entry entry, SaveValueKind kind)
    {
        entry.m_kind = kind;
        entry.m_bool = false;
        entry.m_int = 0;
        entry.m_float = 0.0f;
        entry.m_text = string.Empty;
        entry.m_floats.Clear();
    }

    private bool Report(bool changed, string key)
    {
        if (changed)
        {
            m_onChanged?.Invoke(key);
        }

        return changed;
    }

    private int LowerBound(string key)
    {
        int low = 0;
        int high = m_entries.Count;
        while (low < high)
        {
            int mid = low + ((high - low) / 2);
            if (string.CompareOrdinal(m_entries[mid].Key, key) < 0)
            {
                low = mid + 1;
            }
            else
            {
                high = mid;
            }
        }

        return low;
    }

    private Entry? Find(string key)
    {
        int at = LowerBound(key);
        return ((at < m_entries.Count)
            && string.Equals(m_entries[at].Key, key, StringComparison.Ordinal))
            ? m_entries[at]
            : null;
    }

    /// The entry for key, inserted in order when new (inserted says which).
    private Entry Slot(string key, out bool inserted)
    {
        int at = LowerBound(key);
        inserted = !((at < m_entries.Count)
            && string.Equals(m_entries[at].Key, key, StringComparison.Ordinal));
        if (inserted)
        {
            m_entries.Insert(at, new Entry { m_key = key });
        }

        return m_entries[at];
    }

    /// One saved value. Read-only outside the section, so every change goes through a setter, which
    /// reports it.
    public sealed class Entry
    {
        internal string m_key = string.Empty;
        internal SaveValueKind m_kind = SaveValueKind.Int;
        internal bool m_bool;
        internal int m_int;
        internal float m_float;
        internal string m_text = string.Empty;
        internal readonly List<float> m_floats = [];

        public string Key => m_key;

        public SaveValueKind Kind => m_kind;

        public bool BoolValue => m_bool;

        public int IntValue => m_int;

        public float FloatValue => m_float;

        public string TextValue => m_text;

        public IReadOnlyList<float> FloatsValue => m_floats;
    }
}
