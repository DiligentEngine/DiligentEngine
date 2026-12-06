using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.SVG.Tests;

/// Parsing colour strings.
public class SVGColorParserTests
{
    [Fact]
    public void SixDigitHexParses()
    {
        Expect("#ff0000", new Color(1, 0, 0, 1));
        Expect("#00FF00", new Color(0, 1, 0, 1));
        Expect("#000000", new Color(0, 0, 0, 1));
        Expect("#ffffff", new Color(1, 1, 1, 1));
    }

    /// The short form DOUBLES each nibble, so f becomes ff rather than f0. Without that, "#fff"
    /// would be a light grey rather than white.
    [Fact]
    public void ThreeDigitHexDoublesItsNibbles()
    {
        Expect("#fff", new Color(1, 1, 1, 1));
        Expect("#f00", new Color(1, 0, 0, 1));
        Expect("#abc", new Color(0xAA / 255.0f, 0xBB / 255.0f, 0xCC / 255.0f, 1));
    }

    [Fact]
    public void EightDigitHexCarriesAlpha()
    {
        Expect("#ff000080", new Color(1, 0, 0, 128 / 255.0f));
        Expect("#00000000", new Color(0, 0, 0, 0));
    }

    [Fact]
    public void TheFunctionalFormParses()
    {
        Expect("rgb(255, 0, 0)", new Color(1, 0, 0, 1));
        Expect("rgb(0,128,255)", new Color(0, 128 / 255.0f, 1, 1));
        Expect("rgb( 255 , 255 , 255 )", new Color(1, 1, 1, 1));
    }

    [Fact]
    public void NamedColoursParseWhateverTheirCase()
    {
        Expect("red", new Color(1, 0, 0, 1));
        Expect("RED", new Color(1, 0, 0, 1));
        Expect("Red", new Color(1, 0, 0, 1));
    }

    /// The keyword green is the DARK one; lime is full green. Reading the keyword as the obvious
    /// colour is a classic import bug.
    [Fact]
    public void GreenIsDarkAndLimeIsBright()
    {
        Expect("green", new Color(0, 128 / 255.0f, 0, 1));
        Expect("lime", new Color(0, 1, 0, 1));
    }

    /// Both spellings of the aliased names parse to the same colour.
    [Theory]
    [InlineData("cyan", "aqua")]
    [InlineData("magenta", "fuchsia")]
    [InlineData("gray", "grey")]
    public void TheAliasesAgree(string first, string second)
    {
        Assert.True(SVGColorParser.Parse(first).TryGetValue(out Color a));
        Assert.True(SVGColorParser.Parse(second).TryGetValue(out Color b));
        Assert.Equal(a, b);
    }

    /// Both parse to a fully transparent colour, so a caller that asked for no fill gets something
    /// that draws nothing rather than a parse failure.
    [Fact]
    public void NoneAndTransparentAreClear()
    {
        Expect("none", new Color(0, 0, 0, 0));
        Expect("transparent", new Color(0, 0, 0, 0));
    }

    [Fact]
    public void SurroundingSpaceIsIgnored()
    {
        Expect("  #ff0000  ", new Color(1, 0, 0, 1));
        Expect("\tred\t", new Color(1, 0, 0, 1));
    }

    /// Anything unrecognised FAILS rather than defaulting, so an importer can report it instead of
    /// silently drawing black.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("#")]
    [InlineData("#ff")]
    [InlineData("#fffff")]
    [InlineData("#gggggg")]
    [InlineData("rgb(")]
    [InlineData("rgb(1,2)")]
    [InlineData("notacolour")]
    [InlineData("hsl(0, 100%, 50%)")]
    public void UnrecognisedColoursFail(string text) =>
        Assert.True(SVGColorParser.Parse(text).IsError, $"'{text}' should not parse");

    private static bool Near(float a, float b, float epsilon = 0.005f) => Abs(a - b) <= epsilon;

    private static void Expect(string text, Color expected)
    {
        Assert.True(SVGColorParser.Parse(text).TryGetValue(out Color parsed),
            $"'{text}' did not parse");
        Assert.True(Near(parsed.R, expected.R) && Near(parsed.G, expected.G)
            && Near(parsed.B, expected.B) && Near(parsed.A, expected.A),
            $"'{text}' gave {parsed.R}, {parsed.G}, {parsed.B}, {parsed.A}");
    }
}
