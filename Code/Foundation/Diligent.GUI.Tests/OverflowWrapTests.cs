using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Fonts;
using Diligent.Fonts.TrueType;
using Xunit;

namespace Diligent.GUI.Tests;

/// overflow-wrap: a word wider than its whole line breaks where the line ends, between graphemes,
/// instead of running out of its box; a word that fits a line of its own goes to the next line
/// first, as before. Over DejaVu Sans Mono, every character as wide as the next.
///
/// ALL SIX CASES OF THE BEEF SUITE. Line starts and ends are code units here, where the Beef
/// counted UTF-8 bytes, so a CJK character is one rather than three.
public class OverflowWrapTests
{
    private static TrueTypeFontService DejaVu()
    {
        TrueTypeFontService service = new TrueTypeFontService();
        TextFixtures.Load(service, "DejaVu", TextFixtures.DejaVuMono);
        return service;
    }

    private static float Advance(TrueTypeFontService font) =>
        font.GetFont("DejaVu", 16.0f)!.Font.MeasureString("a");

    private static TextLayout Lay(
        TrueTypeFontService font, string text, float maxWidth, bool breakWords)
    {
        TextLayoutStyle style = new TextLayoutStyle
        {
            Font = font.GetFont("DejaVu", 16.0f),
            Family = "DejaVu",
            Size = 16.0f,
            MaxWidth = maxWidth,
            BreakWords = breakWords,
        };

        return TextLayout.LayOutText(
            TextFixtures.OneRun(text, new TextDocument()), style, new TextLayout());
    }

    /// Every line within `width`, and together they cover the text, each starting where the last
    /// ended.
    private static void CheckCovers(TextLayout layout, int size, float width)
    {
        Assert.NotEmpty(layout.Lines);
        Assert.Equal(0, layout.Lines[0].Start);
        for (int i = 0; i < layout.Lines.Count; i++)
        {
            Assert.True(layout.Lines[i].Width <= width + 0.01f);
            if (i + 1 < layout.Lines.Count)
            {
                Assert.Equal(layout.Lines[i].End, layout.Lines[i + 1].Start);
            }
        }

        Assert.Equal(size, layout.Lines[^1].End);
    }

    [Fact]
    public void WithoutItALongWordRunsOutOfItsLine()
    {
        TrueTypeFontService font = DejaVu();
        float width = Advance(font) * 5.5f;
        TextLayout layout = Lay(font, "abcdefghijklmnop", width, false);
        Assert.Single(layout.Lines);
        Assert.True(layout.Lines[0].Width > width);
    }

    [Fact]
    public void BreakWordBreaksAWordWiderThanItsLineWhereTheLineEnds()
    {
        TrueTypeFontService font = DejaVu();

        // Five characters to a line.
        float width = Advance(font) * 5.5f;
        TextLayout layout = Lay(font, "abcdefghijklmnop", width, true);
        Assert.Equal(4, layout.Lines.Count);
        Assert.Equal(5, layout.Lines[0].End);
        CheckCovers(layout, 16, width);
    }

    [Fact]
    public void ALongWordAfterAShortOneStartsItsOwnLineThenBreaks()
    {
        TrueTypeFontService font = DejaVu();
        float width = Advance(font) * 5.5f;
        TextLayout layout = Lay(font, "hi abcdefghij", width, true);
        Assert.Equal(3, layout.Lines.Count);

        // "hi " alone.
        Assert.Equal(3, layout.Lines[0].End);
        Assert.Equal(8, layout.Lines[1].End);
        CheckCovers(layout, 13, width);
    }

    [Fact]
    public void ALineNarrowerThanACharacterStillHoldsOneAndAGraphemeIsNotSplit()
    {
        TrueTypeFontService font = DejaVu();
        TextLayout narrow = Lay(font, "abc", Advance(font) * 0.5f, true);
        Assert.Equal(3, narrow.Lines.Count);

        // e and a combining acute: one grapheme, two code units (two bytes and three in the Beef).
        TextLayout marks = Lay(font, "aéb", Advance(font) * 0.5f, true);
        Assert.Equal(3, marks.Lines.Count);
        Assert.Equal(1, marks.Lines[1].Start);
        Assert.Equal(3, marks.Lines[1].End);
    }

