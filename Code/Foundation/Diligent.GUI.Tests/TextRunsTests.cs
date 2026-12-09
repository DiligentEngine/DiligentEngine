using System;
using System.Text;
using Diligent.Core;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

/// Rich text runs and their markup: what each tag sets, how runs merge and nest, and that nothing
/// malformed is ever dropped.
///
/// Ported from the Beef's TextRunsTests, all nine of its cases. Its Near comes from TextFixtures,
/// whose other half loads a real font file through a font service, which nothing here needs; the
/// one helper is local until that fixture has a reason to come over.
public class TextRunsTests
{
    /// Within a relative epsilon, as TextFixtures.Near is.
    private static bool Near(float a, float b, float epsilon = 1.2e-5f) =>
        MathF.Abs(a - b) < epsilon * (1.0f + MathF.Max(MathF.Abs(a), MathF.Abs(b)));

    private static string Plain(TextDocument doc)
    {
        StringBuilder text = new StringBuilder();
        doc.PlainText(text);
        return text.ToString();
    }

    [Fact]
    public void PlainTextIsOneUnstyledRun()
    {
        TextDocument doc = new TextDocument();
        TextMarkup.Parse("Your mark wears a gown", doc);

        TextRun run = Assert.Single(doc.Runs);
        Assert.Equal("Your mark wears a gown", run.Text);
        Assert.False(run.TextColor.HasValue);
        Assert.False(run.Bold);
        Assert.Empty(doc.Diagnostics);
    }

    [Fact]
    public void TagsStyleTheirSpanAndNest()
    {
        TextDocument doc = new TextDocument();
        TextMarkup.Parse(
            "Your mark wears [color=#d04060][b]a rose[/b] gown[/color] [size=24][i]now[/]", doc);

        Assert.Equal(5, doc.Runs.Count);
        Assert.Equal("Your mark wears ", doc.Runs[0].Text);
        Assert.Equal("a rose", doc.Runs[1].Text);
        Assert.True(doc.Runs[1].Bold);
        Assert.True(doc.Runs[1].TextColor.HasValue);
        Assert.True(Near(doc.Runs[1].TextColor!.Value.R, 0xd0 / 255.0f));
        Assert.Equal(" gown", doc.Runs[2].Text);
        Assert.False(doc.Runs[2].Bold);

        // Still inside the colour.
        Assert.True(doc.Runs[2].TextColor.HasValue);

        Assert.Equal(" ", doc.Runs[3].Text);
        Assert.False(doc.Runs[3].TextColor.HasValue);
        Assert.Equal("now", doc.Runs[4].Text);
        Assert.True(doc.Runs[4].Italic);
        Assert.True(doc.Runs[4].Size.HasValue);
        Assert.True(Near(doc.Runs[4].Size!.Value, 24.0f));
        Assert.Empty(doc.Diagnostics);
        Assert.Equal("Your mark wears a rose gown now", Plain(doc));
    }

    [Fact]
    public void FontsUnderlineLinksAndIcons()
    {
        TextDocument doc = new TextDocument();
        TextMarkup.Parse(
            "[font=Chewy][u]Hi[/u][/font] [icon=Icons/rose.png] [link=hint]what?[/link]", doc);

        Assert.Equal(5, doc.Runs.Count);
        Assert.NotNull(doc.Runs[0].Family);
        Assert.Equal("Chewy", doc.Runs[0].Family);
        Assert.True(doc.Runs[0].Underline);
        Assert.True(doc.Runs[2].IsIcon);
        Assert.Equal("Icons/rose.png", doc.Runs[2].Icon);
        Assert.Empty(doc.Runs[2].Text);
        Assert.Equal("hint", doc.Runs[4].Link);
        Assert.Equal("what?", doc.Runs[4].Text);
        Assert.Equal("Hi ￼ what?", Plain(doc));
    }

    [Fact]
    public void ADoubledBracketIsALiteralOneAndALoneCloseIsText()
    {
        TextDocument doc = new TextDocument();
        TextMarkup.Parse("[[b]] is not bold ]", doc);

        TextRun run = Assert.Single(doc.Runs);
        Assert.Equal("[b]] is not bold ]", run.Text);
        Assert.False(run.Bold);
        Assert.Empty(doc.Diagnostics);
    }

    [Fact]
    public void MalformedTagsStayAsTextAndAreReported()
    {
        TextDocument doc = new TextDocument();
        TextMarkup.Parse("a [blink]b[/blink] [size=big]c [color=nope]d [/i] [b=1]e [ f", doc);

        // Every character of the source is still there.
        Assert.Equal("a [blink]b[/blink] [size=big]c [color=nope]d [/i] [b=1]e [ f", Plain(doc));
        foreach (TextRun run in doc.Runs)
        {
            Assert.False(run.Bold);
            Assert.False(run.Size.HasValue);
            Assert.False(run.TextColor.HasValue);
        }

        // blink, /blink, size, color, /i, b=1, and the unclosed bracket.
        Assert.Equal(7, doc.Diagnostics.Count);
        Assert.Equal(2, doc.Diagnostics[0].Offset);
    }

