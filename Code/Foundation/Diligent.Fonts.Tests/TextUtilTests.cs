using System;
using Xunit;
using static Diligent.Fonts.TextUtil;

namespace Diligent.Fonts.Tests;

/// Decoding text for shaping, and fitting text into a box.
///
/// The Beef decoded UTF-8 bytes, because that is what its strings are. These decode UTF-16 code
/// units, so the malformed cases are the ones a `string` can actually hold: an unpaired surrogate.
/// The overlong form, the surrogate half spelt in UTF-8 and the value past U+10FFFF that the
/// Beef's decoder refused cannot be written into a C# string at all, which is why those cases are
/// gone rather than translated.
public class TextUtilTests
{
    [Fact]
    public void EveryCodepointLengthDecodes()
    {
        Assert.Equal(0x41u, DecodeOne("A"));
        Assert.Equal(0xE9u, DecodeOne("é"));
        Assert.Equal(0x20ACu, DecodeOne("€")); // the euro sign
        Assert.Equal(0x1F600u, DecodeOne("\U0001F600")); // a surrogate pair
    }

    /// The index has to come back pointing at the NEXT codepoint, because it is both the loop's
    /// cursor and the code unit offset that shaping reports.
    [Fact]
    public void DecodingAdvancesPastWhatItConsumed()
    {
        const string Text = "aé€\U0001F600";
        int index = 0;

        Assert.Equal(0x61u, DecodeCodepoint(Text, ref index));
        Assert.Equal(1, index);
        Assert.Equal(0xE9u, DecodeCodepoint(Text, ref index));
        Assert.Equal(2, index);
        Assert.Equal(0x20ACu, DecodeCodepoint(Text, ref index));
        Assert.Equal(3, index);
        Assert.Equal(0x1F600u, DecodeCodepoint(Text, ref index));
        Assert.Equal(5, index); // a pair, so two code units
        Assert.Equal(Text.Length, index); // and lands exactly on the end
    }

    /// Malformed input yields the replacement character and always consumes something, so a caller
    /// looping to the end of the string terminates on any input at all.
    [Fact]
    public void UnpairedSurrogatesReplaceAndStillAdvance()
    {
        // A high surrogate with nothing after it.
        AssertOneUnitReplaced("\uD83D");

        // A low surrogate on its own, which is not the start of anything.
        AssertOneUnitReplaced("\uDE00");

        // A high surrogate followed by something that is not a low one.
        AssertOneUnitReplaced("\uD83DA");

        // And the pair spelt properly still decodes, so the refusal is of the broken case only.
        Assert.Equal(0x1F600u, DecodeOne("😀"));
    }

    /// Walking a string that is nothing but broken halves still terminates, which is the property
    /// the always-advance rule exists for.
    [Fact]
    public void AStringOfBrokenHalvesStillTerminates()
    {
        const string Broken = "\uD83D😀\uDE00";
        int index = 0;
        int seen = 0;
        while (index < Broken.Length)
        {
            DecodeCodepoint(Broken, ref index);
            seen++;
            Assert.True(seen <= Broken.Length, "it stopped consuming");
        }

        Assert.Equal(Broken.Length, index);
    }

    /// The stub measures 20 per code unit, so every expectation below is arithmetic rather than a
    /// guess about a real typeface.
    [Fact]
    public void TextThatFitsIsLeftAlone()
    {
        StubFont font = new StubFont();
        const string Text = "A fairly long asset name.png";
        float full = font.MeasureString(Text);

        Assert.Equal(Text, TruncateToWidth(font, Text, full + 20.0f));
        Assert.Equal(string.Empty, TruncateToWidth(font, string.Empty, 100.0f));
    }

    /// A control sized to exactly fit its own label can measure a fraction short once layout has
    /// rounded. Without the tolerance a snug button turns "OK" into "...".
    [Fact]
    public void ASubPixelOverflowIsNotTruncated()
    {
        StubFont font = new StubFont();
        const string Text = "A fairly long asset name.png";
        float full = font.MeasureString(Text);

        Assert.Equal(Text, TruncateToWidth(font, Text, full - 0.5f));
    }

    [Fact]
    public void TextThatDoesNotFitIsCutAndEllipsised()
    {
        StubFont font = new StubFont();
        const string Text = "A fairly long asset name.png";
        float budget = font.MeasureString(Text) * 0.5f;

        string cut = TruncateToWidth(font, Text, budget);

        Assert.True(cut.Length < Text.Length);
        Assert.EndsWith("...", cut, StringComparison.Ordinal);
        Assert.True(font.MeasureString(cut) <= budget, "and the result actually fits");
    }

    /// Replacing something already narrower than the ellipsis makes it WIDER. A "+" button in a
    /// tight box is the case this protects.
    [Fact]
    public void ALabelNarrowerThanTheEllipsisIsLeftAlone()
    {
        StubFont font = new StubFont();
        float plusWidth = font.MeasureString("+");

        Assert.Equal("+", TruncateToWidth(font, "+", plusWidth * 0.4f));
    }

    /// A box too narrow for even the ellipsis keeps none of the text: there is no width left to
    /// spend on a prefix.
    [Fact]
    public void ABoxNarrowerThanTheEllipsisGetsOnlyTheEllipsis()
    {
        StubFont font = new StubFont();
        Assert.Equal("...", TruncateToWidth(font, "A fairly long asset name.png", 1.0f));
    }

    /// The cut lands on a codepoint boundary, never inside a surrogate pair, or the result is not
    /// valid text.
    [Fact]
    public void TheCutLandsOnACodepointBoundary()
    {
        StubFont font = new StubFont();

        // Five emoji: a surrogate pair each, so ten code units measuring 200 by the stub's twenty
        // apiece. The ellipsis costs 60, so a budget of 130 leaves 70 to spend on the text.
        //
        // That figure is the whole point. THREE code units fit in 70, and the third is half of a
        // pair; only two may be taken. A decoder that walked one code unit at a time would cut
        // between a high surrogate and its low one and produce text that is not text.
        const string Text = "\U0001F600\U0001F600\U0001F600\U0001F600\U0001F600";
        Assert.Equal(10, Text.Length);

        string cut = TruncateToWidth(font, Text, 130.0f);

        string prefix = cut[..^3];
        Assert.Equal(2, prefix.Length);
        Assert.Equal(0, prefix.Length % 2);

        int index = 0;
        while (index < prefix.Length)
        {
            Assert.Equal(0x1F600u, DecodeCodepoint(prefix, ref index));
        }
    }

    private static uint DecodeOne(string text)
    {
        int index = 0;
        return DecodeCodepoint(text, ref index);
    }

    private static void AssertOneUnitReplaced(string text)
    {
        int index = 0;
        Assert.Equal(0xFFFDu, DecodeCodepoint(text, ref index));
        Assert.Equal(1, index);
    }
}
