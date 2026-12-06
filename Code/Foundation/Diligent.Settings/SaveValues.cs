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

    public int Count => m_entries.Count;

    public Entry this[int index] => m_entries[index];

    /// Makes the section loadable by its type name. Safe to call again.
    public static void Register(SerializableRegistry? registry = null)
    {
        SerializableRegistry target = registry ?? GlobalSerializableRegistry.Current;
        target.Register(TypeId.Of("Diligent.Settings.SaveValues"), () => new SaveValues());
    }

    public bool Has(string key) => Find(key) != null;

    // Each setter answers whether the stored value changed (a new key, another kind or another
    // value), which is what tells the owner the file needs writing.

    public bool SetBool(string key, bool value)
    {
        Entry entry = Slot(key, out bool inserted);
        bool changed = inserted || (entry.Kind != SaveValueKind.Bool)
            || (entry.BoolValue != value);
        Reset(entry, SaveValueKind.Bool);
        entry.BoolValue = value;
        return changed;
    }

    public bool SetInt(string key, int value)
    {
        Entry entry = Slot(key, out bool inserted);
        bool changed = inserted || (entry.Kind != SaveValueKind.Int)
            || (entry.IntValue != value);
        Reset(entry, SaveValueKind.Int);
        entry.IntValue = value;
        return changed;
    }

    public bool SetFloat(string key, float value)
    {
        Entry entry = Slot(key, out bool inserted);
        bool changed = inserted || (entry.Kind != SaveValueKind.Float)
            || (entry.FloatValue != value);
        Reset(entry, SaveValueKind.Float);
        entry.FloatValue = value;
        return changed;
    }

    public bool SetText(string key, string value)
    {
        Entry entry = Slot(key, out bool inserted);
        bool changed = inserted || (entry.Kind != SaveValueKind.Text)
            || !string.Equals(entry.TextValue, value, StringComparison.Ordinal);
        Reset(entry, SaveValueKind.Text);
        entry.TextValue = value;
        return changed;
    }

    public bool SetFloats(string key, ReadOnlySpan<float> values)
    {
        Entry entry = Slot(key, out bool inserted);
        bool changed = inserted || (entry.Kind != SaveValueKind.Floats)
            || (entry.FloatsValue.Count != values.Length);
        for (int i = 0; !changed && (i < values.Length); i++)
        {
            changed = entry.FloatsValue[i] != values[i];
        }

        Reset(entry, SaveValueKind.Floats);
        foreach (float value in values)
        {
            entry.FloatsValue.Add(value);
        }

        return changed;
    }

    // A value read as another kind than it was written answers the fallback, except that an int
    // reads as a float: a whole number is still a number.

    public bool GetBool(string key, bool fallback)
    {
        Entry? entry = Find(key);
        return ((entry != null) && (entry.Kind == SaveValueKind.Bool))
            ? entry.BoolValue
            : fallback;
    }

    public int GetInt(string key, int fallback)
    {
        Entry? entry = Find(key);
        return ((entry != null) && (entry.Kind == SaveValueKind.Int))
            ? entry.IntValue
            : fallback;
    }

    public float GetFloat(string key, float fallback)
    {
        Entry? entry = Find(key);
        if (entry == null)
        {
            return fallback;
        }

        if (entry.Kind == SaveValueKind.Float)
        {
            return entry.FloatValue;
        }

        return (entry.Kind == SaveValueKind.Int) ? entry.IntValue : fallback;
    }

    /// The text, or the fallback when there is none.
    public string GetText(string key, string fallback)
    {
        Entry? entry = Find(key);
        return ((entry != null) && (entry.Kind == SaveValueKind.Text))
            ? entry.TextValue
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
        if ((entry == null) || (entry.Kind != SaveValueKind.Floats))
        {
            return false;
        }

        outValues.AddRange(entry.FloatsValue);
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
            return true;
        }

        return false;
    }

    /// Answers whether there was anything to clear.
    public bool Clear()
    {
        bool had = m_entries.Count != 0;
        m_entries.Clear();
        return had;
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
            string kind = KindNames[(int)entry.Kind];
            ar.BeginObject();

            string key = entry.Key;
            Serializing.Serialize(ar, "key", ref key);
            entry.Key = key;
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

                entry.Kind = read;
            }

            switch (entry.Kind)
            {
                case SaveValueKind.Bool:
                    SerializeValue(ar, "value", ref entry.BoolValue);
                    break;
                case SaveValueKind.Int:
                    SerializeValue(ar, "value", ref entry.IntValue);
                    break;
                case SaveValueKind.Float:
                    SerializeValue(ar, "value", ref entry.FloatValue);
                    break;
                case SaveValueKind.Text:
                {
                    string text = entry.TextValue;
                    Serializing.Serialize(ar, "value", ref text);
                    entry.TextValue = text;
                    break;
                }

                case SaveValueKind.Floats:
                    ar.Key("value");
                    SerializeList(ar, entry.FloatsValue);
                    break;
                default:
                    break;
            }

            ar.EndObject();

            if (!writing)
            {
                // A file edited by hand may be out of order or repeat a key: insert in order, the
                // later value winning.
                int at = LowerBound(entry.Key);
                if ((at < m_entries.Count)
                    && string.Equals(m_entries[at].Key, entry.Key, StringComparison.Ordinal))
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
        entry.Kind = kind;
        entry.BoolValue = false;
        entry.IntValue = 0;
        entry.FloatValue = 0.0f;
        entry.TextValue = string.Empty;
        entry.FloatsValue.Clear();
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
            m_entries.Insert(at, new Entry { Key = key });
        }

        return m_entries[at];
    }

    public sealed class Entry
    {
        public string Key = string.Empty;
        public SaveValueKind Kind = SaveValueKind.Int;
        public bool BoolValue;
        public int IntValue;
        public float FloatValue;
        public string TextValue = string.Empty;

        public List<float> FloatsValue { get; } = [];
    }
}