    [Fact]
    public void ItInheritsFromASheetAndNormalTurnsItOff()
    {
        TrueTypeFontService font = DejaVu();
        SceneRoot root = SceneFixtures.NewScene();
        Panel panel = new Panel();
        Label label = new Label();
        root.AddChild(panel);
        panel.AddChild(label);
        panel.AddClass("page");
        label.Font = font.GetFont("DejaVu", 16.0f);
        label.AddClass("text");
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles, ".page { overflow-wrap: break-word; }");
        styles.ApplyTree(root);
        Assert.True(label.GetTextStyle().BreakWords);
        Assert.True(label.GetTextLayout().BreakWords);
        WidgetFixtures.UseSheet(
            styles, ".page { overflow-wrap: anywhere; } .text { overflow-wrap: normal; }");

        styles.ApplyTree(root);
        Assert.False(label.GetTextStyle().BreakWords);
    }

    /// A font every character of which is 10 wide, CJK included: no font in the repository has CJK
    /// glyphs, and one without them measures them 0, so nothing would ever wrap.
    private sealed class EvenFont : IFont
    {
        public string FamilyName => "Even";

        public Span<byte> SourceData => default;

        public FontMetrics Metrics => new FontMetrics(12.0f, -4.0f, 0.0f, 16.0f, 1.0f);

        public float PixelHeight => 16.0f;

        public GlyphInfo GetGlyphInfo(int codepoint) => new GlyphInfo
        {
            Codepoint = codepoint,
            AdvanceWidth = 10.0f,
        };

        public float GetKerning(int firstCodepoint, int secondCodepoint) => 0.0f;

        public bool HasGlyph(int codepoint) => true;

        public float MeasureString(ReadOnlySpan<char> text) => MeasureString(text, []);

        public float MeasureString(ReadOnlySpan<char> text, List<GlyphPosition> outPositions)
        {
            ArgumentNullException.ThrowIfNull(outPositions);

            float x = 0.0f;
            int at = 0;
            while (at < text.Length)
            {
                int start = at;
                int c = char.ConvertToUtf32(text.ToString(), at);
                at += char.IsSurrogatePair(text.ToString(), at) ? 2 : 1;
                GlyphPosition position = new GlyphPosition
                {
                    Cluster = start,
                    ClusterLength = at - start,
                    X = x,
                    Advance = 10.0f,
                    GlyphInfo = GetGlyphInfo(c),
                };

                outPositions.Add(position);
                x += 10.0f;
            }

            return x;
        }
    }

    private static TextLayout LayEven(CachedFont font, string text, float maxWidth)
    {
        TextLayoutStyle style = new TextLayoutStyle
        {
            Font = font,
            Family = "Even",
            Size = 16.0f,
            MaxWidth = maxWidth,
        };

        return TextLayout.LayOutText(
            TextFixtures.OneRun(text, new TextDocument()), style, new TextLayout());
    }

    /// Pieces ended only at spaces, so 150 characters of Chinese or Japanese were one word that
    /// never wrapped and ran out of its box.
    [Fact]
    public void CjkTextWrapsBetweenItsCharactersAndKeepsItsPunctuationOffALinesStart()
    {
        CachedFont font = new CachedFont(new EvenFont(), null!);
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < 50; i++)
        {
            _ = text.Append("漢字か");
        }

        // Ten characters to a line.
        TextLayout layout = LayEven(font, text.ToString(), 105.0f);
        Assert.True(layout.Lines.Count == 15, $"{layout.Lines.Count} lines");
        CheckCovers(layout, text.Length, 105.0f);

        // A full stop may not start a line: the break before it moves back one character.
        StringBuilder punctuated = new StringBuilder();
        for (int i = 0; i < 10; i++)
        {
            _ = punctuated.Append('漢');
        }

        _ = punctuated.Append("。字字");
        string written = punctuated.ToString();
        TextLayout kept = LayEven(font, written, 105.0f);
        Assert.True(kept.Lines.Count == 2, $"{kept.Lines.Count} lines");
        Assert.Equal("漢", written.Substring(kept.Lines[1].Start, 1));

        // Latin text still breaks only at its spaces.
        Assert.Single(LayEven(font, "abcdefghijklmnopqrstuvwxyz", 105.0f).Lines);
        Assert.False(TextSegmentation.IsLineBreakBetween('a', 'b'));
        Assert.True(TextSegmentation.IsLineBreakBetween(0x6F22, 0x5B57));

        // Nothing after an opening bracket.
        Assert.False(TextSegmentation.IsLineBreakBetween(0x300C, 0x6F22));
    }
}
