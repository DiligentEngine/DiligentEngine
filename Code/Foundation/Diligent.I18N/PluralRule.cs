using System;
using System.Collections.Generic;

namespace Diligent.I18N;

/// CLDR's plural categories, in its order (the order rules are tried in).
public enum PluralCategory : byte
{
    Zero,
    One,
    Two,
    Few,
    Many,
    Other,
}

/// The categories' count and their CLDR names.
///
/// A static class beside the enum, where the Beef put the constant, the name table and FromName
/// INSIDE it: a C# enum holds nothing but its members.
public static class PluralCategories
{
    public const int Count = 6;

    private static readonly string[] Names = ["zero", "one", "two", "few", "many", "other"];

    /// The category's name as CLDR and the tables write it ("zero" ... "other").
    public static string Name(this PluralCategory category) => Names[(int)category];

    /// The category a name means; false for a name that is none.
    public static bool FromName(ReadOnlySpan<char> name, out PluralCategory category)
    {
        for (int i = 0; i < Count; i++)
        {
            if (name.SequenceEqual(Names[i]))
            {
                category = (PluralCategory)i;
                return true;
            }
        }

        category = PluralCategory.Other;
        return false;
    }
}

/// Why a rule did not parse: what, and where in its text.
public sealed class PluralRuleError
{
    public string Message = string.Empty;
    public int Position;
}

/// A language's plural rule, as data a string table carries: for each category it uses but
/// `other`, a condition in CLDR's rule syntax for integer counts ("one: n = 1; few: n % 10 =
/// 2..4 and n % 100 != 12..14"). Parsed once, when set (a rule that does not parse is refused with
/// its position), then evaluated per count: the conditions in CLDR's category order, the first
/// that holds chosen, else other.
///
/// The syntax: a condition is relations joined by `and` (binding tighter) and `or`; a relation is
/// an operand (`n`, or `i`, the same for integers) optionally `% &lt;value&gt;`, then `=` or `!=`,
/// then a list of values and ranges (`2..4, 22..24`). Fractions (CLDR's v, f, t) are deferred.
public sealed class PluralRule
{
    /// One per category but other; null where the rule gives none.
    private readonly Condition?[] m_conditions = new Condition?[PluralCategories.Count - 1];

    private string m_source = string.Empty;

    /// The text it was parsed from.
    public string Source => m_source;

    /// Parses a whole rule ("one: n = 1; few: ..."); categories may come in any order, `other`
    /// takes no condition and may be left out, an empty rule means everything is other. False,
    /// with `error`, when it does not parse; the rule is then unchanged.
    public bool Parse(ReadOnlySpan<char> source, PluralRuleError? error = null)
    {
        Condition?[] parsed = new Condition?[PluralCategories.Count - 1];
        Parser parser = new Parser(source);
        parser.SkipSpace();
        while (!parser.AtEnd && !parser.Failed)
        {
            int nameAt = parser.At;
            ReadOnlySpan<char> name = parser.Word();
            PluralCategory category = PluralCategory.Other;
            if (name.IsEmpty || !PluralCategories.FromName(name, out category))
            {
                parser.Fail("a category name (zero, one, two, few, many, other)", nameAt);
            }
            else if ((category != PluralCategory.Other) && (parsed[(int)category] != null))
            {
                parser.Fail("a category given once", nameAt);
            }

            parser.Expect(':');
            if (parser.Failed)
            {
                break;
            }

            if (category == PluralCategory.Other)
            {
                // Other holds whatever the rest does not; a condition there is ignored.
                parser.SkipSpace();
                while (!parser.AtEnd && (parser.Peek != ';'))
                {
                    parser.At++;
                }
            }
            else
            {
                Condition condition = new Condition();
                parsed[(int)category] = condition;
                parser.ParseCondition(condition);
            }

            parser.SkipSpace();
            if (!parser.AtEnd && !parser.Failed)
            {
                parser.Expect(';');
                parser.SkipSpace();
            }
        }

        if (parser.Failed)
        {
            if (error != null)
            {
                error.Message = parser.Message;
                error.Position = parser.FailedAt;
            }

            return false;
        }

        for (int i = 0; i < m_conditions.Length; i++)
        {
            m_conditions[i] = parsed[i];
        }

        m_source = source.ToString();
        return true;
    }

    /// The category of count `n` (a negative count counts as its magnitude).
    public PluralCategory CategoryOf(long n)
    {
        ulong value = (n < 0) ? ((ulong)(-(n + 1)) + 1) : (ulong)n;
        for (int i = 0; i < m_conditions.Length; i++)
        {
            Condition? condition = m_conditions[i];
            if ((condition != null) && condition.Holds(value))
            {
                return (PluralCategory)i;
            }
        }

        return PluralCategory.Other;
    }

    /// Whether the rule has a condition for the category (other always counts as used).
    public bool Uses(PluralCategory category) =>
        (category == PluralCategory.Other) || (m_conditions[(int)category] != null);

    private struct Range
    {
        public ulong Low;
        public ulong High;
    }

    private struct Relation
    {
        /// Nought for none.
        public ulong Modulo;
        public bool Equal;

        /// Whether this relation starts an `or` alternative; the ones after it, up to the next
        /// that does, are joined by `and`.
        public bool StartsAlternative;
        public int RangeStart;
        public int RangeCount;
    }

    /// One category's condition, flat: its relations in order, and the ranges they index.
    private sealed class Condition
    {
        public List<Relation> Relations { get; } = [];

