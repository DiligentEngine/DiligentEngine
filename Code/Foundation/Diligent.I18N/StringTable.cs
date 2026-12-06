using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using static Diligent.Core.Hashing;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.I18N;

/// A locale's direction as a table says it, or nothing said.
public enum TextDirection : byte
{
    Unset,
    LeftToRight,
    RightToLeft,
}

/// The authored unit, one resource holding everything about its languages.
///
/// Locales, each with its plural rule and its direction (either may be unset, for a table that
/// only adds texts to a locale another table describes); keys, each plain or plural in all its
/// locales, a cell per locale missing, a text, or a plural entry (a text per category, `other`
/// among them). Mutable, so an editor's grid and an import change it in place; serializable as a
/// versioned payload, the same body an asset's source and its cooked product.
public sealed class StringTable : ISerializable
{
    public const uint DataVersion = 1;

    /// Directions are written by name, so a table reads in a text editor.
    private static readonly string[] DirectionNames = ["", "ltr", "rtl"];

    private readonly List<LocaleInfo> m_locales = [];
    private readonly List<Entry> m_entries = [];

    /// A key's hash to its entry.
    private readonly Dictionary<ulong, int> m_index = [];

    public static ulong TypeId { get; } = Core.Serialization.TypeId.Of("Diligent.I18N.StringTable");

    public int LocaleCount => m_locales.Count;

    public int KeyCount => m_entries.Count;

    /// Makes the table loadable by its type name. Safe to call again.
    public static void Register(SerializableRegistry? registry = null)
    {
        SerializableRegistry target = registry ?? GlobalSerializableRegistry.Current;
        target.Register(TypeId, () => new StringTable());
    }

    // ---- Locales -------------------------------------------------------------------------------

    /// Adds a locale (its id as given; one with a locale's shape); false when it is not shaped as
    /// one or the table has it.
    public bool AddLocale(ReadOnlySpan<char> locale)
    {
        if (!LocaleId.IsShaped(locale) || (FindLocale(locale) >= 0))
        {
            return false;
        }

        LocaleInfo info = new LocaleInfo
        {
            Id = locale.ToString(),
        };

        m_locales.Add(info);
        foreach (Entry entry in m_entries)
        {
            entry.Cells.Add(new Cell());
        }

        return true;
    }

    /// Removes a locale and every text in it; false when the table has none such.
    public bool RemoveLocale(ReadOnlySpan<char> locale)
    {
        int at = FindLocale(locale);
        if (at < 0)
        {
            return false;
        }

        m_locales.RemoveAt(at);
        foreach (Entry entry in m_entries)
        {
            entry.Cells.RemoveAt(at);
        }

        return true;
    }

    public string LocaleAt(int index) => m_locales[index].Id;

    public bool HasLocale(ReadOnlySpan<char> locale) => FindLocale(locale) >= 0;

    /// Sets the locale's plural rule ("one: n = 1; few: ..."); false, with `error`, when the
    /// locale is not the table's or the rule does not parse (the old rule then stays).
    public bool SetPluralRule(ReadOnlySpan<char> locale, ReadOnlySpan<char> rule,
        PluralRuleError? error = null)
    {
        int at = FindLocale(locale);
        if (at < 0)
        {
            if (error != null)
            {
                error.Message = "no such locale in the table";
                error.Position = 0;
            }

            return false;
        }

        if (!m_locales[at].Rule.Parse(rule, error))
        {
            return false;
        }

        m_locales[at].HasRule = true;
        return true;
    }

    /// Leaves the locale's rule unset (another table may give it).
    public void ClearPluralRule(ReadOnlySpan<char> locale)
    {
        int at = FindLocale(locale);
        if (at >= 0)
        {
            m_locales[at].HasRule = false;
        }
    }

    /// The locale's rule, or null when this table sets none.
    public PluralRule? GetPluralRule(ReadOnlySpan<char> locale)
    {
        int at = FindLocale(locale);
        return ((at >= 0) && m_locales[at].HasRule) ? m_locales[at].Rule : null;
    }

