using System;
using System.Collections.Generic;
using Xunit;

namespace Diligent.Fonts.Tests;

/// The xunit collection for the suites that read or write the PROCESS WIDE bidi resolver.
///
/// BidiResolverFactory.Resolver is one slot for the whole process, which a host installs at start
/// up. The Beef ran its tests one at a time, so a suite that installed one and took it out again
/// could not be seen by another. xunit runs test CLASSES in parallel, and the suite that installs
/// it and the one that asserts nothing is installed read that same slot, so under a loaded run
/// they met and the second failed. One collection serialises them.
[CollectionDefinition(BidiResolverGlobal.Name)]
public sealed class BidiResolverGlobal
{
    public const string Name = "bidi resolver";
}

/// Laying a line out in visual runs from its levels: UAX #9 rules L1 and L2.
[Collection(BidiResolverGlobal.Name)]
public class BidiTests
{
    [Fact]
    public void ALinesRunsComeOutInVisualOrder()
    {
        List<BidiRun> runs = [];

        // Left to right with a right-to-left run inside: the runs stay in place.
        BidiLevels levels = new BidiLevels();
        uint[] text = ['a', 'b', 0x05D0, 0x05D1, 0x05D2, 'c'];
        Fill(levels, [0, 0, 1, 1, 1, 0]);
        BidiReorder.ReorderLine(levels, text, 0, 6, runs);
        Assert.Equal(3, runs.Count);
        Assert.Equal(0, runs[0].Start);
        Assert.Equal(2, runs[1].Start);
        Assert.True(runs[1].RightToLeft);
        Assert.Equal(5, runs[2].Start);

        // A right-to-left paragraph (level 1) with a left-to-right run (level 2) inside: the whole
        // line reverses, the inner run reversed back.
        BidiLevels rightToLeft = new BidiLevels { ParagraphLevel = 1 };
        Fill(rightToLeft, [1, 1, 2, 2, 1]);
        uint[] mixed = [0x05D0, ' ', 'a', 'b', 0x05D1];
        BidiReorder.ReorderLine(rightToLeft, mixed, 0, 5, runs);
        Assert.Equal(3, runs.Count);
        Assert.Equal(4, runs[0].Start); // the last character, leftmost
        Assert.Equal(2, runs[1].Start);
        Assert.False(runs[1].RightToLeft);
        Assert.Equal(0, runs[2].Start);

        // L1: a line's trailing space takes the paragraph's level.
        BidiLevels trailing = new BidiLevels();
        Fill(trailing, [1, 1, 1]);
        uint[] spaced = [0x05D0, 0x05D1, ' '];
        BidiReorder.ReorderLine(trailing, spaced, 0, 3, runs);
        Assert.Equal(2, runs.Count);
        Assert.Equal(2, runs[1].Start); // the space, at level 0, stays on the right
        Assert.False(runs[1].RightToLeft);
    }

    /// A range that is not a range, or one past the levels there are, answers nothing rather than
    /// reading off the end.
    [Fact]
    public void AnEmptyOrOverlongRangeProducesNoRuns()
    {
        List<BidiRun> runs = [];
        BidiLevels levels = new BidiLevels();
        Fill(levels, [0, 0]);
        uint[] text = ['a', 'b'];

        BidiReorder.ReorderLine(levels, text, 1, 1, runs);
        Assert.Empty(runs);

        BidiReorder.ReorderLine(levels, text, 0, 5, runs);
        Assert.Empty(runs);
    }

    /// The resolver is process wide and starts out absent, which is what makes a line one run in
    /// the request's own direction.
    [Fact]
    public void TheResolverIsInstalledAndRemovedByItsOwner()
    {
        Assert.Null(BidiResolverFactory.Resolver);

        FakeResolver resolver = new FakeResolver();
        BidiResolverFactory.Install(resolver);
        Assert.Same(resolver, BidiResolverFactory.Resolver);

        // Removing one that is not installed leaves the installed one alone.
        BidiResolverFactory.Remove(new FakeResolver());
        Assert.Same(resolver, BidiResolverFactory.Resolver);

        BidiResolverFactory.Remove(resolver);
        Assert.Null(BidiResolverFactory.Resolver);
    }

    private static void Fill(BidiLevels levels, ReadOnlySpan<byte> values)
    {
        levels.Levels.Clear();
        foreach (byte value in values)
        {
            levels.Levels.Add(value);
        }
    }

    private sealed class FakeResolver : IBidiResolver
    {
        public void Resolve(ReadOnlySpan<uint> codepoints, TextDirection baseDirection,
            BidiLevels outLevels)
        {
            outLevels.Levels.Clear();
            for (int i = 0; i < codepoints.Length; i++)
            {
                outLevels.Levels.Add(0);
            }
        }
    }
}
