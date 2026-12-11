using Xunit;

namespace Diligent.GUI.Tests;

/// What the parser reads of the at-rules a sheet carries: @font-face, @import and @keyframes.
///
/// FOUR CASES FROM THREE BEEF SUITES, gathered here because what each suite has left needs a
/// StyleManager and a SceneRoot: the loader being asked once per face, a face drawn through the
/// host, the order imported rules land in, and the animation runtime. FontFaceTests.bf keeps two
/// cases, ImportTests.bf one, and KeyframesTests.bf nine, and none of these four may be ported
/// again with them.
public class AtRuleTests
{
    [Fact]
    public void TheParserReadsAFacesFamilySourceWeightAndStyle()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "@font-face { font-family: \"Brand\"; "
            + "src: url('fonts/brand-bold.ttf') format(\"truetype\"), url(other.woff); "
            + "font-weight: bold; }"
            + "@font-face { font-family: Brand; src: url(fonts/brand-italic.ttf); "
            + "font-style: italic; font-weight: 300; }"
            + "@font-face { src: url(no-family.ttf); }"
            + ".a { color: red; }",
            sheet);

        // The third face has no family, so it is dropped.
        Assert.Equal(2, sheet.FontFaces.Count);

        FontFaceRule bold = sheet.FontFaces[0];
        Assert.Equal("Brand", bold.Family);

        // The FIRST source of the list, with url() and quotes off and the format() ignored.
        Assert.Equal("fonts/brand-bold.ttf", bold.Source);
        Assert.Equal(700, bold.Weight);
        Assert.False(bold.Italic);

        FontFaceRule light = sheet.FontFaces[1];
        Assert.Equal("fonts/brand-italic.ttf", light.Source);
        Assert.Equal(300, light.Weight);
        Assert.True(light.Italic);

        // The ordinary rule after them still parses.
        Assert.Equal(1, sheet.RuleCount);
    }

    [Fact]
    public void TheParserReadsUrlAndQuotedPaths()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "@import url(\"theme/base.css\"); @import 'theme/extra.css' screen; "
            + ".a { color: red; }",
            sheet);

        Assert.Equal(2, sheet.Imports.Count);
        Assert.Equal("theme/base.css", sheet.Imports[0]);

        // The media list after the path is ignored.
        Assert.Equal("theme/extra.css", sheet.Imports[1]);
        Assert.Equal(1, sheet.RuleCount);
    }

    [Fact]
    public void ParseNamesOffsetsPercentFromToAndStopDeclarations()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "@keyframes pulse { 0% { opacity: 1; } 50% { opacity: 0.25; } 100% { opacity: 1; } }"
            + "@keyframes fade  { from { opacity: 1; } to { opacity: 0; } }",
            sheet);

        Assert.Equal(2, sheet.KeyframesCount);

        Keyframes? pulse = sheet.FindKeyframes("pulse");
        Assert.NotNull(pulse);
        Assert.Equal(3, pulse.Stops.Count);
        Assert.True(TextFixtures.Near(pulse.Stops[0].Offset, 0.0f));
        Assert.True(TextFixtures.Near(pulse.Stops[1].Offset, 0.5f));
        Assert.True(TextFixtures.Near(pulse.Stops[2].Offset, 1.0f));
        Assert.Single(pulse.Stops[1].Properties);

        Keyframes? fade = sheet.FindKeyframes("fade");
        Assert.NotNull(fade);
        Assert.Equal(2, fade.Stops.Count);

        // `from` and `to` by name, not as percentages.
        Assert.True(TextFixtures.Near(fade.Stops[0].Offset, 0.0f));
        Assert.True(TextFixtures.Near(fade.Stops[1].Offset, 1.0f));
    }

    [Fact]
    public void ACommaOffsetListSharesTheBlock()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse("@keyframes blink { 0%, 100% { opacity: 1; } 50% { opacity: 0; } }",
            sheet);

        Keyframes? blink = sheet.FindKeyframes("blink");
        Assert.NotNull(blink);

        // 0%, 100% and 50%: a stop per offset, the two sharing the block.
        Assert.Equal(3, blink.Stops.Count);
    }
}
