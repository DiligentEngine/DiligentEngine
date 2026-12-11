using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;

namespace Diligent.GUI;

// The cascaded properties of one element, and the custom properties it sees.
//
// THIS IS THE FIRST STAGE OF StyleSheet.bf. That file holds the resolved style, the custom
// property sets, and then the sheet itself: its rules, its rule index, the matching, @keyframes,
// @font-face and @spritesheet. Only the resolved style is here, because that is what ApplyStyle
// needs; StyleSheet.bf stays until the rest of it follows.
//
// CUSTOM PROPERTIES ARE SHARED DOWN THE TREE AND COPIED ON WRITE. A sheet puts hundreds of tokens
// on :root, and every element below inherits them; copying that set into each element would cost
// more than the whole cascade. So an element that sets none of its own shares its parent's set
// unchanged, and one that sets some gets a set of its own.
//
// THE SHARE COUNT IS THE ONE PIECE OF REFERENCE COUNTING THIS PORT KEEPS, and it is kept because
// it is LOGIC, not lifetime. The Beef made CustomProperties a RefCounted and asked `RefCount > 1`
// to decide whether a write had to copy first. The collector makes the lifetime half of that
// unnecessary, but the question "is anyone else looking at this set?" still has to be answered or
// a write would reach elements that never declared the property. So the count survives as a plain
// tally of sharers with no bearing on when anything is freed, and it is named for what it is.
//
// THEY ARE KEPT BY NAME HASH, in hash order, so a var() finds its property by bisection instead of
// walking the list. A hash collision only adds candidates, which the name comparison then turns
// away.
//
// currentColor IS STORED AS A CUSTOM PROPERTY, under a reserved name. That is the trick that makes
// it work at all: currentColor means the nearest declared `color`, which is exactly the
// inheritance custom properties already have, so recording it as one gives every element below the
// right answer with no extra walk. For `color` itself the lookup goes to the PARENT, since a
// declaration cannot resolve against the value it is setting.
//
// AN !IMPORTANT VALUE RESISTS A LATER NORMAL ONE, which is why every Put checks before writing.

/// One property of a resolved style: its text, with var() substituted, and its typed value.
public partial class ResolvedProperty
{
    public string Name { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;

    /// Kind None: not a property the table parses, or its text did not parse.
    public StyleValue Typed { get; } = new StyleValue();

    public bool Important { get; set; }

    public void Set(ResolvedProperty other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Name = other.Name;
        Value = other.Value;
        Typed.Set(other.Typed);
        Important = other.Important;
    }
}

/// The custom properties an element sees; they inherit. See the file comment on sharing.
public partial class CustomProperties
{
    private readonly List<Entry> m_entries = [];

    /// How many styles share this set. See the file comment: this is the Beef's reference count
    /// kept for its LOGIC, not for lifetime.
    private int m_sharers;

    public CustomProperties()
    {
    }

    /// A copy of `from`, its own properties: what a write to a shared set starts from.
    public CustomProperties(CustomProperties from)
    {
        ArgumentNullException.ThrowIfNull(from);

        m_entries.Capacity = from.m_entries.Count;
        foreach (Entry e in from.m_entries)
        {
            ResolvedProperty copy = new ResolvedProperty();
            copy.Set(e.Property);
            m_entries.Add(new Entry(e.Hash, copy));
        }
    }

    public int Count => m_entries.Count;

    /// Whether more than one style is looking at this set, so a write must copy it first.
    internal bool IsShared => m_sharers > 1;

    /// The property at `index`, in hash order.
    public ResolvedProperty this[int index] => m_entries[index].Property;

    /// `name`'s property, or null.
    public ResolvedProperty? Find(ReadOnlySpan<char> name)
    {
        ulong hash = Hashing.HashText(name);
        for (int i = LowerBound(hash); (i < m_entries.Count) && (m_entries[i].Hash == hash); i++)
        {
            if (name.Equals(m_entries[i].Property.Name, StringComparison.Ordinal))
            {
                return m_entries[i].Property;
            }
        }

        return null;
    }

