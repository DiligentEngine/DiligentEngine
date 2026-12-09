using System;
using System.Collections.Generic;
using Xunit;

namespace Diligent.GUI.Tests;

/// The two splitters every CSS value parser goes through: the top level split and the function
/// call split, taken out of StyleValue.bf so that Easing and Motion need not wait for the cycle.
///
/// NOT PORTED FROM A BEEF SUITE. The Beef checks these through StyleValuesTests, which builds
/// style values, so it sits inside the cycle. Everything that reads a sheet runs through these
/// two, so a quote or a nesting they get wrong is wrong everywhere, and they are checked here
/// directly.
public class ParseUtilTests
{
    private static List<string> Parts(string value, char separator)
    {
        List<Range> ranges = [];
        ParseUtil.SplitTopLevel(value, separator, ranges);

        List<string> parts = [];
        foreach (Range range in ranges)
        {
            parts.Add(value[range]);
        }

        return parts;
    }

    [Fact]
    public void ItSplitsOnTheSeparatorAndTrimsWhatItFinds()
    {
        Assert.Equal(["a", "b", "c"], Parts("a,b,c", ','));
        Assert.Equal(["a", "b", "c"], Parts("  a , b ,  c  ", ','));

        // Empty parts are dropped rather than handed back, so a trailing comma is not a part.
        Assert.Equal(["a", "b"], Parts("a,,b,", ','));
        Assert.Empty(Parts(string.Empty, ','));
        Assert.Empty(Parts("   ", ','));
        Assert.Equal(["only"], Parts("only", ','));
    }

    [Fact]
    public void ASpaceSeparatorSplitsAtAnyRunOfWhitespace()
    {
        Assert.Equal(["1px", "solid", "red"], Parts("1px solid red", ' '));
        Assert.Equal(["1px", "solid", "red"], Parts("1px   solid\tred", ' '));
        Assert.Equal(["1px", "solid"], Parts("  1px \n solid  ", ' '));
    }

    [Fact]
    public void ItSplitsOnlyAtTheTopLevel()
    {
        // The comma inside the parentheses belongs to the function, not to the list.
        Assert.Equal(["rgb(1, 2, 3)", "blue"], Parts("rgb(1, 2, 3), blue", ','));
        Assert.Equal(["calc(1px + (2px * 3))", "x"], Parts("calc(1px + (2px * 3)), x", ','));

        // And a space separator does not split inside them either, which is what a shorthand of
        // functions depends on.
        Assert.Equal(["translate(1px, 2px)", "rotate(3deg)"],
            Parts("translate(1px, 2px) rotate(3deg)", ' '));
    }

    [Fact]
    public void QuotesHoldTheirContentsTogether()
    {
        Assert.Equal(["\"a, b\"", "c"], Parts("\"a, b\", c", ','));
        Assert.Equal(["'a, b'", "c"], Parts("'a, b', c", ','));

        // A quote of the other kind inside one is content, not a quote.
        Assert.Equal(["\"it's\"", "c"], Parts("\"it's\", c", ','));

        // A space separator respects them too: a font family keeps its spaces.
        Assert.Equal(["\"Noto Sans\"", "sans-serif"], Parts("\"Noto Sans\" sans-serif", ' '));
    }

    [Fact]
    public void AFunctionCallComesApartIntoItsNameAndItsArguments()
    {
        Assert.True(ParseUtil.SplitFunction("rgb(1, 2, 3)", out Range name, out Range arguments));
        Assert.Equal("rgb", "rgb(1, 2, 3)"[name]);
        Assert.Equal("1, 2, 3", "rgb(1, 2, 3)"[arguments]);

        // Surrounding and inner whitespace is trimmed, the arguments kept as written.
        const string Spaced = "  calc( 1px + 2px )  ";
        Assert.True(ParseUtil.SplitFunction(Spaced, out Range spacedName,
            out Range spacedArguments));
        Assert.Equal("calc", Spaced[spacedName]);
        Assert.Equal("1px + 2px", Spaced[spacedArguments]);

        // A call taking nothing has a name and empty arguments.
        Assert.True(ParseUtil.SplitFunction("none()", out Range emptyName, out Range emptyArgs));
        Assert.Equal("none", "none()"[emptyName]);
        Assert.Equal(string.Empty, "none()"[emptyArgs]);
    }

    [Fact]
    public void WhatIsNotAFunctionCallIsRefused()
    {
        // No parentheses, nothing before them, and nothing closing them.
        Assert.False(ParseUtil.SplitFunction("rgb", out _, out _));
        Assert.False(ParseUtil.SplitFunction("(1, 2)", out _, out _));
        Assert.False(ParseUtil.SplitFunction("rgb(1, 2", out _, out _));
        Assert.False(ParseUtil.SplitFunction(string.Empty, out _, out _));

        // A close that is not last: the Beef wants the whole value to be the call.
        Assert.False(ParseUtil.SplitFunction("rgb(1, 2) solid", out _, out _));

        // And a refusal hands back nothing rather than something stale.
        Assert.False(ParseUtil.SplitFunction("rgb", out Range name, out Range arguments));
        Assert.Equal(default, name);
        Assert.Equal(default, arguments);
    }
}
