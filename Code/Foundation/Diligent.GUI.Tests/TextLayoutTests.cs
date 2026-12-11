using Diligent.Core;
using Diligent.Fonts;
using Diligent.Fonts.TrueType;
using Xunit;

namespace Diligent.GUI.Tests;

/// The inline formatter over the bundled Roboto faces: mixed sizes share a baseline, a paragraph of
/// three colours wraps inside its width, an icon sits on the baseline, breaks and alignment, and
/// bold and italic take a face or synthesize one. Then the GUI's additions: ellipses, the clamp,
/// line height and spacing on shaped text, carets.
///
/// ALL FIFTEEN CASES OF THE BEEF SUITE. The arithmetic these exercise through real shaped text is
/// also checked over layouts built by hand in [TextGeometryTests], which needs no font.
public class TextLayoutTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    /// Roboto, and Roboto Bold as its own family (as a project loads a bold face).
    private static TrueTypeFontService Roboto()
    {
        TrueTypeFontService service = new TrueTypeFontService();
        TextFixtures.Load(service, "Roboto", TextFixtures.Roboto);
        TextFixtures.Load(service, "Roboto Bold", TextFixtures.RobotoBold);
        return service;
    }

    /// The label's font (Roboto 16), the service for runs that set their own.
    private static TextLayoutStyle Style(TrueTypeFontService fonts, float maxWidth = 0.0f) =>
        new TextLayoutStyle
        {
            Font = fonts.GetFont("Roboto", 16.0f),
            Fonts = fonts,
            Family = "Roboto",
            Size = 16.0f,
            MaxWidth = maxWidth,
        };

    private static TextDocument Markup(string markup)
    {
        TextDocument document = new TextDocument();
        TextMarkup.Parse(markup, document);
        return document;
    }

    private static TextDocument Plain(string text) =>
        TextDocument.Plain(text, new TextDocument());

    private static TextLayout Lay(TextDocument document, TextLayoutStyle style) =>
        TextLayout.LayOutText(document, style, new TextLayout());

    [Fact]
    public void RunsOfTwoSizesShareOneBaselineTheLineAsTallAsTheLarger()
    {
        TrueTypeFontService fonts = Roboto();
        TextLayout layout = Lay(Markup("small [size=32]BIG[/size] small"), Style(fonts));
        Assert.Single(layout.Lines);
        Assert.True(layout.GlyphRuns.Count >= 3);
        float baseline = layout.Lines[0].Baseline;
        foreach (LaidOutGlyphs run in layout.GlyphRuns)
        {
            Assert.True(Near(run.Baseline, baseline));
            foreach (GlyphPosition g in run.Glyphs)
            {
                Assert.True(Near(g.Y, baseline));
            }
        }

        CachedFont? big = fonts.GetFont("Roboto", 32.0f);
        CachedFont? small = fonts.GetFont("Roboto", 16.0f);
        Assert.NotNull(big);
        Assert.NotNull(small);
        Assert.True(Near(baseline, big.Font.Metrics.Ascent));
        Assert.True(layout.Height > small.Font.Metrics.LineHeight * 1.5f);

        // Runs follow on: each starts where the one before it ended.
        for (int r = 1; r < layout.GlyphRuns.Count; r++)
        {
            Assert.True(layout.GlyphRuns[r].Glyphs[0].X > layout.GlyphRuns[r - 1].Glyphs[0].X);
        }
    }

    [Fact]
    public void AParagraphOfThreeColoursWrapsInsideItsWidthAndKeepsItsColours()
    {
        TrueTypeFontService fonts = Roboto();
        TextDocument doc = Markup(
            "The [color=#ff0000]guests in red[/color] dance while"
            + " [color=#00ff00]the ones in green[/color] watch and"
            + " [color=#0000ff]the band in blue[/color] plays on into the night");

        TextLayout layout = Lay(doc, Style(fonts, 160.0f));
        Assert.True(layout.Lines.Count >= 3);
        float total = 0.0f;
        foreach (LaidOutLine line in layout.Lines)
        {
            Assert.True(line.Width <= 160.0f + 0.01f);
            Assert.True(Near(line.Top, total));
            total += line.Height;
        }

        Assert.True(Near(layout.Height, total));
        bool red = false;
        bool green = false;
        bool blue = false;
        foreach (LaidOutGlyphs run in layout.GlyphRuns)
        {
            red = red || (run.TextColor.R == 1.0f);
            green = green || (run.TextColor.G == 1.0f);
            blue = blue || (run.TextColor.B == 1.0f);
            foreach (GlyphPosition g in run.Glyphs)
            {
                // Within the width (a space may hang over).
                Assert.True(g.X + g.Advance <= 160.0f + 4.0f);
            }
        }

        Assert.True(red && green && blue);
    }

    [Fact]
    public void AnIconSitsOnTheBaselineAsTallAsItsTextIsBig()
    {
        TrueTypeFontService fonts = Roboto();
        TextLayout layout = Lay(
            Markup("a [size=20][icon=Icons/rose.png][/size] b"), Style(fonts));

        Assert.Single(layout.Icons);
        Rectangle icon = layout.Icons[0].Rect;
        Assert.True(Near(icon.Width, 20.0f));
        Assert.True(Near(icon.Y + icon.Height, layout.Lines[0].Baseline));
        Assert.Equal(1, layout.Icons[0].Run);

        // The text after it starts after it.
        Assert.True(layout.GlyphRuns[^1].Glyphs[0].X >= icon.X + icon.Width);
    }

    [Fact]
    public void LineBreaksAnEmptyLastLineAndCentring()
    {
        TrueTypeFontService fonts = Roboto();
        Assert.Equal(2, Lay(Markup("a\nb"), Style(fonts)).Lines.Count);
        TextLayout trailing = Lay(Markup("a\n"), Style(fonts));
        Assert.Equal(2, trailing.Lines.Count);
        Assert.True(trailing.Lines[1].Height > 0.0f);

        TextLayoutStyle centred = Style(fonts, 200.0f);
        centred.Align = TextHAlign.Center;
        TextLayout layout = Lay(Markup("middle"), centred);
        Assert.Single(layout.Lines);
        Assert.True(Near(layout.Lines[0].Left, (200.0f - layout.Lines[0].Width) * 0.5f));
        Assert.True(Near(layout.GlyphRuns[0].Glyphs[0].X, layout.Lines[0].Left));
    }

    [Fact]
    public void BoldTakesTheBoldFaceItalicWithoutOneIsSynthesized()
    {
        TrueTypeFontService fonts = Roboto();
        TextLayoutStyle style = Style(fonts);
        TextRun bold = new TextRun
        {
            Bold = true,
        };

        ResolvedRunFont b = TextLayout.ResolveRunFont(bold, style);
        Assert.NotNull(b.Font);
        Assert.False(b.SyntheticBold);
        Assert.NotSame(fonts.GetFont("Roboto", 16.0f), b.Font);
        TextRun italic = new TextRun
        {
            Italic = true,
        };

        ResolvedRunFont i = TextLayout.ResolveRunFont(italic, style);
        Assert.True(i.SyntheticItalic);
        Assert.False(i.SyntheticBold);
        TextRun both = new TextRun
        {
            Bold = true,
            Italic = true,
        };

        ResolvedRunFont bi = TextLayout.ResolveRunFont(both, style);

        // The bold face, slanted.
        Assert.False(bi.SyntheticBold);
        Assert.True(bi.SyntheticItalic);
    }

    [Fact]
    public void UnderlinesAndLinksCoverTheirRuns()
    {
        TrueTypeFontService fonts = Roboto();
        TextLayout layout = Lay(
            Markup("see [u][link=hint]the hint[/link][/u] here"), Style(fonts));

        // "the " and "hint".
        Assert.Equal(2, layout.Links.Count);
        Assert.Equal(2, layout.Underlines.Count);
        Rectangle first = layout.Links[0].Rect;
        Assert.Equal(
            1, layout.LinkAt(new Float2(first.X + 1.0f, first.Y + (first.Height * 0.5f))));

        // "see".
        Assert.Equal(-1, layout.LinkAt(new Float2(0.5f, first.Y + (first.Height * 0.5f))));

        // Below the baseline.
        Assert.True(layout.Underlines[0].Rect.Y > layout.Lines[0].Baseline);

        // The underline runs on under the space between the words, and stops at the last letter.
        Assert.True(Near(
            layout.Underlines[0].Rect.X + layout.Underlines[0].Rect.Width,
            layout.Underlines[1].Rect.X));
    }

    [Fact]
    public void PlainRunsDrawInTheLabelsFontWithNoServiceABoldRunIsSynthesizedInIt()
    {
        TrueTypeFontService fonts = Roboto();
        TextLayoutStyle style = Style(fonts);
        TextLayout plain = Lay(Plain("plain"), style);
        Assert.Single(plain.GlyphRuns);
        Assert.Same(style.Font, plain.GlyphRuns[0].Font);
        style.Fonts = null;
        TextRun bold = new TextRun
        {
            Bold = true,
        };

        ResolvedRunFont b = TextLayout.ResolveRunFont(bold, style);
        Assert.Same(style.Font, b.Font);
        Assert.True(b.SyntheticBold);

        // A size of its own needs the service: without one the run keeps the label's.
        TextRun big = new TextRun
        {
            Size = 32.0f,
        };

        Assert.Same(style.Font, TextLayout.ResolveRunFont(big, style).Font);
        Assert.True(Near(TextLayout.ResolveRunFont(big, style).Size, 16.0f));
    }

    // The GUI's additions: ellipses, the clamp, line height and spacing on shaped text, carets.

    [Fact]
    public void AnOverflowingLineEndsInAnEllipsisAtItsEndStartOrMiddleInsideTheWidth()
    {
        TrueTypeFontService fonts = Roboto();
        string path = "/home/player/saves/slot-three/profile.dat";
        TextDocument doc = Plain(path);
        TextLayoutStyle style = Style(fonts, 150.0f);
        style.Wrap = false;
        TextLayout full = Lay(doc, style);

        // Clipped: as wide as the text.
        Assert.True(full.Width > 150.0f);
        Assert.False(full.Lines[0].Ellipsized);

        style.Overflow = TextOverflow.Ellipsis;
        TextLayout end = Lay(doc, style);
        Assert.True(end.Lines[0].Ellipsized);
        Assert.True(end.Width <= 150.0f + 0.01f);
        string endShown = TextFixtures.ShownInOrder(end, path, 0);
        Assert.Equal("/home/", endShown[..6]);
        Assert.Equal("~", endShown[^1..]);

        style.Overflow = TextOverflow.EllipsisStart;
        TextLayout start = Lay(doc, style);
        Assert.True(start.Width <= 150.0f + 0.01f);
        string startShown = TextFixtures.ShownInOrder(start, path, 0);
        Assert.Equal("~", startShown[..1]);
        Assert.Equal(".dat", startShown[^4..]);
        foreach (LaidOutGlyphs run in start.GlyphRuns)
        {
            foreach (GlyphPosition g in run.Glyphs)
            {
                Assert.True(g.X >= -0.01f);
            }
        }

        style.Overflow = TextOverflow.EllipsisMiddle;
        TextLayout middle = Lay(doc, style);
        Assert.True(middle.Width <= 150.0f + 0.01f);
        string middleShown = TextFixtures.ShownInOrder(middle, path, 0);
        Assert.Equal("/home/", middleShown[..6]);
        Assert.Equal(".dat", middleShown[^4..]);
        bool ellipsisInside = false;
        for (int i = 1; i + 1 < middleShown.Length; i++)
        {
            ellipsisInside = ellipsisInside || (middleShown[i] == '~');
        }

        Assert.True(ellipsisInside);

        // Centred, the shortened line centres.
        style.Overflow = TextOverflow.Ellipsis;
        style.Align = TextHAlign.Center;
        TextLayout centred = Lay(doc, style);
        Assert.True(Near(centred.Lines[0].Left, (150.0f - centred.Lines[0].Width) * 0.5f));
    }

    [Fact]
    public void AClampKeepsItsLinesAndEndsTheLastInAnEllipsis()
    {
        TrueTypeFontService fonts = Roboto();
        TextLayoutStyle style = Style(fonts, 120.0f);
        style.MaxLines = 2;
        style.Overflow = TextOverflow.Ellipsis;
        TextLayout layout = Lay(
            Plain("The guests dance while the band plays on into the night and the masks turn"),
            style);

        Assert.Equal(2, layout.Lines.Count);
        Assert.True(layout.Clamped);
        Assert.True(layout.Lines[1].Ellipsized);
        Assert.False(layout.Lines[0].Ellipsized);
        Assert.True(Near(layout.Height, layout.Lines[1].Top + layout.Lines[1].Height));
        foreach (LaidOutGlyphs run in layout.GlyphRuns)
        {
            Assert.True(run.Line < 2);
        }
    }

    [Fact]
    public void LineHeightSpacesShapedLinesLetterSpacingWidensEachGlyphsStep()
    {
        TrueTypeFontService fonts = Roboto();
        TextLayoutStyle style = Style(fonts, 60.0f);
        style.LineHeight = 40.0f;
        TextLayout tall = Lay(Plain("one two three"), style);
        Assert.True(tall.Lines.Count >= 2);
        Assert.True(Near(tall.Lines[1].Top, 40.0f));
        Assert.True(Near(tall.Lines[1].Baseline - tall.Lines[0].Baseline, 40.0f));

        TextLayoutStyle plain = Style(fonts);
        TextLayout narrow = Lay(Plain("abc"), plain);
        plain.LetterSpacing = 3.0f;
        TextLayout wide = Lay(Plain("abc"), plain);
        Assert.True(Near(wide.Width, narrow.Width + 9.0f));
        Assert.Equal(3, wide.GlyphRuns[0].Glyphs.Count);
        Assert.True(Near(wide.GlyphRuns[0].Glyphs[2].X - narrow.GlyphRuns[0].Glyphs[2].X, 6.0f));
    }

    [Fact]
    public void ACaretsXFollowsItsOffsetAndAPointFindsTheNearestOffsetOnItsLine()
    {
        TrueTypeFontService fonts = Roboto();
        string text = "ab cd\nefg";
        TextLayout layout = Lay(Plain(text), Style(fonts));
        Assert.Equal(2, layout.Lines.Count);
        Assert.Equal(0, layout.Lines[0].Start);
        Assert.Equal(5, layout.Lines[0].End);
        Assert.Equal(6, layout.Lines[1].Start);
        Assert.Equal(9, layout.Lines[1].End);
        Assert.Equal(0, layout.LineOf(5));
        Assert.Equal(1, layout.LineOf(6));
        float last = -1.0f;
        for (int offset = 0; offset <= 5; offset++)
        {
            float x = layout.CaretX(offset);
            Assert.True(x > last);
            last = x;
            Assert.Equal(offset, layout.OffsetAt(new Float2(x + 0.5f, layout.Lines[0].Baseline)));
        }

        Assert.True(Near(layout.CaretX(6), 0.0f));
        Assert.Equal(9, layout.OffsetAt(new Float2(1000.0f, layout.Lines[1].Baseline)));
        Assert.Equal(0, layout.OffsetAt(new Float2(-5.0f, -5.0f)));
    }

    [Fact]
    public void AWrappedLinesCaretEndStaysOnIt()
    {
        TrueTypeFontService fonts = Roboto();
        TextLayout layout = Lay(Plain("alpha beta"), Style(fonts, 50.0f));
        Assert.Equal(2, layout.Lines.Count);
        Assert.Equal(layout.Lines[1].Start, layout.Lines[0].End);
        int end = layout.OffsetAt(new Float2(49.0f, layout.Lines[0].Baseline));
        Assert.Equal(0, layout.LineOf(end));
    }

    [Fact]
    public void AnEllipsisTheFontsAtlasLacksFallsBackToFullStops()
    {
        // Baked over Latin-1: no U+2026.
        TrueTypeFontService fonts = Roboto();
        CachedFont? roboto = fonts.GetFont("Roboto", 16.0f);
        Assert.False(TextLayout.FontDraws(roboto, "…"));
        Assert.True(TextLayout.FontDraws(roboto, "abc"));
        Assert.Equal("...", TextLayout.EllipsisFor(roboto));
        TextLayoutStyle style = Style(fonts, 60.0f);
        style.Wrap = false;
        style.Overflow = TextOverflow.Ellipsis;
        TextLayout layout = Lay(Plain("a long line of text"), style);
        int ellipsisGlyphs = 0;
        foreach (LaidOutGlyphs run in layout.GlyphRuns)
        {
            if (run.Run < 0)
            {
                ellipsisGlyphs += run.Glyphs.Count;
            }
        }

        Assert.Equal(3, ellipsisGlyphs);
        Assert.True(layout.Width <= 60.0f + 0.01f);
    }

    [Fact]
    public void ALabelMeasuresShapedTextAndARichLabelReportsAClickedLink()
    {
        TrueTypeFontService fonts = Roboto();
        SceneRoot root = SceneFixtures.NewScene(400.0f, 200.0f);
        root.Context.FontService = fonts;
        CachedFont? roboto = fonts.GetFont("Roboto", 16.0f);

        Label label = new Label
        {
            Font = roboto,
            Text = "Shaped width",
        };

        Assert.True(Near(
            label.MeasureContent(
                new Float2(LayoutConstraints.Unbounded, LayoutConstraints.Unbounded)).X,
            Lay(Plain("Shaped width"), Style(fonts)).Width));

        RichText rich = new RichText
        {
            Font = roboto,
            Text = "go [link=door]open the door[/link] now",
            Position = new Float2(0.0f, 0.0f),
            Size = new Float2(400.0f, 40.0f),
        };

        root.AddChild(rich);
        string heard = string.Empty;
        _ = rich.AddEventListener(EventType.Link, e => heard = ((LinkEvent)e).Link);
        Rect bounds = rich.ContentBounds;
        TextLayout layout = rich.GetTextLayout().LayoutFor(bounds);
        Assert.NotEmpty(layout.Links);
        Float2 origin = rich.GetTextLayout().Origin(bounds);
        Float2 onLink = new Float2(
            origin.X + layout.Links[0].Rect.X + 2.0f,
            origin.Y + layout.Links[0].Rect.Y + (layout.Links[0].Rect.Height * 0.5f));

        EventDispatcher d = root.EventDispatcher;
        _ = d.InjectMouseDown(onLink, MouseButton.Left);
        _ = d.InjectMouseUp(onLink, MouseButton.Left);
        Assert.Equal("door", heard);
        heard = string.Empty;

        // On "go".
        _ = d.InjectMouseDown(new Float2(origin.X + 1.0f, onLink.Y), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(origin.X + 1.0f, onLink.Y), MouseButton.Left);
        Assert.Equal(0, heard.Length);
    }

    [Fact]
    public void ThePointerShowsTheHandOverARichTextsLinkAndOnlyThere()
    {
        TrueTypeFontService fonts = Roboto();
        SceneRoot root = SceneFixtures.NewScene(400.0f, 200.0f);
        root.Context.FontService = fonts;
        RichText rich = new RichText
        {
            Font = fonts.GetFont("Roboto", 16.0f),
            Text = "go [link=door]open the door[/link] now",
            Size = new Float2(400.0f, 40.0f),
        };

        root.AddChild(rich);
        Rect bounds = rich.ContentBounds;
        TextLayout layout = rich.GetTextLayout().LayoutFor(bounds);
        Assert.NotEmpty(layout.Links);
        Float2 origin = rich.GetTextLayout().Origin(bounds);
        Float2 onLink = new Float2(
            origin.X + layout.Links[0].Rect.X + 2.0f,
            origin.Y + layout.Links[0].Rect.Y + (layout.Links[0].Rect.Height * 0.5f));

        EventDispatcher d = root.EventDispatcher;

        // On "go".
        _ = d.InjectMouseMove(new Float2(origin.X + 1.0f, onLink.Y));
        Assert.Equal(Cursor.Default, d.Cursor);
        _ = d.InjectMouseMove(onLink);
        Assert.Equal(Cursor.Pointer, d.Cursor);

        // Off the label.
        _ = d.InjectMouseMove(new Float2(390.0f, 190.0f));
        Assert.Equal(Cursor.Default, d.Cursor);

        // Its own look elsewhere; the hand still over the link.
        rich.Cursor = Cursor.Text;
        _ = d.InjectMouseMove(new Float2(origin.X + 1.0f, onLink.Y));
        Assert.Equal(Cursor.Text, d.Cursor);
        _ = d.InjectMouseMove(onLink);
        Assert.Equal(Cursor.Pointer, d.Cursor);
    }
}