    /// Says which way the locale is written (Unset: this table does not say).
    public void SetDirection(ReadOnlySpan<char> locale, TextDirection direction)
    {
        int at = FindLocale(locale);
        if (at >= 0)
        {
            m_locales[at].Direction = direction;
        }
    }

    public TextDirection GetDirection(ReadOnlySpan<char> locale)
    {
        int at = FindLocale(locale);
        return (at >= 0) ? m_locales[at].Direction : TextDirection.Unset;
    }

    // ---- Keys and their texts ------------------------------------------------------------------

    /// Sets a plain key's text in a locale (the locale added when the table lacks it); false when
    /// the key is plural, or the locale has no locale's shape.
    public bool Set(ReadOnlySpan<char> key, ReadOnlySpan<char> locale, ReadOnlySpan<char> text)
    {
        int column = EnsureLocale(locale);
        if (column < 0)
        {
            return false;
        }

        Entry entry = EnsureEntry(key, false);
        if (entry.Plural)
        {
            return false;
        }

        Cell cell = entry.Cells[column];
        cell.Present = true;
        cell.Text = text.ToString();
        return true;
    }

    /// Sets one form of a plural key in a locale; false when the key is plain, or the locale has
    /// no locale's shape.
    public bool SetPlural(ReadOnlySpan<char> key, ReadOnlySpan<char> locale,
        PluralCategory category, ReadOnlySpan<char> text)
    {
        int column = EnsureLocale(locale);
        if (column < 0)
        {
            return false;
        }

        Entry entry = EnsureEntry(key, true);
        if (!entry.Plural)
        {
            return false;
        }

        Cell cell = entry.Cells[column];
        cell.Forms[(int)category] = text.ToString();
        cell.FormsPresent |= (byte)(1 << (int)category);
        return true;
    }

    /// Removes a key (in every locale); false when the table has none such.
    public bool Remove(ReadOnlySpan<char> key)
    {
        int at = FindEntry(key);
        if (at < 0)
        {
            return false;
        }

        m_entries.RemoveAt(at);
        Reindex();
        return true;
    }

    /// Renames a key, its texts (every form) with it; false when `from` is none or `to` is taken.
    public bool RenameKey(ReadOnlySpan<char> from, ReadOnlySpan<char> to)
    {
        int at = FindEntry(from);
        if ((at < 0) || (FindEntry(to) >= 0))
        {
            return false;
        }

        m_entries[at].Key = to.ToString();
        Reindex();
        return true;
    }

    /// Removes a key's text in one locale (the cell missing again).
    public void Clear(ReadOnlySpan<char> key, ReadOnlySpan<char> locale)
    {
        int at = FindEntry(key);
        int column = FindLocale(locale);
        if ((at >= 0) && (column >= 0))
        {
            m_entries[at].Cells[column].Reset();
        }
    }

    public string KeyAt(int index) => m_entries[index].Key;

    public bool HasKey(ReadOnlySpan<char> key) => FindEntry(key) >= 0;

    public bool IsPlural(ReadOnlySpan<char> key)
    {
        int at = FindEntry(key);
        return (at >= 0) && m_entries[at].Plural;
    }

    /// Whether the key has a text in the locale (a plain text, or any plural form).
    public bool HasText(ReadOnlySpan<char> key, ReadOnlySpan<char> locale)
    {
        Cell? cell = FindCell(key, locale);
        return (cell != null) && (cell.Present || (cell.FormsPresent != 0));
    }

    /// The key's text in the locale: a plain key's, a plural key's `other` form; null when
    /// missing.
    public string? Text(ReadOnlySpan<char> key, ReadOnlySpan<char> locale)
    {
        Cell? cell = FindCell(key, locale);
        if (cell == null)
        {
            return null;
        }

        if (cell.Present)
        {
            return cell.Text;
        }

        return cell.Form(PluralCategory.Other);
    }

    /// One form of a plural key in the locale; null when missing (or the key is plain).
    public string? PluralForm(ReadOnlySpan<char> key, ReadOnlySpan<char> locale,
        PluralCategory category)
    {
        Cell? cell = FindCell(key, locale);
        return cell?.Form(category);
    }

