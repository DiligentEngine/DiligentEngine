using System;
using System.Collections.Generic;
using System.Text;

namespace Diligent.GUI;

// One compound selector, such as `button#ok.primary:hover`, plus the combinator relating it to the
// compound on its left.
//
// AN UNKNOWN PSEUDO-CLASS MAKES THE WHOLE COMPOUND MATCH NOTHING, and that is deliberate rather
// than lenient. A typo such as `:hovered` would otherwise widen the rule to everything the rest of
// the compound matches, which is far worse than it simply not applying.
//
// IDENTITY AND POSITION ARE ASKED SEPARATELY. MatchesIdentity tests only what cannot change while
// the tree sits still: the tag, id, classes and attributes. A rule index can use it to decide a
// compound could never match a widget, and leave the states and positions for the full match.
//
// A FORCED STATE READS AS SET, so the inspector can hold a widget in `:hover` and see its rules
// apply. Forced disabled also means not enabled, which is why `enabled` is computed once from both
// the real flag and the forced one rather than tested twice.
//
// :focus ALSO ACCEPTS FORCED :focus-visible, because an inspector forcing the visible variant
// means the widget to read as focused too.
//
// :root IS A WIDGET UNDER NO WIDGET, not the tree's root node. A theme's tokens go there so every
// widget inherits them, and a subtree can override them by being its own widget root.
//
// :not() AND :is() ADD THEIR MOST SPECIFIC ARGUMENT'S SPECIFICITY; :where() adds nothing. That is
// what `:where()` is for, and it is the only difference between it and `:is()`.
//
// THE PSEUDO BITS ARE COUNTED FOR SPECIFICITY ONE SET AT A TIME, because the compound's own
// pseudo-classes and its part's states use the SAME bit positions: summed together they would
// under-count a `::thumb:hover` that also asks `:hover` of the widget.
//
// NESTING IS CAPPED AND THE DEPTH IS MEASURED BEFORE PARSING. A selector past the limit matches
// nothing and is never parsed at all, so a sheet cannot drive the parser into deep recursion.

public partial class StyleSelectorRule
{
    private const uint PositionPseudoClasses = Pseudo.FirstChild | Pseudo.LastChild
        | Pseudo.OnlyChild | Pseudo.FirstOfType | Pseudo.LastOfType;

    /// How deep selector functions may nest inside one argument: each level is a recursive parse
    /// and match.
    private const int MaxSelectorNesting = 32;

    private readonly List<string> m_classes = [];
    private readonly List<AttributeTest> m_attributes = [];
    private readonly List<NthPattern> m_nths = [];

    /// `:lang(list)`: the widget's language is one of them or under one.
    private readonly List<string> m_langs = [];

    /// `:not(list)`: matches none.
    private readonly List<StyleSelector> m_not = [];

    /// `:is(list)`: matches one.
    private readonly List<StyleSelector> m_is = [];

    /// `:where(list)`: as `:is`, adding no specificity.
    private readonly List<StyleSelector> m_where = [];

    private string m_tag = string.Empty;
    private string m_id = string.Empty;
    private string m_pseudoElement = string.Empty;

    /// Pseudo-classes after the part: the part's states.
    private uint m_partPseudo;

    private uint m_pseudo = Pseudo.None;
    private bool m_never;
    private Combinator m_combinator = Combinator.Descendant;
    private long m_specificity;

    public StyleSelectorRule()
    {
    }

    public StyleSelectorRule(ReadOnlySpan<char> fragment, Combinator combinator)
    {
        m_combinator = combinator;
        Parse(fragment);
    }

    public Combinator Combinator => m_combinator;

    public long Specificity => m_specificity;

    public string Tag => m_tag;

    public string Id => m_id;

    public IReadOnlyList<string> Classes => m_classes;

    public uint PseudoClasses => m_pseudo;

    /// The `::part` pseudo-element, empty for none: its declarations style a widget part.
    public string PseudoElement => m_pseudoElement;

    /// The part's own states it asks for, such as `::scrollbar-thumb:hover`.
    public uint PartPseudoClasses => m_partPseudo;

    /// Whether it names a pseudo-class the GUI does not know, so it matches nothing.
    public bool IsNever => m_never;

    /// Whether it asks where the widget stands among its siblings.
    public bool ReadsPosition =>
        (m_nths.Count != 0) || ((m_pseudo & PositionPseudoClasses) != 0);