        public List<Range> Ranges { get; } = [];

        public bool Holds(ulong n)
        {
            // Alternatives in turn; within one, every relation must hold. Indexed, because the
            // first relation is the one case where starting an alternative does not end a
            // previous one: Beef read that off its loop's own Index.
            bool alternativeHolds = false;
            for (int i = 0; i < Relations.Count; i++)
            {
                Relation relation = Relations[i];
                if (relation.StartsAlternative)
                {
                    if (alternativeHolds && (i > 0))
                    {
                        return true;
                    }

                    alternativeHolds = true;
                }

                if (!alternativeHolds)
                {
                    continue;
                }

                ulong value = (relation.Modulo != 0) ? (n % relation.Modulo) : n;
                bool inRanges = false;
                for (int r = relation.RangeStart;
                    r < relation.RangeStart + relation.RangeCount;
                    r++)
                {
                    inRanges = inRanges
                        || ((value >= Ranges[r].Low) && (value <= Ranges[r].High));
                }

                if (inRanges != relation.Equal)
                {
                    alternativeHolds = false;
                }
            }

            return alternativeHolds;
        }
    }

    /// A `ref struct`, because it holds a span of the rule's text.
    private ref struct Parser
    {
        public ReadOnlySpan<char> Text;
        public int At;
        public bool Failed;
        public int FailedAt;

        /// What was expected, once it failed. A `string` the parser sets, where the Beef was
        /// handed a String to append into.
        public string Message;

        public Parser(ReadOnlySpan<char> text)
        {
            Text = text;
            At = 0;
            Failed = false;
            FailedAt = 0;
            Message = string.Empty;
        }

        public bool AtEnd => At >= Text.Length;

        public char Peek => AtEnd ? '\0' : Text[At];

        public void SkipSpace()
        {
            while (!AtEnd && ((Text[At] == ' ') || (Text[At] == '\t') || (Text[At] == '\n')
                || (Text[At] == '\r')))
            {
                At++;
            }
        }

        public void Fail(string expected, int position)
        {
            if (Failed)
            {
                return;
            }

            Failed = true;
            Message = "expected " + expected;
            FailedAt = position;
        }

        public void Expect(char c)
        {
            SkipSpace();
            if (Peek != c)
            {
                Fail(c.ToString(), At);
                return;
            }

            At++;
        }

        public ReadOnlySpan<char> Word()
        {
            SkipSpace();
            int start = At;
            while (!AtEnd && (((Text[At] >= 'a') && (Text[At] <= 'z'))
                || ((Text[At] >= 'A') && (Text[At] <= 'Z'))))
            {
                At++;
            }

            return Text.Slice(start, At - start);
        }

        public ulong Number()
        {
            SkipSpace();
            if (AtEnd || (Text[At] < '0') || (Text[At] > '9'))
            {
                Fail("a number", At);
                return 0;
            }

            ulong value = 0;
            while (!AtEnd && (Text[At] >= '0') && (Text[At] <= '9'))
            {
                value = (value * 10) + (ulong)(Text[At] - '0');
                At++;
            }

            return value;
        }

        public bool TryWord(ReadOnlySpan<char> word)
        {
            SkipSpace();
            int save = At;
            if (Word().SequenceEqual(word))
            {
                return true;
            }

            At = save;
            return false;
        }

        public void ParseRelation(Condition condition, bool startsAlternative)
        {
            Relation relation = new Relation
            {
                Equal = true,
                StartsAlternative = startsAlternative,
                RangeStart = condition.Ranges.Count,
            };

            SkipSpace();
            int operandAt = At;
            ReadOnlySpan<char> operand = Word();
            if (!operand.SequenceEqual("n") && !operand.SequenceEqual("i"))
            {
                Fail("the operand n or i", operandAt);
                return;
            }

            SkipSpace();
            if (Peek == '%')
            {
                At++;
                relation.Modulo = Number();
                if (!Failed && (relation.Modulo == 0))
                {
                    Fail("a modulo above zero", At);
                }
            }

            SkipSpace();
            if ((Peek == '!') && (At + 1 < Text.Length) && (Text[At + 1] == '='))
            {
                relation.Equal = false;
                At += 2;
            }
            else if (Peek == '=')
            {
                At++;
            }
            else
            {
                Fail("= or !=", At);
                return;
            }

            while (true)
            {
                Range range = default;
                range.Low = range.High = Number();
                SkipSpace();
                if (!Failed && (Peek == '.') && (At + 1 < Text.Length) && (Text[At + 1] == '.'))
                {
                    At += 2;
                    range.High = Number();
                    if (!Failed && (range.High < range.Low))
                    {
                        Fail("a range from low to high", At);
                    }
                }

                if (Failed)
                {
                    return;
                }

                condition.Ranges.Add(range);
                SkipSpace();
                if (Peek != ',')
                {
                    break;
                }

                At++;
            }

            relation.RangeCount = condition.Ranges.Count - relation.RangeStart;
            condition.Relations.Add(relation);
        }

        public void ParseCondition(Condition condition)
        {
            while (true)
            {
                ParseRelation(condition, true);
                while (!Failed && TryWord("and"))
                {
                    ParseRelation(condition, false);
                }

                if (Failed)
                {
                    return;
                }

                if (!TryWord("or"))
                {
                    break;
                }
            }

            SkipSpace();
            if (!Failed && !AtEnd && (Peek != ';'))
            {
                Fail("and, or, ; or the end", At);
            }
        }
    }
}