    /// The categories a plural key's entry in the locale lacks that the rule uses (`other` always
    /// among those it needs); every used one when the entry is missing.
    public void MissingForms(ReadOnlySpan<char> key, ReadOnlySpan<char> locale, PluralRule? rule,
        List<PluralCategory> outMissing)
    {
        ArgumentNullException.ThrowIfNull(outMissing);

        Cell? cell = FindCell(key, locale);
        for (int i = 0; i < PluralCategories.Count; i++)
        {
            PluralCategory category = (PluralCategory)i;
            bool used = (category == PluralCategory.Other)
                || ((rule != null) && rule.Uses(category));
            if (used && ((cell == null) || ((cell.FormsPresent & (1 << i)) == 0)))
            {
                outMissing.Add(category);
            }
        }
    }

    // ---- The payload ---------------------------------------------------------------------------

    /// The locales (each its id, its plural rule's text when it has one, its direction), then the
    /// keys (each plain or plural, a cell a locale: a text, or the plural forms by category name).
    /// A rule read back that does not parse fails the read.
    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        VersionedPayload.Begin(ar, TypeId, DataVersion);
        bool reading = ar.Mode == SerializeMode.Read;

        uint localeCount = (uint)m_locales.Count;
        ar.Key("locales");
        ar.BeginArray(ref localeCount);
        if (reading)
        {
            m_locales.Clear();
        }

        for (uint i = 0; i < localeCount; i++)
        {
            LocaleInfo locale = reading ? new LocaleInfo() : m_locales[(int)i];
            string rule = locale.Rule.Source;
            string direction = DirectionNames[(int)locale.Direction];
            string id = locale.Id;
            bool hasRule = locale.HasRule;
            ar.BeginObject();
            Serializing.Serialize(ar, "id", ref id);
            SerializeValue(ar, "hasRule", ref hasRule);
            Serializing.Serialize(ar, "rule", ref rule);
            Serializing.Serialize(ar, "direction", ref direction);
            ar.EndObject();
            if (reading)
            {
                locale.Id = id;
                locale.HasRule = hasRule;
                locale.Direction = DirectionNamed(direction);
                if (locale.HasRule && !locale.Rule.Parse(rule))
                {
                    ar.FailPayload(ErrorCode.InvalidArgument);
                }

                m_locales.Add(locale);
            }
        }

        ar.EndArray();

        uint entryCount = (uint)m_entries.Count;
        ar.Key("entries");
        ar.BeginArray(ref entryCount);
        if (reading)
        {
            m_entries.Clear();
        }

        for (uint i = 0; i < entryCount; i++)
        {
            Entry entry = reading ? new Entry() : m_entries[(int)i];
            string key = entry.Key;
            bool plural = entry.Plural;
            ar.BeginObject();
            Serializing.Serialize(ar, "key", ref key);
            SerializeValue(ar, "plural", ref plural);
            if (reading)
            {
                entry.Key = key;
                entry.Plural = plural;
            }

            uint cellCount = (uint)entry.Cells.Count;
            ar.Key("cells");
            ar.BeginArray(ref cellCount);
            for (uint c = 0; c < cellCount; c++)
            {
                Cell cell = reading ? new Cell() : entry.Cells[(int)c];
                bool present = cell.Present;
                string text = cell.Text;
                byte formsPresent = cell.FormsPresent;
                ar.BeginObject();
                SerializeValue(ar, "present", ref present);
                Serializing.Serialize(ar, "text", ref text);
                SerializeValue(ar, "forms", ref formsPresent);

                // Each form under its category's name ("one", "other"), so a keyed table reads.
                for (int f = 0; f < PluralCategories.Count; f++)
                {
                    ar.Key(((PluralCategory)f).Name());
                    string form = cell.Forms[f];
                    ar.Text(ref form);
                    if (reading)
                    {
                        cell.Forms[f] = form;
                    }
                }

                ar.EndObject();
                if (reading)
                {
                    cell.Present = present;
                    cell.Text = text;
                    cell.FormsPresent = formsPresent;
                    entry.Cells.Add(cell);
                }
            }

            ar.EndArray();
            ar.EndObject();
            if (reading)
            {
                // A cell a locale, or the table is not one: the read fails, and the entry keeps a
                // cell for each locale so that a caller not checking the payload cannot index past
                // them (a fuzzer's find).
                if (entry.Cells.Count != m_locales.Count)
                {
                    ar.FailPayload(ErrorCode.InvalidArgument);
                    while (entry.Cells.Count > m_locales.Count)
                    {
                        entry.Cells.RemoveAt(entry.Cells.Count - 1);
                    }

                    while (entry.Cells.Count < m_locales.Count)
                    {
                        entry.Cells.Add(new Cell());
                    }
                }

                m_entries.Add(entry);
            }
        }