    /// The selectors in its `:not()`, `:is()` and `:where()`, in that order.
    public int NestedCount => m_not.Count + m_is.Count + m_where.Count;

    /// Makes this a copy of `other`, its nested selectors included.
    public void Set(StyleSelectorRule other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        m_tag = other.m_tag;
        m_id = other.m_id;
        m_pseudoElement = other.m_pseudoElement;
        m_partPseudo = other.m_partPseudo;

        m_classes.Clear();
        m_classes.AddRange(other.m_classes);

        m_attributes.Clear();
        foreach (AttributeTest a in other.m_attributes)
        {
            AttributeTest copy = new AttributeTest();
            copy.Set(a);
            m_attributes.Add(copy);
        }

        m_nths.Clear();
        m_nths.AddRange(other.m_nths);

        m_langs.Clear();
        m_langs.AddRange(other.m_langs);

        CopySelectors(other.m_not, m_not);
        CopySelectors(other.m_is, m_is);
        CopySelectors(other.m_where, m_where);

        m_pseudo = other.m_pseudo;
        m_never = other.m_never;
        m_combinator = other.m_combinator;
        m_specificity = other.m_specificity;
    }

    public StyleSelector GetNested(int index)
    {
        if (index < m_not.Count)
        {
            return m_not[index];
        }

        if (index < m_not.Count + m_is.Count)
        {
            return m_is[index - m_not.Count];
        }

        return m_where[index - m_not.Count - m_is.Count];
    }

    /// Calls `f` for each selector in its `:not()`, `:is()` and `:where()`.
    public void ForEachNested(Action<StyleSelector> f)
    {
        ArgumentNullException.ThrowIfNull(f);

        for (int k = 0; k < NestedCount; k++)
        {
            f(GetNested(k));
        }
    }

    /// Whether its tag, id, classes and attributes match `element`. See the file comment.
    public bool MatchesIdentity(UIWidget element)
    {
        ArgumentNullException.ThrowIfNull(element);

        if (m_never)
        {
            return false;
        }

        if ((m_tag.Length != 0) && !string.Equals(m_tag, element.Tag, StringComparison.Ordinal))
        {
            return false;
        }

        if ((m_id.Length != 0) && !string.Equals(m_id, element.Id, StringComparison.Ordinal))
        {
            return false;
        }

        foreach (string cls in m_classes)
        {
            if (!element.HasClass(cls))
            {
                return false;
            }
        }

        foreach (AttributeTest test in m_attributes)
        {
            if (!StyleSelectorDetail.AttributeMatches(test, element))
            {
                return false;
            }
        }

        return true;
    }

    public bool Matches(UIWidget element, bool applyPseudo = true)
    {
        if (!MatchesIdentity(element))
        {
            return false;
        }

        if (!MatchesPseudo(element, applyPseudo))
        {
            return false;
        }

        if (m_langs.Count != 0)
        {
            StringBuilder language = new StringBuilder();
            element.Language(language);
            if (!StyleSelectorDetail.LanguageMatches(language.ToString(), m_langs))
            {
                return false;
            }
        }

        foreach (NthPattern nth in m_nths)
        {
            if (!nth.Matches(StyleSelectorDetail.PositionAmongSiblings(element, nth.OfType,
                nth.FromEnd)))
            {
                return false;
            }
        }

        foreach (StyleSelector s in m_not)
        {
            if (s.Select(element, applyPseudo))
            {
                return false;
            }
        }

        if ((m_is.Count != 0) && !Any(m_is))
        {
            return false;
        }

        if ((m_where.Count != 0) && !Any(m_where))
        {
            return false;
        }

        return true;

        bool Any(List<StyleSelector> list)
        {
            foreach (StyleSelector s in list)
            {
                if (s.Select(element, applyPseudo))
                {
                    return true;
                }
            }

            return false;
        }
    }

    private static void CopySelectors(List<StyleSelector> from, List<StyleSelector> into)
    {
        into.Clear();
        foreach (StyleSelector s in from)
        {
            StyleSelector copy = new StyleSelector();
            copy.Set(s);
            into.Add(copy);
        }
    }

