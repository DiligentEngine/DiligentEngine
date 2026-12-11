using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Core;

namespace Diligent.GUI;

// A chain of compound selectors joined by combinators, and the matching that walks it.
//
// MATCHING RUNS RIGHT TO LEFT AND BACKTRACKS, as CSS's does. The rightmost compound is tested
// against the element, and each compound before it against a widget its combinator relates to the
// one on its right; a descendant or general-sibling step tries every candidate, so `a b` finds any
// matching ancestor rather than only the parent. Starting from the left would mean searching the
// whole subtree for a subject.
//
// THE ANCESTOR KEYS ARE A FILTER, NOT AN ANSWER. They are hashes of the names a subject's
// ancestors must carry, taken only from compounds a CHILD or DESCENDANT step relates to the one on
// their right: in `a + b > c` the `a` is only a sibling of c's parent, so it is not an ancestor key.
// A restyle keeps the names above it in an AncestorFilter and uses these to turn a rule away
// without walking up at all.
//
// RELATION STATES ARE WHAT MAKES A RESTYLE NARROW. A state a selector reads through an ancestor,
// as `:hover x` does, means a change of that state restyles the subtree; read through an earlier
// sibling, as `:checked + x`, it restyles the later siblings. Collecting them per selector is what
// lets the manager restyle a subtree rather than the tree.
//
// A NESTED SELECTOR'S STATES CANNOT BE PLACED ON ONE WIDGET. `:is()` and `:not()` match anywhere
// in their argument, so a state read inside one is reported as unplaced and costs any widget's
// subtree, which is what every ancestor read used to cost before the rest of this was narrowed.
//
// A SIBLING READ ABOVE A DESCENDANT STEP REACHES FURTHER THAN THE SIBLINGS. In
// `.row:first-child .label`, rearranging a parent's children changes what matches INSIDE a row,
// not only which row matches; read at the subject alone it changes the children only. That is the
// difference ForEachSiblingReadAbove reports.

public partial class StyleSelector
{
    public const int AncestorKeyCount = 4;

    private readonly List<StyleSelectorRule> m_rules = [];
    private AncestorKeyBuffer m_ancestorKeys;
    private long m_specificity;
    private byte m_ancestorKeyCount;

    public StyleSelector()
    {
    }

    public StyleSelector(ReadOnlySpan<char> selector) => Parse(selector);

    public long Specificity => m_specificity;

    public bool IsEmpty => m_rules.Count == 0;

    public int RuleCount => m_rules.Count;