    [Fact]
    public void AClosePastInnerTagsClosesThemTooAndColourNamesResolve()
    {
        TextMarkupColorResolver palette = name =>
            name.Equals("gold", StringComparison.Ordinal)
                ? new Color(1.0f, 0.8f, 0.2f, 1.0f)
                : null;

        TextDocument doc = new TextDocument();
        TextMarkup.Parse("[color=$gold][b]x[/color]y [color=red]z", palette, doc);

        Assert.Equal(3, doc.Runs.Count);
        Assert.True(doc.Runs[0].Bold);
        Assert.True(doc.Runs[0].TextColor.HasValue);
        Assert.True(Near(doc.Runs[0].TextColor!.Value.G, 0.8f));

        // Closed with the colour.
        Assert.False(doc.Runs[1].Bold);
        Assert.False(doc.Runs[1].TextColor.HasValue);

        // A named CSS colour, without the resolver's help.
        Assert.True(doc.Runs[2].TextColor.HasValue);
        Assert.True(Near(doc.Runs[2].TextColor!.Value.R, 1.0f));

        // [/color] closing the [b] inside it.
        Assert.Single(doc.Diagnostics);
    }

    [Fact]
    public void OutlineShadowAndGlowTagsSetTheirPartOfARunsEffects()
    {
        TextDocument doc = new TextDocument();
        TextMarkup.Parse(
            "[outline=2 #102030]Hunt[shadow=1 2 3 red] the[/shadow][/outline] [glow=6]mask[/glow]"
                + " [shadow=4 5]free[/]",
            doc);

        Assert.Empty(doc.Diagnostics);
        Assert.Equal(6, doc.Runs.Count);

        // An outline alone, its colour as written.
        Assert.Equal((byte)TextEffectPart.TextEffectOutline, doc.Runs[0].EffectParts);
        Assert.True(Near(doc.Runs[0].Effects.OutlineWidth, 2.0f));
        Assert.True(Near(doc.Runs[0].Effects.OutlineColor.G, 0x20 / 255.0f));

        // A shadow inside it: both parts.
        Assert.Equal(
            (byte)((byte)TextEffectPart.TextEffectOutline | (byte)TextEffectPart.TextEffectShadow),
            doc.Runs[1].EffectParts);
        Assert.True(Near(doc.Runs[1].Effects.ShadowOffset.X, 1.0f));
        Assert.True(Near(doc.Runs[1].Effects.ShadowOffset.Y, 2.0f));
        Assert.True(Near(doc.Runs[1].Effects.ShadowBlur, 3.0f));
        Assert.True(Near(doc.Runs[1].Effects.ShadowColor.R, 1.0f));

        // The space after both closed.
        Assert.Equal(0, doc.Runs[2].EffectParts);

        // A glow takes white without a colour, and a shadow half black with no blur.
        Assert.Equal((byte)TextEffectPart.TextEffectGlow, doc.Runs[3].EffectParts);
        Assert.True(Near(doc.Runs[3].Effects.GlowRadius, 6.0f));
        Assert.True(Near(doc.Runs[3].Effects.GlowColor.R, 1.0f));
        Assert.True(Near(doc.Runs[5].Effects.ShadowBlur, 0.0f));
        Assert.True(Near(doc.Runs[5].Effects.ShadowColor.A, 0.5f));
    }

    [Fact]
    public void ARunsEffectsTakeTheControlsForThePartsItLeavesOut()
    {
        TextDocument doc = new TextDocument();
        TextMarkup.Parse("[outline=0]plain[/] [glow=3 yellow]bright", doc);

        Assert.Equal(3, doc.Runs.Count);

        TextEffects control = new TextEffects
        {
            OutlineWidth = 1.0f,
            ShadowColor = new Color(0.0f, 0.0f, 0.0f, 1.0f),
            ShadowOffset = new Float2(2.0f, 2.0f),
        };

        // [outline=0] turns the control's outline off and keeps its shadow.
        TextEffects plain = doc.Runs[0].EffectsOver(control);
        Assert.False(plain.HasOutline);
        Assert.True(plain.HasShadow);

        // An unmarked run is the control's.
        Assert.Equal(control, doc.Runs[1].EffectsOver(control));

        TextEffects bright = doc.Runs[2].EffectsOver(control);
        Assert.True(bright.HasOutline);
        Assert.True(bright.HasGlow);
        Assert.True(Near(bright.GlowRadius, 3.0f));
    }

    [Fact]
    public void MalformedEffectTagsAreReportedAndKeptAsText()
    {
        // A width without a number, a shadow with one offset, a glow with two radii, and a colour
        // that is not last.
        TextDocument doc = new TextDocument();
        TextMarkup.Parse("[outline=red]a [shadow=2]b [glow=1 2]c [outline=#fff 1]d", doc);

        Assert.Equal("[outline=red]a [shadow=2]b [glow=1 2]c [outline=#fff 1]d", Plain(doc));
        Assert.Equal(4, doc.Diagnostics.Count);
        foreach (TextRun run in doc.Runs)
        {
            Assert.Equal(0, run.EffectParts);
        }
    }
}