    private bool MatchesPseudo(UIWidget element, bool applyPseudo)
    {
        uint wanted = applyPseudo ? m_pseudo : (m_pseudo & ~Pseudo.DynamicPseudoClasses);
        if (wanted == Pseudo.None)
        {
            return true;
        }

        uint states = element.WidgetStateFlags;
        uint forced = element.ForcedStyleStates;

        // Forced disabled is not enabled. See the file comment.
        bool enabled = element.Enabled && !Forcing(Node.StateDisabled);

        if (Has(Pseudo.Hover) && !element.Hovered && !Forcing(Node.StateHover))
        {
            return false;
        }

        if (Has(Pseudo.Active) && !element.Pressed && !Forcing(Node.StateActive))
        {
            return false;
        }

        if (Has(Pseudo.FocusVisible) && !element.FocusVisible
            && !Forcing(Node.StateFocusVisible))
        {
            return false;
        }

        // Forced focus-visible reads as focused too. See the file comment.
        if (Has(Pseudo.Focus) && !element.IsFocused && !Forcing(Node.StateFocus)
            && !Forcing(Node.StateFocusVisible))
        {
            return false;
        }

        if (Has(Pseudo.FocusWithin) && !element.IsFocusWithin
            && !Forcing(Node.StateFocusWithin))
        {
            return false;
        }

        if (Has(Pseudo.Disabled) && enabled)
        {
            return false;
        }

        if (Has(Pseudo.Enabled) && !enabled)
        {
            return false;
        }

        if (Has(Pseudo.Checked) && ((states & WidgetStates.Checked) == 0)
            && !Forcing(Node.StateChecked))
        {
            return false;
        }

        if (Has(Pseudo.Indeterminate) && ((states & WidgetStates.Indeterminate) == 0))
        {
            return false;
        }

        if (Has(Pseudo.ReadOnly) && ((states & WidgetStates.Editable) != 0))
        {
            return false;
        }

        if (Has(Pseudo.ReadWrite) && ((states & WidgetStates.Editable) == 0))
        {
            return false;
        }

        if (Has(Pseudo.PlaceholderShown) && ((states & WidgetStates.PlaceholderShown) == 0))
        {
            return false;
        }

        if (Has(Pseudo.Selected) && ((states & WidgetStates.Selected) == 0))
        {
            return false;
        }

        if (Has(Pseudo.DropTarget) && !element.IsDropTarget)
        {
            return false;
        }

        if (Has(Pseudo.DragSource) && !element.IsDragSource)
        {
            return false;
        }

        if (Has(Pseudo.Leaving) && !element.IsLeaving)
        {
            return false;
        }

        if (Has(Pseudo.Entering) && !element.IsEntering)
        {
            return false;
        }

        if (Has(Pseudo.Empty) && (element.ChildCount != 0))
        {
            return false;
        }

        // A widget under no widget. See the file comment.
        if (Has(Pseudo.Root) && (element.Parent != null) && (element.Parent is UIWidget))
        {
            return false;
        }

        bool first = Has(Pseudo.FirstChild) || Has(Pseudo.OnlyChild);
        bool last = Has(Pseudo.LastChild) || Has(Pseudo.OnlyChild);

        if (first && (StyleSelectorDetail.PositionAmongSiblings(element, false, false) != 1))
        {
            return false;
        }

        if (last && (StyleSelectorDetail.PositionAmongSiblings(element, false, true) != 1))
        {
            return false;
        }

        if (Has(Pseudo.FirstOfType)
            && (StyleSelectorDetail.PositionAmongSiblings(element, true, false) != 1))
        {
            return false;
        }

        if (Has(Pseudo.LastOfType)
            && (StyleSelectorDetail.PositionAmongSiblings(element, true, true) != 1))
        {
            return false;
        }

        return true;

        bool Has(uint flag) => (wanted & flag) != 0;

        bool Forcing(uint state) => (forced & state) != 0;
    }