    /// The same names with the same values.
    public bool SameAs(CustomProperties other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (m_entries.Count != other.m_entries.Count)
        {
            return false;
        }

        for (int i = 0; i < m_entries.Count; i++)
        {
            Entry a = m_entries[i];
            Entry b = other.m_entries[i];
            if ((a.Hash != b.Hash)
                || !string.Equals(a.Property.Name, b.Property.Name, StringComparison.Ordinal)
                || !string.Equals(a.Property.Value, b.Property.Value, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// Sets `name`; an !important value resists a later normal one. Internal: a set handed out
    /// may be shared, so only its style writes it, copying first.
    internal void Put(ReadOnlySpan<char> name, ReadOnlySpan<char> value, bool important)
    {
        ulong hash = Hashing.HashText(name);
        int at = LowerBound(hash);
        for (int k = at; (k < m_entries.Count) && (m_entries[k].Hash == hash); k++)
        {
            ResolvedProperty p = m_entries[k].Property;
            if (!name.Equals(p.Name, StringComparison.Ordinal))
            {
                continue;
            }

            if (p.Important && !important)
            {
                return;
            }

            p.Value = value.ToString();
            p.Important = important;
            return;
        }

        ResolvedProperty added = new ResolvedProperty
        {
            Name = name.ToString(),
            Value = value.ToString(),
            Important = important,
        };
        m_entries.Insert(at, new Entry(hash, added));
    }

    /// Removes `name`. Internal, as Put is.
    internal void Remove(ReadOnlySpan<char> name)
    {
        ulong hash = Hashing.HashText(name);
        for (int i = LowerBound(hash); (i < m_entries.Count) && (m_entries[i].Hash == hash); i++)
        {
            if (name.Equals(m_entries[i].Property.Name, StringComparison.Ordinal))
            {
                m_entries.RemoveAt(i);
                return;
            }
        }
    }

    /// One more style is looking at this set.
    internal void Shared() => m_sharers++;

    /// One fewer. See the file comment: this counts sharers, and frees nothing.
    internal void Unshared()
    {
        if (m_sharers > 0)
        {
            m_sharers--;
        }
    }

    private int LowerBound(ulong hash)
    {
        int lo = 0;
        int hi = m_entries.Count;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo) / 2);
            if (m_entries[mid].Hash < hash)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }

    private partial struct Entry
    {
        public Entry(ulong hash, ResolvedProperty property)
        {
            Hash = hash;
            Property = property;
        }

        public ulong Hash { get; }

        public ResolvedProperty Property { get; }
    }
}

/// The cascaded properties of one element: longhands, var() substituted and parsed.
public partial class ResolvedStyle
{
    /// Where currentColor reads the nearest declared `color`. A custom property, so it inherits.
    public const string CurrentColorProperty = "--gui-current-color";

    /// What a value that did not parse, or was not parsed, is set from.
    private static readonly StyleValue NoValue = new StyleValue();

    /// Its properties, but the custom ones.
    private List<ResolvedProperty> m_props = [];

    /// Shared down the tree, copy on write.
    private CustomProperties? m_customs;

    /// currentColor's colour, which inherits.
    private readonly ResolvedProperty m_currentColor = new ResolvedProperty();

    private bool m_hasCurrentColor;

    /// An empty style is settled.
    private bool m_finalized = true;

    public bool IsFinalized => m_finalized;

    /// Every property it holds, its custom properties counted.
    public int Count =>
        m_props.Count + ((m_customs != null) ? m_customs.Count : 0) + (m_hasCurrentColor ? 1 : 0);

    /// Its properties but the custom ones; Customs has those.
    public IReadOnlyList<ResolvedProperty> Properties => m_props;

    /// Its custom properties, shared with the elements that set none of their own, or null.
    /// Read only: a write goes through the style, which copies a shared set first.
    public CustomProperties? Customs => m_customs;

    public static bool IsCustomProperty(ReadOnlySpan<char> name) =>
        (name.Length >= 2) && (name[0] == '-') && (name[1] == '-');

    /// The same custom properties as `other`, the same set shared being at once, and the same
    /// colour for currentColor: what an element's children inherit from it.
    public static bool SameCustomProperties(ResolvedStyle a, ResolvedStyle b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);

        if ((a.m_hasCurrentColor != b.m_hasCurrentColor)
            || (a.m_hasCurrentColor
                && !string.Equals(a.m_currentColor.Value, b.m_currentColor.Value,
                    StringComparison.Ordinal)))
        {
            return false;
        }

        if (ReferenceEquals(a.m_customs, b.m_customs))
        {
            return true;
        }

        int sa = (a.m_customs != null) ? a.m_customs.Count : 0;
        int sb = (b.m_customs != null) ? b.m_customs.Count : 0;
        if (sa != sb)
        {
            return false;
        }

        return (sa == 0) || a.m_customs!.SameAs(b.m_customs!);
    }

    /// A longhand's text parsed by the table's grammar for it, into `outValue`; Kind None when
    /// the table does not name it, or it does not parse.
    public static void ParseLonghand(ReadOnlySpan<char> name, ReadOnlySpan<char> text,
        StyleValue outValue)
    {
        ArgumentNullException.ThrowIfNull(outValue);

        outValue.Set(NoValue);
        StylePropertySpec? spec = StyleProperties.FindStyleProperty(name);
        if ((spec != null) && !StyleProperties.ParseStyleValue(spec.Value.Grammar, text, outValue))
        {
            outValue.Set(NoValue);
        }
    }

    public static bool HasCurrentColor(ReadOnlySpan<char> value) =>
        !ReplaceCurrentColor(value, null, new StringBuilder());

    /// `value` with each currentColor, in any case, replaced by `from`'s nearest declared
    /// colour, into `outText`; false when it has one and no colour was declared.
    public static bool ReplaceCurrentColor(ReadOnlySpan<char> value, ResolvedStyle? from,
        StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        const string Word = "currentcolor";

        outText.Clear();
        int i = 0;
        while (i < value.Length)
        {
            if (AtWord(value, i, Word))
            {
                ResolvedProperty? color = from?.Find(CurrentColorProperty);
                if (color == null)
                {
                    return false;
                }

                outText.Append(color.Value);
                i += Word.Length;
                continue;
            }

            outText.Append(value[i++]);
        }

        return true;
    }

    public void Set(ResolvedStyle other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        m_props.Clear();
        foreach (ResolvedProperty p in other.m_props)
        {
            ResolvedProperty copy = new ResolvedProperty();
            copy.Set(p);
            m_props.Add(copy);
        }

        // Shared, as the Beef shared its reference.
        ShareCustoms(other.m_customs);
        m_currentColor.Set(other.m_currentColor);
        m_hasCurrentColor = other.m_hasCurrentColor;
        m_finalized = other.m_finalized;
    }

    /// Empties it: no properties, and settled.
    public void Clear()
    {
        m_props.Clear();
        ShareCustoms(null);
        m_hasCurrentColor = false;
        m_finalized = true;
    }

    /// Sets, or overrides, `name` as written; a shorthand or a var() is settled by Finalize. An
    /// !important value resists later normal ones.
    public void Set(ReadOnlySpan<char> name, ReadOnlySpan<char> value, bool important = false)
    {
        Put(name, value, null, important);
        m_finalized = false;
    }

    /// Sets a longhand already settled: its text substituted and its value parsed.
    public void SetParsed(ReadOnlySpan<char> name, ReadOnlySpan<char> value, StyleValue? typed,
        bool important) =>
        Put(name, value, typed, important);

    /// Puts `typed` in place of `name`'s value, whatever its importance: a transition's or an
    /// animation's value over the cascade's.
    public void Override(ReadOnlySpan<char> name, StyleValue typed)
    {
        foreach (ResolvedProperty p in m_props)
        {
            if (name.Equals(p.Name, StringComparison.Ordinal))
            {
                p.Typed.Set(typed);
                return;
            }
        }

        ResolvedProperty added = new ResolvedProperty { Name = name.ToString() };
        added.Typed.Set(typed);
        m_props.Add(added);
    }

    public bool Has(ReadOnlySpan<char> name) => Find(name) != null;

    public void Remove(ReadOnlySpan<char> name)
    {
        if (IsCustomProperty(name))
        {
            if (name.Equals(CurrentColorProperty, StringComparison.Ordinal))
            {
                m_hasCurrentColor = false;
            }
            else if ((m_customs != null) && (m_customs.Find(name) != null))
            {
                OwnCustoms().Remove(name);
            }

            return;
        }

        for (int i = 0; i < m_props.Count; i++)
        {
            if (name.Equals(m_props[i].Name, StringComparison.Ordinal))
            {
                m_props.RemoveAt(i);
                return;
            }
        }
    }

    /// Settles the CSS-wide keywords. `inherit` takes `parent`'s value, which an inherited
    /// property inherits anyway; `initial` the table's initial value, or the node's own when the
    /// table gives none, kept as `initial` for an inherited property, which then stops
    /// inheriting; `unset` is `inherit` for an inherited property and `initial` otherwise.
    public void SettleKeywords(ResolvedStyle? parent)
    {
        for (int i = 0; i < m_props.Count;)
        {
            ResolvedProperty p = m_props[i];
            ReadOnlySpan<char> v = ParseUtil.Trim(p.Value);
            bool inherit = v.Equals("inherit", StringComparison.Ordinal);
            bool initial = v.Equals("initial", StringComparison.Ordinal);
            bool unset = v.Equals("unset", StringComparison.Ordinal);
            if (!inherit && !initial && !unset)
            {
                i++;
                continue;
            }

            StylePropertySpec? spec = StyleProperties.FindStyleProperty(p.Name);
            bool inherited = (spec != null) && spec.Value.Inherited;
            if ((inherit || unset) && inherited)
            {
                // As if unset: it inherits.
                m_props.RemoveAt(i);
                continue;
            }

            if (inherit)
            {
                ResolvedProperty? from = parent?.Find(p.Name);
                if (from == null)
                {
                    m_props.RemoveAt(i);
                    continue;
                }

                p.Value = from.Value;
                p.Typed.Set(from.Typed);
                i++;
                continue;
            }

            // initial, or unset on a property that does not inherit.
            if ((spec != null) && (spec.Value.Initial != null))
            {
                p.Value = spec.Value.Initial;
                ParseLonghand(p.Name, p.Value, p.Typed);
                i++;
            }
            else if (inherited)
            {
                p.Value = "initial";
                p.Typed.Set(NoValue);
                i++;
            }
            else
            {
                // The node's own.
                m_props.RemoveAt(i);
            }
        }
    }

    /// The text of `name`, or empty.
    public string Get(ReadOnlySpan<char> name) => Get(name, default);

    /// The text of `name`, or `fallback`.
    public string Get(ReadOnlySpan<char> name, ReadOnlySpan<char> fallback)
    {
        ResolvedProperty? p = Find(name);
        return (p != null) ? p.Value : fallback.ToString();
    }

    /// The typed value of `name`, or null when it is unset or did not parse.
    public StyleValue? Value(ReadOnlySpan<char> name)
    {
        ResolvedProperty? p = Find(name);
        return ((p != null) && (p.Typed.Kind != StyleValueKind.None)) ? p.Typed : null;
    }

    /// Settles what Set left as written: substitutes var() anywhere in a value, its own custom
    /// properties first and then `inherited`'s, expands shorthands into longhands in order, and
    /// parses each longhand's value. Declarations whose var() cannot resolve are dropped.
    public void Finalize(ResolvedStyle? inherited = null)
    {
        List<ResolvedProperty> written = m_props;
        m_props = [];

        foreach (ResolvedProperty p in written)
        {
            if (IsCustomProperty(p.Name))
            {
                Put(p.Name, p.Value, null, p.Important);
            }
        }

        // currentColor: the nearest `color` declared here or above, kept as a custom property,
        // which inherits, so every element finds it.
        foreach (ResolvedProperty p in written)
        {
            if (string.Equals(p.Name, "color", StringComparison.Ordinal))
            {
                SetCurrentColor(p.Value, inherited);
            }
        }

        StringBuilder text = new StringBuilder();
        foreach (ResolvedProperty p in written)
        {
            if (IsCustomProperty(p.Name))
            {
                continue;
            }

            if (ResolveText(p.Name, p.Value, inherited, text))
            {
                SetDeclaration(p.Name, text.ToString(), p.Important);
            }
        }

        m_finalized = true;
    }

    /// Expands `name: text`, var() already substituted, into its longhands, parsed, and sets
    /// them.
    public void SetDeclaration(ReadOnlySpan<char> name, ReadOnlySpan<char> text, bool important)
    {
        List<StyleLonghand> longhands = [];
        if (!StyleProperties.ExpandStyleShorthand(name, text, longhands))
        {
            return;
        }

        StyleValue value = new StyleValue();
        foreach (StyleLonghand longhand in longhands)
        {
            ParseLonghand(longhand.Name, longhand.Text, value);
            SetParsed(longhand.Name, longhand.Text, value, important);
        }
    }

    /// var() in `value` substituted from this style's custom properties, then `inherited`'s,
    /// into `outText`.
    public bool Substitute(ReadOnlySpan<char> value, ResolvedStyle? inherited,
        StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        bool hasVar = false;
        for (int i = 0; (i + 3 < value.Length) && !hasVar; i++)
        {
            hasVar = value.Slice(i, 4).Equals("var(", StringComparison.Ordinal);
        }

        if (!hasVar)
        {
            outText.Clear();
            outText.Append(value);
            return true;
        }

        return StyleValues.SubstituteVariables(value, (ReadOnlySpan<char> name,
            StringBuilder outValue) =>
        {
            ResolvedProperty? own = Find(name);
            if (own != null)
            {
                outValue.Append(own.Value);
                return true;
            }

            ResolvedProperty? parent = inherited?.Find(name);
            if (parent != null)
            {
                outValue.Append(parent.Value);
                return true;
            }

            return false;
        }, outText);
    }

    /// A declaration's text as it applies here, into `outText`: var() substituted, then
    /// currentColor, the nearest declared colour, and for `color` itself the parent's. False
    /// when either cannot.
    public bool ResolveText(ReadOnlySpan<char> name, ReadOnlySpan<char> value,
        ResolvedStyle? inherited, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        StringBuilder text = new StringBuilder();
        if (!Substitute(value, inherited, text))
        {
            return false;
        }

        string resolved = text.ToString();
        if (!HasCurrentColor(resolved))
        {
            outText.Clear();
            outText.Append(resolved);
            return true;
        }

        return ReplaceCurrentColor(resolved,
            name.Equals("color", StringComparison.Ordinal) ? inherited : this, outText);
    }

    /// Records the colour currentColor reads here: `colorText`, the winning `color`, resolved.
    /// With none declared the parent's stays.
    public void SetCurrentColor(ReadOnlySpan<char> colorText, ResolvedStyle? inherited)
    {
        StringBuilder resolved = new StringBuilder();
        if (ResolveText("color", colorText, inherited, resolved))
        {
            PutCurrentColor(resolved.ToString(), null, false);
        }
    }

    /// This style's custom properties and `parent`'s it does not set, since custom properties
    /// inherit: sharing its set when it sets none of its own, else adding the parent's it does
    /// not set.
    public void InheritCustomProperties(ResolvedStyle parent)
    {
        ArgumentNullException.ThrowIfNull(parent);

        if (!m_hasCurrentColor && parent.m_hasCurrentColor)
        {
            m_currentColor.Set(parent.m_currentColor);
            m_hasCurrentColor = true;
        }

        if ((parent.m_customs == null) || (parent.m_customs.Count == 0))
        {
            return;
        }

        if ((m_customs == null) || (m_customs.Count == 0))
        {
            // Shared: nothing of its own.
            ShareCustoms(parent.m_customs);
            return;
        }

        CustomProperties own = OwnCustoms();
        CustomProperties from = parent.m_customs;
        for (int i = 0; i < from.Count; i++)
        {
            ResolvedProperty p = from[i];
            if (own.Find(p.Name) == null)
            {
                own.Put(p.Name, p.Value, p.Important);
            }
        }
    }

    private static bool AtWord(ReadOnlySpan<char> value, int i, string word)
    {
        if (i + word.Length > value.Length)
        {
            return false;
        }

        for (int k = 0; k < word.Length; k++)
        {
            char c = value[i + k];
            if ((c >= 'A') && (c <= 'Z'))
            {
                c = (char)(c - 'A' + 'a');
            }

            if (c != word[k])
            {
                return false;
            }
        }

        return true;
    }

    private ResolvedProperty? Find(ReadOnlySpan<char> name)
    {
        if (IsCustomProperty(name))
        {
            if (name.Equals(CurrentColorProperty, StringComparison.Ordinal))
            {
                return m_hasCurrentColor ? m_currentColor : null;
            }

            return m_customs?.Find(name);
        }

        foreach (ResolvedProperty p in m_props)
        {
            if (name.Equals(p.Name, StringComparison.Ordinal))
            {
                return p;
            }
        }

        return null;
    }

    /// Its own set to change: made, or copied when shared. See the file comment.
    private CustomProperties OwnCustoms()
    {
        if (m_customs == null)
        {
            m_customs = new CustomProperties();
            m_customs.Shared();
        }
        else if (m_customs.IsShared)
        {
            CustomProperties copy = new CustomProperties(m_customs);
            copy.Shared();

            // Still looked at by whoever shares it.
            m_customs.Unshared();
            m_customs = copy;
        }

        return m_customs;
    }

    /// Holds `customs`, null being none, in place of its own set, the sharers counted.
    private void ShareCustoms(CustomProperties? customs)
    {
        if (ReferenceEquals(customs, m_customs))
        {
            return;
        }

        customs?.Shared();
        m_customs?.Unshared();
        m_customs = customs;
    }

    /// currentColor's colour, copied into the property Find hands out.
    private void PutCurrentColor(ReadOnlySpan<char> value, StyleValue? typed, bool important)
    {
        m_currentColor.Name = CurrentColorProperty;
        m_currentColor.Value = value.ToString();
        m_currentColor.Typed.Set(typed ?? NoValue);
        m_currentColor.Important = important;
        m_hasCurrentColor = true;
    }

    private void Put(ReadOnlySpan<char> name, ReadOnlySpan<char> value, StyleValue? typed,
        bool important)
    {
        if (IsCustomProperty(name))
        {
            if (name.Equals(CurrentColorProperty, StringComparison.Ordinal))
            {
                PutCurrentColor(value, typed, important);
            }
            else
            {
                OwnCustoms().Put(name, value, important);
            }

            return;
        }

        foreach (ResolvedProperty p in m_props)
        {
            if (!name.Equals(p.Name, StringComparison.Ordinal))
            {
                continue;
            }

            if (p.Important && !important)
            {
                // important wins over normal.
                return;
            }

            p.Value = value.ToString();
            p.Typed.Set(typed ?? NoValue);
            p.Important = important;
            return;
        }

        ResolvedProperty added = new ResolvedProperty
        {
            Name = name.ToString(),
            Value = value.ToString(),
            Important = important,
        };
        added.Typed.Set(typed ?? NoValue);
        m_props.Add(added);
    }
}
