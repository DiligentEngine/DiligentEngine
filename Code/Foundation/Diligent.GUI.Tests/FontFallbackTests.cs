using Diligent.Fonts;
using Diligent.Fonts.TrueType;
using Xunit;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Tests;

/// Font fallback: font-family takes a list; the first family the font service has is the font and
/// the rest are the faces a character it lacks falls back to. A piece's glyphs split into runs by
/// the face that drew them, each drawn and measured with that face. Over Roboto, which has no
/// Arabic, and DejaVu Sans Mono, which has.
///
/// ALL FIVE CASES OF THE BEEF SUITE. The offsets a run covers are code units here, where the Beef
/// counted UTF-8 bytes: "ab " then Salaam is 3 to 7 rather than 3 to 11.
public class FontFallbackTests
{
    /// "ab " then Salaam (code units 3 to 7).
    private const string Mixed = "ab سلام";

    private static TrueTypeFontService Faces()
    {
        TrueTypeFontService service = new TrueTypeFontService();
        TextFixtures.Load(service, "Roboto", TextFixtures.Roboto);
        TextFixtures.Load(service, "DejaVu", TextFixtures.DejaVuMono);
        return service;
    }

    private static TextLayoutStyle Style(TrueTypeFontService faces, string fallbacks)
    {
        TextLayoutStyle style = new TextLayoutStyle
        {
            Font = faces.GetFont("Roboto", 16.0f),
            Fonts = faces,
            Family = "Roboto",
            Size = 16.0f,
        };

        style.Selection.FallbackFamilies = fallbacks;
        return style;
    }

    private static TextLayout Lay(string text, TextLayoutStyle style) =>
        TextLayout.LayOutText(
            TextFixtures.OneRun(text, new TextDocument()), style, new TextLayout());

    /// The run drawing code units [start, end), or null when glyphs of more than one run do.
    private static LaidOutGlyphs? RunOf(TextLayout layout, int start, int end)
    {
        LaidOutGlyphs? found = null;
        foreach (LaidOutGlyphs run in layout.GlyphRuns)
        {
            for (int g = 0; g < run.Glyphs.Count; g++)
            {
                if ((run.GlyphStart[g] >= start) && (run.GlyphEnd[g] <= end))
                {
                    if ((found != null) && !ReferenceEquals(found, run))
                    {
                        return null;
                    }

                    found = run;
                }
            }
        }

        return found;
    }

    private static bool AllDrawn(LaidOutGlyphs run)
    {
        foreach (GlyphPosition g in run.Glyphs)
        {
            if (g.GlyphId == 0)
            {
                return false;
            }
        }

        return run.Glyphs.Count != 0;
    }

    [Fact]
    public void WithoutAFallbackRobotoDrawsArabicAsMissingGlyphs()
    {
        TrueTypeFontService faces = Faces();
        TextLayout layout = Lay(Mixed, Style(faces, ""));
        LaidOutGlyphs? arabic = RunOf(layout, 3, 7);
        Assert.NotNull(arabic);
        Assert.Same(faces.GetFont("Roboto", 16.0f), arabic.Font);
        Assert.False(AllDrawn(arabic));
    }

    [Fact]
    public void WhatTheFontLacksComesFromTheFirstFallbackThatHasItInARunOfThatFace()
    {
        TrueTypeFontService faces = Faces();

        // A family the service lacks is passed over.
        TextLayout layout = Lay(Mixed, Style(faces, "Missing, 'DejaVu'"));
        LaidOutGlyphs? latin = RunOf(layout, 0, 2);
        LaidOutGlyphs? arabic = RunOf(layout, 3, 7);
        Assert.NotNull(latin);
        Assert.NotNull(arabic);
        Assert.Same(faces.GetFont("Roboto", 16.0f), latin.Font);
        Assert.Same(faces.GetFont("DejaVu", 16.0f), arabic.Font);
        Assert.NotSame(latin, arabic);
        Assert.True(AllDrawn(arabic));
        Assert.True(AllDrawn(latin));
        foreach (GlyphPosition g in arabic.Glyphs)
        {
            // The request's second face.
            Assert.Equal(1, g.Font);
        }

        // Its text and box are its glyphs'.
        Assert.Equal(3, arabic.TextStart);
        Assert.Equal(7, arabic.TextEnd);
    }

    [Fact]
    public void ALineMeasuresWhatItsFacesDrawAndIsAsTallAsTheTallest()
    {
        TrueTypeFontService faces = Faces();
        TextLayout layout = Lay(Mixed, Style(faces, "DejaVu"));
        Assert.Single(layout.Lines);
        float advances = 0.0f;
        foreach (LaidOutGlyphs run in layout.GlyphRuns)
        {
            foreach (GlyphPosition g in run.Glyphs)
            {
                advances += g.Advance;
            }
        }

        Assert.True(TextFixtures.Near(layout.Lines[0].Width, advances, 0.01f));
        float roboto = faces.GetFont("Roboto", 16.0f)!.Font.Metrics.Ascent;
        float dejavu = faces.GetFont("DejaVu", 16.0f)!.Font.Metrics.Ascent;
        Assert.True(layout.Lines[0].Baseline >= CoreMath.Max(roboto, dejavu) - 0.01f);
    }

    [Fact]
    public void LatinAloneKeepsOneRunInTheFontItsFallbacksUnused()
    {
        TrueTypeFontService faces = Faces();
        TextLayout layout = Lay("plain words", Style(faces, "DejaVu"));
        foreach (LaidOutGlyphs run in layout.GlyphRuns)
        {
            Assert.Same(faces.GetFont("Roboto", 16.0f), run.Font);
        }

        Assert.True(TextFixtures.Near(
            layout.Lines[0].Baseline, faces.GetFont("Roboto", 16.0f)!.Font.Metrics.Ascent));
    }

    [Fact]
    public void ASheetsFontFamilyListGivesALabelItsFontItsFallbacksAndDrawsArabic()
    {
        TrueTypeFontService faces = Faces();
        SceneRoot root = SceneFixtures.NewScene();
        root.Context.FontService = faces;
        Label label = new Label();
        root.AddChild(label);
        label.AddClass("mixed");
        label.Text = Mixed;
        StyleManager styles = new StyleManager
        {
            FontService = faces,
        };

        WidgetFixtures.UseSheet(
            styles, ".mixed { font-family: \"Nope\", Roboto, 'DejaVu'; font-size: 16px; }");

        styles.ApplyTree(root);

        Assert.Equal("Roboto", label.GetTextStyle().FontFamily);
        Assert.Equal("DejaVu", label.GetTextStyle().Selection.FallbackFamilies);
        Assert.Same(faces.GetFont("Roboto", 16.0f), label.Font);
        TextLayout layout = label.GetTextLayout().LayoutFor(
            new Rect(0.0f, 0.0f, 400.0f, 40.0f));

        LaidOutGlyphs? arabic = RunOf(layout, 3, 7);
        Assert.NotNull(arabic);
        Assert.Same(faces.GetFont("DejaVu", 16.0f), arabic.Font);
        Assert.True(AllDrawn(arabic));
    }
}