    /// Reads one compound: its tag, `#id`, `.classes`, `[attributes]`, `:pseudo-classes` and
    /// `::part`.
    ///
    /// A CHARACTER NO SELECTOR HAS MAKES IT MATCH NOTHING, and the parse goes on rather than
    /// stopping, so one bad compound cannot swallow the rest of the fragment's meaning.
    ///
    /// AFTER A PART, A PSEUDO-CLASS IS THE PART'S OWN STATE, and only `:hover` and `:active`
    /// exist there: those are the states a widget reports for a part. Anything else matches
    /// nothing rather than being read as the widget's.
    private void Parse(ReadOnlySpan<char> fragment)
    {
        int i = 0;
        int n = fragment.Length;

        while (i < n)
        {
            char c = fragment[i];
            if (c == '#')
            {
                i++;
                m_id = ParseUtil.ReadIdent(fragment, ref i).ToString();
            }
            else if (c == '.')
            {
                i++;
                m_classes.Add(ParseUtil.ReadIdent(fragment, ref i).ToString());
            }
            else if (c == '[')
            {
                m_attributes.Add(StyleSelectorDetail.ParseAttribute(
                    Enclosed(fragment, ref i, '[', ']')));
            }
            else if (c == ':')
            {
                if ((i + 1 < n) && (fragment[i + 1] == ':'))
                {
                    i += 2;
                    m_pseudoElement = ParseUtil.ReadIdent(fragment, ref i).ToString();
                }
                else if (m_pseudoElement.Length != 0)
                {
                    // The part's own state. See the method comment.
                    i++;
                    ReadOnlySpan<char> name = ParseUtil.ReadIdent(fragment, ref i);
                    if (name.Equals("hover", StringComparison.Ordinal))
                    {
                        m_partPseudo |= Pseudo.Hover;
                    }
                    else if (name.Equals("active", StringComparison.Ordinal))
                    {
                        m_partPseudo |= Pseudo.Active;
                    }
                    else
                    {
                        m_never = true;
                    }
                }
                else
                {
                    i++;
                    ReadOnlySpan<char> name = ParseUtil.ReadIdent(fragment, ref i);
                    if ((i < n) && (fragment[i] == '('))
                    {
                        ApplyPseudo(name, Enclosed(fragment, ref i, '(', ')'), true);
                    }
                    else
                    {
                        ApplyPseudo(name, default, false);
                    }
                }
            }
            else if (c == '*')
            {
                // Universal: no tag constraint.
                i++;
            }
            else if (ParseUtil.IsIdentChar(c))
            {
                m_tag = ParseUtil.ReadIdent(fragment, ref i).ToString();
            }
            else
            {
                // A character no selector has. See the method comment.
                m_never = true;
                i++;
            }
        }

        ComputeSpecificity();

    }

    /// The text inside a bracket pair starting at `i`, leaving `i` after the closing one.
    ///
    /// A PARAMETER RATHER THAN A CAPTURE: a local function may not close over a span, so the
    /// fragment and the cursor are passed in.
    private ReadOnlySpan<char> Enclosed(ReadOnlySpan<char> fragment, ref int i, char opening,
        char closing)
    {
        int n = fragment.Length;
        int start = i + 1;
        int depth = 0;
        char quote = ' ';
        for (; i < n; i++)
        {
            char c = fragment[i];
            if (quote != ' ')
            {
                if (c == quote)
                {
                    quote = ' ';
                }

                continue;
            }

            if ((c == '"') || (c == '\''))
            {
                quote = c;
            }
            else if (c == opening)
            {
                depth++;
            }
            else if ((c == closing) && (--depth == 0))
            {
                i++;
                return fragment[start..(i - 1)];
            }
        }

        // Unclosed.
        m_never = true;
        return (n > start) ? fragment[start..n] : default;
    }

