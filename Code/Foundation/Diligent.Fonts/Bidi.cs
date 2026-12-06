using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Fonts;

/// A paragraph's resolved embedding levels, one per character: even reads left to right, odd right
/// to left; the paragraph's own level is its base direction.
public sealed class BidiLevels
{
    public List<byte> Levels { get; } = [];

    public byte ParagraphLevel { get; set; }
}

/// Characters [Start, End) of a paragraph at one level: a run of a line, in visual order.
[NoAlloc]
public struct BidiRun
{
    public int Start;
    public int End;
    public byte Level;

    public readonly bool RightToLeft => (Level & 1) != 0;
}

/// Resolves the embedding levels of a paragraph (UAX #9 up to rule I2): the part of the
/// bidirectional algorithm that needs the Unicode data, behind this interface.
public interface IBidiResolver
{
    /// The levels of one paragraph (no paragraph separator inside), its base direction given, or
    /// (Auto) taken from its first strong character.
    void Resolve(ReadOnlySpan<uint> codepoints, TextDirection baseDirection, BidiLevels outLevels);
}

/// The process-wide resolver shapers use. A resolver keeps no state between calls, so one instance
/// serves every shaper and thread; its owner installs it and removes it before it goes. Null with
/// none installed: a line is one run in the request's direction.
public static class BidiResolverFactory
{
    /// BORROWED: the owner installs and removes it.
    private static IBidiResolver? s_resolver;

    public static IBidiResolver? Resolver => s_resolver;

    public static void Install(IBidiResolver? resolver) => s_resolver = resolver;

    public static void Remove(IBidiResolver resolver)
    {
        if (ReferenceEquals(s_resolver, resolver))
        {
            s_resolver = null;
        }
    }
}

/// Lays a line out in visual runs from its paragraph's levels: rules L1 and L2 of UAX #9, simple
/// enough to keep here rather than behind the resolver.
public static class BidiReorder
{
    /// Whitespace for rule L1: a line's trailing whitespace takes the paragraph's level.
    public static bool IsWhitespace(uint codepoint) =>
        (codepoint == ' ') || (codepoint == '\t') || (codepoint == 0xA0) || (codepoint == 0x2000)
        || (codepoint == 0x3000) || ((codepoint >= 0x2001) && (codepoint <= 0x200A));

    /// The visual runs of characters [start, end) of a paragraph: its line's trailing whitespace at
    /// the paragraph level (L1), then every maximal sequence at or above each level reversed, from
    /// the highest level down to the lowest odd one (L2). Runs come out left to right.
    public static void ReorderLine(BidiLevels paragraph, ReadOnlySpan<uint> codepoints, int start,
        int end, List<BidiRun> outRuns)
    {
        outRuns.Clear();
        if ((start >= end) || (end > paragraph.Levels.Count))
        {
            return;
        }

        List<byte> levels = [];
        for (int i = start; i < end; i++)
        {
            levels.Add(paragraph.Levels[i]);
        }

        for (int i = end;
            (i > start) && ((i - 1) < codepoints.Length) && IsWhitespace(codepoints[i - 1]);
            i--)
        {
            levels[i - 1 - start] = paragraph.ParagraphLevel;
        }

        // Logical runs of one level.
        byte highest = 0;
        byte lowestOdd = 0xFF;
        for (int i = 0; i < levels.Count;)
        {
            int j = i + 1;
            while ((j < levels.Count) && (levels[j] == levels[i]))
            {
                j++;
            }

            BidiRun run = new BidiRun
            {
                Start = start + i,
                End = start + j,
                Level = levels[i],
            };

            outRuns.Add(run);
            highest = (run.Level > highest) ? run.Level : highest;
            if ((run.Level & 1) != 0)
            {
                lowestOdd = (run.Level < lowestOdd) ? run.Level : lowestOdd;
            }

            i = j;
        }

        if (lowestOdd == 0xFF)
        {
            return; // all left to right
        }

        for (int level = highest; level >= lowestOdd; level--)
        {
            for (int i = 0; i < outRuns.Count;)
            {
                if (outRuns[i].Level < level)
                {
                    i++;
                    continue;
                }

                int j = i;
                while ((j < outRuns.Count) && (outRuns[j].Level >= level))
                {
                    j++;
                }

                for (int a = i, b = j; (a + 1) < b; a++, b--)
                {
                    (outRuns[a], outRuns[b - 1]) = (outRuns[b - 1], outRuns[a]);
                }

                i = j;
            }
        }
    }
}