    /// Whether it can match nothing: a compound names a pseudo-class or function the GUI does
    /// not know, or does not parse. A cook warns of these.
    public bool IsNever
    {
        get
        {
            foreach (StyleSelectorRule rule in m_rules)
            {
                if (rule.IsNever)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// The pseudo-element of the subject, meaning rightmost, compound; empty for a normal
    /// selector.
    public string PseudoElement =>
        (m_rules.Count != 0) ? m_rules[^1].PseudoElement : string.Empty;

    /// The part's own states the subject asks for; none for a normal selector.
    public uint PartPseudoClasses => (m_rules.Count != 0) ? m_rules[^1].PartPseudoClasses : 0;

    /// Whether it reads a widget's siblings anywhere, nested selectors included: a change to the
    /// children's arrangement can then change what it matches.
    public bool ReadsSiblings
    {
        get
        {
            for (int i = 0; i < m_rules.Count; i++)
            {
                StyleSelectorRule rule = m_rules[i];
                Combinator c = rule.Combinator;
                if (rule.ReadsPosition
                    || ((i > 0) && ((c == Combinator.Adjacent) || (c == Combinator.Sibling))))
                {
                    return true;
                }

                for (int k = 0; k < rule.NestedCount; k++)
                {
                    if (rule.GetNested(k).ReadsSiblings)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    /// A comma-separated list split at its top level, its parts trimmed and empty ones dropped.
    /// Commas inside parentheses, brackets or quotes stay.
    public static void SplitList(ReadOnlySpan<char> list, List<Range> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        int start = 0;
        int depth = 0;
        char quote = '\0';
        for (int i = 0; i <= list.Length; i++)
        {
            char c = (i < list.Length) ? list[i] : ',';
            if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }

                continue;
            }

            if ((c == '"') || (c == '\''))
            {
                quote = c;
            }
            else if ((c == '(') || (c == '['))
            {
                depth++;
            }
            else if ((c == ')') || (c == ']'))
            {
                depth--;
            }
            else if ((c == ',') && (depth <= 0))
            {
                ReadOnlySpan<char> part = ParseUtil.Trim(list[start..i]);
                if (part.Length != 0)
                {
                    // The trimmed extent inside the original span.
                    int offset = start + list[start..i].IndexOf(part[0]);
                    outParts.Add(new Range(offset, offset + part.Length));
                }

                start = i + 1;
            }
        }
    }

    /// The widget a combinator steps to.
    public static UIWidget? AsWidget(Node? n) => n as UIWidget;

    public static UIWidget? PreviousSibling(UIWidget element)
    {
        ArgumentNullException.ThrowIfNull(element);

        Node? parent = element.Parent;
        if (parent == null)
        {
            return null;
        }

        int i = parent.GetChildIndex(element);
        while (i > 0)
        {
            i--;
            if (AsWidget(parent.GetChildAt(i)) is UIWidget w)
            {
                return w;
            }
        }

        return null;
    }

    /// Makes this a copy of `other`, every compound included.
    public void Set(StyleSelector other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        m_rules.Clear();
        foreach (StyleSelectorRule rule in other.m_rules)
        {
            StyleSelectorRule copy = new StyleSelectorRule();
            copy.Set(rule);
            m_rules.Add(copy);
        }

        m_specificity = other.m_specificity;
        m_ancestorKeys = other.m_ancestorKeys;
        m_ancestorKeyCount = other.m_ancestorKeyCount;
    }

    public StyleSelectorRule RuleAt(int i) => m_rules[i];

    /// Hashes of names its subject's ancestors must carry. See the file comment.
    public ReadOnlySpan<ulong> AncestorKeys =>
        ((ReadOnlySpan<ulong>)m_ancestorKeys)[..m_ancestorKeyCount];

    /// Whether `element` matches: the rightmost compound matches it and each one before matches a
    /// widget its combinator relates it to, trying every candidate.
    public bool Select(UIWidget element, bool applyPseudo = true) =>
        (m_rules.Count != 0) && MatchAt(m_rules.Count - 1, element, applyPseudo);

    /// The states this selector reads through an ancestor and through an earlier sibling. See the
    /// file comment. `outer` is where the whole selector sits, so a selector inside a compound
    /// that is itself an ancestor's counts every state it reads there.
    public void CollectRelationStates(ref uint ancestor, ref uint sibling, uint outer = 0,
        bool outerIsSibling = false)
    {
        for (int i = 0; i < m_rules.Count; i++)
        {
            StyleSelectorRule rule = m_rules[i];
            bool subject = (i + 1) == m_rules.Count;
            uint states = rule.PseudoClasses & Pseudo.DynamicPseudoClasses;
            uint nestedAncestor = 0;
            uint nestedSibling = 0;

            if (subject)
            {
                if (outer != 0)
                {
                    if (outerIsSibling)
                    {
                        sibling |= states;
                    }
                    else
                    {
                        ancestor |= states;
                    }
                }

                for (int k = 0; k < rule.NestedCount; k++)
                {
                    rule.GetNested(k).CollectRelationStates(ref ancestor, ref sibling, outer,
                        outerIsSibling);
                }

                continue;
            }

            Combinator next = m_rules[i + 1].Combinator;
            bool viaSibling = (next == Combinator.Adjacent) || (next == Combinator.Sibling);
            for (int k = 0; k < rule.NestedCount; k++)
            {
                rule.GetNested(k).CollectRelationStates(ref nestedAncestor, ref nestedSibling, 1,
                    viaSibling);
            }

            uint read = states | nestedAncestor | nestedSibling | AllDynamic(rule);
            if (viaSibling)
            {
                sibling |= read;
            }
            else
            {
                ancestor |= read;
            }
        }
    }

    /// Calls `f` for each compound that reads siblings with a child or descendant step below it.
    /// See the file comment.
    public void ForEachSiblingReadAbove(Action<StyleSelectorRule> f)
    {
        ArgumentNullException.ThrowIfNull(f);

        int n = m_rules.Count;
        for (int i = 0; i < n; i++)
        {
            StyleSelectorRule rule = m_rules[i];
            bool nested = false;
            for (int k = 0; k < rule.NestedCount; k++)
            {
                StyleSelector s = rule.GetNested(k);
                nested = nested || s.ReadsSiblings;
                s.ForEachSiblingReadAbove(f);
            }

            bool reads = rule.ReadsPosition || nested
                || ((i > 0) && BySibling(rule.Combinator))
                || (((i + 1) < n) && BySibling(m_rules[i + 1].Combinator));
            if (!reads)
            {
                continue;
            }

            for (int j = i + 1; j < n; j++)
            {
                if (!BySibling(m_rules[j].Combinator))
                {
                    f(rule);
                    break;
                }
            }
        }

        static bool BySibling(Combinator c) =>
            (c == Combinator.Adjacent) || (c == Combinator.Sibling);
    }

    /// Calls `f` for each compound whose own states it reads through a descendant or child step.
    /// What nested selectors read goes into `unplaced`. See the file comment.
    public void ForEachStateReadAbove(Action<StyleSelectorRule, uint> f, ref uint unplaced)
    {
        ArgumentNullException.ThrowIfNull(f);

        for (int i = 0; i < m_rules.Count; i++)
        {
            StyleSelectorRule rule = m_rules[i];
            uint nestedAncestor = 0;
            uint nestedSibling = 0;
            for (int k = 0; k < rule.NestedCount; k++)
            {
                rule.GetNested(k).CollectRelationStates(ref nestedAncestor, ref nestedSibling, 1,
                    false);
            }

            if ((nestedAncestor | nestedSibling) != 0)
            {
                unplaced |= nestedAncestor | nestedSibling | AllDynamic(rule);
            }

            if ((i + 1) == m_rules.Count)
            {
                continue;
            }

            Combinator next = m_rules[i + 1].Combinator;
            if ((next == Combinator.Adjacent) || (next == Combinator.Sibling))
            {
                // A sibling's state: CollectRelationStates restyles the later siblings for it.
                continue;
            }

            uint states = rule.PseudoClasses & Pseudo.DynamicPseudoClasses;
            if (states != 0)
            {
                f(rule, states);
            }
        }
    }

    /// Every dynamic state a compound's nested selectors read, at any position.
    private static uint AllDynamic(StyleSelectorRule rule)
    {
        uint all = 0;
        for (int k = 0; k < rule.NestedCount; k++)
        {
            StyleSelector nested = rule.GetNested(k);
            for (int r = 0; r < nested.RuleCount; r++)
            {
                StyleSelectorRule inner = nested.RuleAt(r);
                all |= (inner.PseudoClasses & Pseudo.DynamicPseudoClasses) | AllDynamic(inner);
            }
        }

        return all;
    }

    /// Right to left, backtracking. See the file comment.
    private bool MatchAt(int i, UIWidget element, bool applyPseudo)
    {
        if (!m_rules[i].Matches(element, applyPseudo))
        {
            return false;
        }

        if (i == 0)
        {
            return true;
        }

        switch (m_rules[i].Combinator)
        {
            case Combinator.Child:
            {
                UIWidget? parent = AsWidget(element.Parent);
                return (parent != null) && MatchAt(i - 1, parent, applyPseudo);
            }

            case Combinator.Descendant:
                for (Node? n = element.Parent; n != null; n = n.Parent)
                {
                    if ((AsWidget(n) is UIWidget w) && MatchAt(i - 1, w, applyPseudo))
                    {
                        return true;
                    }
                }

                return false;

            case Combinator.Adjacent:
            {
                UIWidget? previous = PreviousSibling(element);
                return (previous != null) && MatchAt(i - 1, previous, applyPseudo);
            }

            case Combinator.Sibling:
                for (UIWidget? s = PreviousSibling(element); s != null;
                    s = PreviousSibling(s))
                {
                    if (MatchAt(i - 1, s, applyPseudo))
                    {
                        return true;
                    }
                }

                return false;

            default:
                return false;
        }
    }

    /// Splits the selector into compounds and their combinators, then sums the specificity and
    /// takes the ancestor keys. See the file comment on which compounds give keys.
    private void Parse(ReadOnlySpan<char> selector)
    {
        int i = 0;
        int n = selector.Length;

        // Relates the next fragment to the previous.
        Combinator combinator = Combinator.Descendant;

        while (i < n)
        {
            while ((i < n) && ParseUtil.IsWhiteSpace(selector[i]))
            {
                i++;
            }

            if (i >= n)
            {
                break;
            }

            char c = selector[i];
            if ((c == '>') || (c == '+') || (c == '~'))
            {
                combinator = (c == '>') ? Combinator.Child
                    : ((c == '+') ? Combinator.Adjacent : Combinator.Sibling);
                i++;
                continue;
            }

            // A compound runs to the next whitespace or combinator outside brackets and quotes.
            int start = i;
            int depth = 0;
            char quote = '\0';
            while (i < n)
            {
                char d = selector[i];
                if (quote != '\0')
                {
                    if (d == quote)
                    {
                        quote = '\0';
                    }
                }
                else if ((d == '"') || (d == '\''))
                {
                    quote = d;
                }
                else if ((d == '(') || (d == '['))
                {
                    depth++;
                }
                else if ((d == ')') || (d == ']'))
                {
                    depth--;
                }
                else if ((depth <= 0) && (ParseUtil.IsWhiteSpace(d) || (d == '>') || (d == '+')
                    || (d == '~')))
                {
                    break;
                }

                i++;
            }

            m_rules.Add(new StyleSelectorRule(selector[start..i], combinator));
            combinator = Combinator.Descendant;
        }

        m_specificity = 0;
        foreach (StyleSelectorRule rule in m_rules)
        {
            m_specificity += rule.Specificity;
        }

        m_ancestorKeyCount = 0;
        for (int r = m_rules.Count - 1; r >= 1; r--)
        {
            Combinator c = m_rules[r].Combinator;
            if ((c != Combinator.Child) && (c != Combinator.Descendant))
            {
                continue;
            }

            StyleSelectorRule ancestor = m_rules[r - 1];
            Key(ancestor.Id);
            foreach (string cls in ancestor.Classes)
            {
                Key(cls);
            }

            Key(ancestor.Tag);
        }

        void Key(ReadOnlySpan<char> name)
        {
            if ((name.Length != 0) && (m_ancestorKeyCount < AncestorKeyCount))
            {
                m_ancestorKeys[m_ancestorKeyCount++] = Hashing.HashText(name);
            }
        }
    }

    /// The ancestor keys, in the selector rather than on the heap.
    [InlineArray(AncestorKeyCount)]
    private struct AncestorKeyBuffer
    {
        private ulong m_element;
    }
}
