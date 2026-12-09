using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

/// A font of 6px advance per code unit and 12px line height (ascent 10, descent 2), with no file
/// and no shaper: its pieces lay out unshaped.
internal sealed class MockFont : IFont
{
    public string FamilyName => "mock";

    public Span<byte> SourceData => default;

    public FontMetrics Metrics => new FontMetrics(10.0f, -2.0f, 0.0f, 10.0f, 1.0f);

    public float PixelHeight => 10.0f;

    public GlyphInfo GetGlyphInfo(int codepoint) => new GlyphInfo
    {
        Codepoint = codepoint,
        AdvanceWidth = 6.0f,
    };

    public float GetKerning(int firstCodepoint, int secondCodepoint) => 0.0f;

    public bool HasGlyph(int codepoint) => true;

    public float MeasureString(ReadOnlySpan<char> text) => text.Length * 6.0f;

    public float MeasureString(ReadOnlySpan<char> text, List<GlyphPosition> outPositions) =>
        text.Length * 6.0f;
}

/// Text: measurement, alignment, white-space, line height, spacing and clamping against the mock
/// font. The full glyph render path, the atlas and its texture, is an integration concern; what is
/// here is Text's own logic and the draw guards.
///
/// Ported from the Beef's TextTests, all eleven of its cases. It needs no font file at all, the
/// mock standing in for one, so it came over with Text rather than waiting for the fixtures that
/// load Roboto.
public class TextTests
{
    /// Within a relative epsilon, as TextFixtures.Near is.
    private static bool Near(float a, float b, float epsilon = 1.2e-5f) =>
        MathF.Abs(a - b) < epsilon * (1.0f + MathF.Max(MathF.Abs(a), MathF.Abs(b)));

    /// A cached font over the mock, with no atlas.
    ///
    /// `null!` because CachedFont declares its atlas non-nullable while the code that reads one
    /// checks it for null: a font with no atlas is a real state (FontDraws takes such a font at
    /// its word), so the declaration is what is out of step, not this.
    private static CachedFont Mock() => new CachedFont(new MockFont(), null!);

    /// The text of each laid out line.
    private static List<string> LinesOf(Text t, TextLayout layout)
    {
        List<string> lines = [];
        foreach (LaidOutLine line in layout.Lines)
        {
            lines.Add(t.PlainText[line.Start..line.End]);
        }

        return lines;
    }

    [Fact]
    public void MeasurementUsesFontMetrics()
    {
        Text t = new Text("Hello", Mock());

        // Five code units at six each.
        Assert.True(Near(t.Width, 30.0f));
        Assert.True(Near(t.LineHeight, 12.0f));
        Assert.True(Near(t.Measure().X, 30.0f));
        Assert.True(Near(t.Measure().Y, 12.0f));
    }

    [Fact]
    public void NoFontMeasuresToZero()
    {
        Text t = new Text();
        t.SetString("Hello");
        Assert.Equal(0.0f, t.Width);
        Assert.Equal(0.0f, t.LineHeight);
    }

    [Fact]
    public void StringColorAndAlignmentAccessors()
    {
        Text t = new Text();
        t.SetString("abc");
        Assert.Equal("abc", t.GetString());
        Assert.False(t.IsEmpty);

        t.Color = Color.Red;
        Assert.True(Near(t.Color.R, 1.0f));

        t.SetAlignment(TextHAlign.Center, TextVAlign.Bottom);
        Assert.Equal(TextHAlign.Center, t.HAlign);
        Assert.Equal(TextVAlign.Bottom, t.VAlign);
    }

    [Fact]
    public void AlignmentWithinBounds()
    {
        // Width 30, height 12.
        Text t = new Text("Hello", Mock());
        Rect bounds = new Rect(0.0f, 0.0f, 100.0f, 50.0f);

        t.SetAlignment(TextHAlign.Left, TextVAlign.Top);
        Assert.True(Near(t.LayoutFor(bounds).Lines[0].Left, 0.0f));
        Assert.True(Near(t.Origin(bounds).Y, 0.0f));

        t.SetAlignment(TextHAlign.Center, TextVAlign.Middle);
        Assert.True(Near(t.LayoutFor(bounds).Lines[0].Left, 35.0f));
        Assert.True(Near(t.Origin(bounds).Y, 19.0f));

        t.SetAlignment(TextHAlign.Right, TextVAlign.Bottom);
        Assert.True(Near(t.LayoutFor(bounds).Lines[0].Left, 70.0f));
        Assert.True(Near(t.Origin(bounds).Y, 38.0f));
    }

    [Fact]
    public void DrawGuardsNoFontOrEmptyProducesNoGeometry()
    {
        // No font service, so VG's DrawText returns early anyway.
        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);

        Text noFont = new Text();
        noFont.SetString("Hello");
        noFont.Draw(dc, new Float2(0.0f, 0.0f));
        Assert.Empty(ctx.GetBatch().Vertices);