    /// One `:name` or `:name(argument)`.
    ///
    /// THE NESTING DEPTH IS MEASURED BEFORE ANYTHING IS PARSED, so a selector past the limit
    /// matches nothing and is never parsed at all: a sheet cannot drive the parser into deep
    /// recursion by nesting `:is()` inside itself.
    ///
    /// AN EMPTY ARGUMENT LIST MATCHES NOTHING rather than matching everything, which is what
    /// `:is()` with nothing in it would otherwise do.
    private void ApplyPseudo(ReadOnlySpan<char> name, ReadOnlySpan<char> argument,
        bool functional)
    {
        if (!functional)
        {
            foreach ((string named, uint flag) in StyleSelectorDetail.PseudoNames)
            {
                if (name.Equals(named, StringComparison.Ordinal))
                {
                    m_pseudo |= flag;
                    return;
                }
            }

            // An unknown pseudo-class matches nothing.
            m_never = true;
            return;
        }

        if (name.Equals("not", StringComparison.Ordinal))
        {
            Selectors(argument, m_not);
        }
        else if (name.Equals("is", StringComparison.Ordinal)
            || name.Equals("matches", StringComparison.Ordinal))
        {
            Selectors(argument, m_is);
        }
        else if (name.Equals("where", StringComparison.Ordinal))
        {
            Selectors(argument, m_where);
        }
        else if (name.Equals("nth-child", StringComparison.Ordinal)
            || name.Equals("nth-last-child", StringComparison.Ordinal)
            || name.Equals("nth-of-type", StringComparison.Ordinal)
            || name.Equals("nth-last-of-type", StringComparison.Ordinal))
        {
            NthPattern? nth = StyleSelectorDetail.ParseNth(argument);
            if (!nth.HasValue)
            {
                m_never = true;
                return;
            }

            NthPattern pattern = nth.Value;
            pattern.OfType = name.Equals("nth-of-type", StringComparison.Ordinal)
                || name.Equals("nth-last-of-type", StringComparison.Ordinal);
            pattern.FromEnd = name.Equals("nth-last-child", StringComparison.Ordinal)
                || name.Equals("nth-last-of-type", StringComparison.Ordinal);
            m_nths.Add(pattern);
        }
        else if (name.Equals("lang", StringComparison.Ordinal))
        {
            // `:lang(pt)` matches pt and pt-BR; a list matches any.
            List<Range> parts = [];
            StyleSelector.SplitList(argument, parts);
            foreach (Range p in parts)
            {
                ReadOnlySpan<char> lang = ParseUtil.Trim(argument[p]);
                if (lang.Length != 0)
                {
                    m_langs.Add(lang.ToString());
                }
            }

            if (m_langs.Count == 0)
            {
                m_never = true;
            }
        }
        else
        {
            // An unknown function.
            m_never = true;
        }

    }

    /// The selector list inside `:not()`, `:is()` or `:where()`.
    ///
    /// A PARAMETER RATHER THAN A CAPTURE, for the same reason as Enclosed.
    private void Selectors(ReadOnlySpan<char> argument, List<StyleSelector> into)
    {
        // The depth is measured before anything is parsed. See ApplyPseudo.
        int nesting = 0;
        int deepest = 0;
        foreach (char c in argument)
        {
            if (c == '(')
            {
                deepest = Diligent.Core.Math.Max(deepest, ++nesting);
            }
            else if ((c == ')') && (nesting > 0))
            {
                nesting--;
            }
        }

        if (deepest > MaxSelectorNesting)
        {
            m_never = true;
            return;
        }

        List<Range> parts = [];
        StyleSelector.SplitList(argument, parts);
        foreach (Range p in parts)
        {
            into.Add(new StyleSelector(argument[p]));
        }

        if (into.Count == 0)
        {
            m_never = true;
        }
    }

    /// Its CSS specificity. See the file comment on the two pseudo sets being counted apart.
    private void ComputeSpecificity()
    {
        long s = 0;
        if (m_id.Length != 0)
        {
            s += StyleSelectorDetail.SpecificityId;
        }

        long classes = m_classes.Count + m_attributes.Count + m_nths.Count
            + ((m_langs.Count == 0) ? 0 : 1);

        // Counted apart: the two sets use the same bits. See the file comment.
        foreach (uint set in new[] { m_pseudo, m_partPseudo })
        {
            uint pseudo = set;
            while (pseudo != 0)
            {
                classes += pseudo & 1u;
                pseudo >>= 1;
            }
        }

        s += classes * StyleSelectorDetail.SpecificityClass;
        if (m_tag.Length != 0)
        {
            s += StyleSelectorDetail.SpecificityTag;
        }

        if (m_pseudoElement.Length != 0)
        {
            // A pseudo-element counts as a type.
            s += StyleSelectorDetail.SpecificityTag;
        }

        // :not() and :is() add their most specific argument's; :where() adds nothing.
        m_specificity = s + Most(m_not) + Most(m_is);

        static long Most(List<StyleSelector> list)
        {
            long best = 0;
            foreach (StyleSelector sel in list)
            {
                // SYSTEM'S Max, not the engine's: Diligent.Core.Math carries int and float
                // overloads and a specificity is a long, which would narrow to float here.
                best = System.Math.Max(best, sel.Specificity);
            }

            return best;
        }
    }
}