        ar.EndArray();
        if (reading)
        {
            Reindex();
        }

        VersionedPayload.End(ar);
    }

    private static TextDirection DirectionNamed(string name)
    {
        for (int i = 0; i < DirectionNames.Length; i++)
        {
            if (DirectionNames[i] == name)
            {
                return (TextDirection)i;
            }
        }

        return TextDirection.Unset;
    }

    // ---- Lookup --------------------------------------------------------------------------------

    private int FindLocale(ReadOnlySpan<char> locale)
    {
        for (int i = 0; i < m_locales.Count; i++)
        {
            if (LocaleId.Same(m_locales[i].Id, locale))
            {
                return i;
            }
        }

        return -1;
    }

    private int EnsureLocale(ReadOnlySpan<char> locale)
    {
        int at = FindLocale(locale);
        if ((at < 0) && AddLocale(locale))
        {
            at = m_locales.Count - 1;
        }

        return at;
    }

    private int FindEntry(ReadOnlySpan<char> key)
    {
        if (m_index.TryGetValue(HashText(key), out int at)
            && MemoryExtensions.SequenceEqual(m_entries[at].Key.AsSpan(), key))
        {
            return at;
        }

        // A hash shared by two keys.
        for (int i = 0; i < m_entries.Count; i++)
        {
            if (MemoryExtensions.SequenceEqual(m_entries[i].Key.AsSpan(), key))
            {
                return i;
            }
        }

        return -1;
    }

    private Entry EnsureEntry(ReadOnlySpan<char> key, bool plural)
    {
        int at = FindEntry(key);
        if (at >= 0)
        {
            return m_entries[at];
        }

        Entry entry = new Entry
        {
            Key = key.ToString(),
            Plural = plural,
        };

        for (int i = 0; i < m_locales.Count; i++)
        {
            entry.Cells.Add(new Cell());
        }

        m_entries.Add(entry);
        m_index[HashText(key)] = m_entries.Count - 1;
        return entry;
    }

    private Cell? FindCell(ReadOnlySpan<char> key, ReadOnlySpan<char> locale)
    {
        int at = FindEntry(key);
        int column = FindLocale(locale);
        return ((at >= 0) && (column >= 0)) ? m_entries[at].Cells[column] : null;
    }

    private void Reindex()
    {
        m_index.Clear();
        for (int i = 0; i < m_entries.Count; i++)
        {
            m_index[HashText(m_entries[i].Key)] = i;
        }
    }

    private sealed class LocaleInfo
    {
        public string Id = string.Empty;
        public PluralRule Rule { get; } = new PluralRule();
        public bool HasRule;
        public TextDirection Direction = TextDirection.Unset;
    }

    private sealed class Cell
    {
        /// A plain text.
        public bool Present;
        public string Text = string.Empty;

        /// A plural entry's forms, one bit a category.
        public byte FormsPresent;

        public string[] Forms { get; } = ["", "", "", "", "", ""];

        public void Reset()
        {
            Present = false;
            Text = string.Empty;
            FormsPresent = 0;
            for (int i = 0; i < Forms.Length; i++)
            {
                Forms[i] = string.Empty;
            }
        }

        public string? Form(PluralCategory category) =>
            ((FormsPresent & (1 << (int)category)) != 0) ? Forms[(int)category] : null;
    }

    private sealed class Entry
    {
        public string Key = string.Empty;
        public bool Plural;

        /// One a locale, in the locales' order.
        public List<Cell> Cells { get; } = [];
    }
}