        Text empty = new Text(string.Empty, Mock());
        empty.Draw(dc, new Float2(0.0f, 0.0f));
        Assert.Empty(ctx.GetBatch().Vertices);
    }

    [Fact]
    public void WhiteSpaceNormalBreaksAtSpacesToFitTheWidth()
    {
        Text t = new Text("hello world foo", Mock())
        {
            WhiteSpace = TextWhiteSpace.Normal,
        };

        // Ten code units of room.
        List<string> lines = LinesOf(t, t.LayoutFor(new Rect(0.0f, 0.0f, 60.0f, 100.0f)));
        Assert.Equal(2, lines.Count);

        // A wrapped line keeps the space it broke at.
        Assert.Equal("hello ", lines[0]);
        Assert.Equal("world foo", lines[1]);

        Float2 wrapped = t.MeasureWrapped(60.0f);

        // The widest line, "world foo", is nine at six each; two lines at twelve.
        Assert.True(Near(wrapped.X, 54.0f));
        Assert.True(Near(wrapped.Y, 24.0f));

        // Unbounded, and at no width, where each word takes its own line: its min-content.
        Assert.True(Near(t.MeasureWrapped(LayoutConstraints.Unbounded).X, 90.0f));
        Assert.True(Near(t.MeasureWrapped(0.0f).X, 30.0f));
        Assert.True(Near(t.MeasureWrapped(0.0f).Y, 36.0f));
    }

    [Fact]
    public void PreKeepsLineBreaksAndSpacesNormalAndNowrapCollapseThem()
    {
        Text t = new Text("a\nbc  \nd", Mock())
        {
            WhiteSpace = TextWhiteSpace.Pre,
        };

        List<string> lines = LinesOf(t, t.LayoutFor(new Rect(0.0f, 0.0f, 1000.0f, 100.0f)));
        Assert.Equal(3, lines.Count);
        Assert.Equal("a", lines[0]);
        Assert.Equal("bc  ", lines[1]);
        Assert.Equal("d", lines[2]);

        t.WhiteSpace = TextWhiteSpace.NoWrap;
        Assert.Equal("a bc d", t.PlainText);

        // No wrap.
        Assert.Single(t.LayoutFor(new Rect(0.0f, 0.0f, 10.0f, 100.0f)).Lines);

        Text padded = new Text("  x \t y  ", Mock());
        Assert.Equal("x y", padded.PlainText);
    }

    [Fact]
    public void AWordLongerThanTheWidthTakesItsOwnLine()
    {
        // The first word is ten code units, so sixty pixels.
        Text t = new Text("abcdefghij k", Mock())
        {
            WhiteSpace = TextWhiteSpace.Normal,
        };

        List<string> lines = LinesOf(t, t.LayoutFor(new Rect(0.0f, 0.0f, 30.0f, 100.0f)));
        Assert.Equal(2, lines.Count);

        // It overflows its line.
        Assert.Equal("abcdefghij ", lines[0]);
        Assert.Equal("k", lines[1]);
    }

    [Fact]
    public void LineHeightSetsEachLinesHeightAndCentresTheTextInItLetterSpacingWidensIt()
    {
        // Ascent 10, descent 2.
        Text t = new Text("ab cd", Mock())
        {
            WhiteSpace = TextWhiteSpace.Normal,
        };
        t.SetLineHeight(20.0f);

        TextLayout layout = t.LayoutFor(new Rect(0.0f, 0.0f, 20.0f, 100.0f));
        Assert.Equal(2, layout.Lines.Count);
        Assert.True(Near(layout.Lines[1].Top, 20.0f));

        // Half-leading.
        Assert.True(Near(layout.Lines[0].Baseline, ((20.0f - 12.0f) * 0.5f) + 10.0f));
        Assert.True(Near(t.LineHeight, 20.0f));

        Text spaced = new Text("abc", Mock())
        {
            LetterSpacing = 2.0f,
        };
        Assert.True(Near(spaced.Width, 18.0f + 6.0f));
    }

    [Fact]
    public void AClampKeepsTheFirstLines()
    {
        Text t = new Text("one two three four", Mock())
        {
            WhiteSpace = TextWhiteSpace.Normal,
            MaxLines = 2,
        };

        TextLayout layout = t.LayoutFor(new Rect(0.0f, 0.0f, 30.0f, 100.0f));
        Assert.Equal(2, layout.Lines.Count);
        Assert.True(layout.Clamped);
        Assert.True(Near(t.MeasureWrapped(30.0f).Y, 24.0f));
    }

    [Fact]
    public void AWrappedDrawWithoutAFontServiceProducesNoGeometryAndDoesNotCrash()
    {
        Text t = new Text("hello world foo", Mock())
        {
            WhiteSpace = TextWhiteSpace.Normal,
        };

        // No font service: DrawText returns early, but the layout path runs.
        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        t.Draw(dc, new Rect(0.0f, 0.0f, 60.0f, 100.0f));
        Assert.Empty(ctx.GetBatch().Vertices);
    }
}
