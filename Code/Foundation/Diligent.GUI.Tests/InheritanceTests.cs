using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.Imaging;
using Xunit;

namespace Diligent.GUI.Tests;

/// A face that answers to the family and size it was made for.
internal sealed class NamedFont : IFont
{
    private readonly float m_size;

    public NamedFont(string family, float size)
    {
        FamilyName = family;
        m_size = size;
    }

    public string FamilyName { get; }

    public Span<byte> SourceData => default;

    public FontMetrics Metrics =>
        new FontMetrics(m_size * 0.8f, -m_size * 0.2f, 0.0f, m_size, 1.0f);

    public float PixelHeight => m_size;

    public GlyphInfo GetGlyphInfo(int codepoint) => new GlyphInfo
    {
        Codepoint = codepoint,
        AdvanceWidth = m_size * 0.5f,
    };

    public float GetKerning(int firstCodepoint, int secondCodepoint) => 0.0f;

    public bool HasGlyph(int codepoint) => true;

    public float MeasureString(ReadOnlySpan<char> text) => text.Length * m_size * 0.5f;

    public float MeasureString(ReadOnlySpan<char> text, List<GlyphPosition> outPositions) =>
        MeasureString(text);
}

/// One cached font per family and size asked for.
internal sealed class NamedFonts : IFontService
{
    private readonly List<CachedFont> m_fonts = [];

    public string DefaultFontFamily => "default";

    public CachedFont? GetFont(float pixelHeight) => GetFont("default", pixelHeight);

    public CachedFont? GetFont(string familyName, float pixelHeight)
    {
        foreach (CachedFont f in m_fonts)
        {
            if ((f.Font.FamilyName == familyName) && (f.Font.PixelHeight == pixelHeight))
            {
                return f;
            }
        }

        CachedFont font = new CachedFont(new NamedFont(familyName, pixelHeight), null!);
        m_fonts.Add(font);
        return font;
    }

    public ImageData? GetAtlasTexture(CachedFont? font) => null;

    public ImageData? GetAtlasTexture(string familyName, float pixelHeight) => null;

    public void ReleaseFont(CachedFont? font)
    {
    }

    public bool HasFamily(string familyName) => true;
}

/// Inheritance: the text properties pass down through nodes that draw no text (colour, the font,
/// text-align, white-space, line-height, letter-spacing), a declared value wins over them, a
/// parent's change reaches its subtree, and inherit, initial and unset; text-overflow and
/// line-clamp do not inherit.
///
/// ALL FIVE CASES OF THE BEEF SUITE.
public class InheritanceTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    private static bool Same(Color a, Color b) =>
        (a.R == b.R) && (a.G == b.G) && (a.B == b.B) && (a.A == b.A);

    /// A label in a panel in a panel of class `outer`, styled by `css` over named fonts.
    private sealed class Bed
    {
        public Bed(string css)
        {
            Faces = new NamedFonts();
            Root = SceneFixtures.NewScene();
            Panel = new Panel();
            Inner = new Panel();
            Label = new Label();
            Styles = new StyleManager();
            Root.AddChild(Panel);
            Panel.AddChild(Inner);
            Inner.AddChild(Label);
            Panel.AddClass("outer");
            Styles.FontService = Faces;
            WidgetFixtures.UseSheet(Styles, css);
            Styles.ApplyTree(Root);
        }

        public NamedFonts Faces { get; }

        public SceneRoot Root { get; }

        public Panel Panel { get; }

        public Panel Inner { get; }

        public Label Label { get; }

        public StyleManager Styles { get; }

        public void Restyle() => Styles.ApplyTree(Root);
    }

    [Fact]
    public void ColourTheFontAndTextAlignPassDownThroughNodesThatDrawNoText()
    {
        Bed bed = new Bed(
            ".outer { color: #ff0000; font-family: Serif; font-size: 20px; text-align: center;"
            + " vertical-align: bottom; }");

        Assert.True(Same(bed.Label.TextColor, new Color(1.0f, 0.0f, 0.0f, 1.0f)));
        Assert.NotNull(bed.Label.Font);
        Assert.Equal("Serif", bed.Label.Font.Font.FamilyName);
        Assert.True(Near(bed.Label.Font.Font.PixelHeight, 20.0f));
        Assert.Equal(TextHAlign.Center, bed.Label.TextAlignH);

        // vertical-align does not inherit: the label's own.
        Assert.Equal(TextVAlign.Middle, bed.Label.TextAlignV);
    }

    [Fact]
    public void ADeclaredValueWinsASizeAloneKeepsTheInheritedFamilyAndItAllGoesWhenTheRuleDoes()
    {
        Bed bed = new Bed(
            ".outer { color: #ff0000; font-family: Serif; font-size: 20px; }"
            + " label.big { font-size: 30px; } label.blue { color: #0000ff; }");

        Color own = Color.White;
        bed.Label.AddClass("big");
        bed.Label.AddClass("blue");
        bed.Restyle();
        Assert.True(Same(bed.Label.TextColor, new Color(0.0f, 0.0f, 1.0f, 1.0f)));
        Assert.Equal("Serif", bed.Label.Font!.Font.FamilyName);
        Assert.True(Near(bed.Label.Font.Font.PixelHeight, 30.0f));

        bed.Label.RemoveClass("blue");
        bed.Restyle();

        // The parent's again.
        Assert.True(Same(bed.Label.TextColor, new Color(1.0f, 0.0f, 0.0f, 1.0f)));

        bed.Panel.RemoveClass("outer");
        bed.Label.RemoveClass("big");
        bed.Restyle();

        // Nobody sets it: the label's own.
        Assert.True(Same(bed.Label.TextColor, own));
        Assert.Null(bed.Label.Font);
    }

    [Fact]
    public void AParentsChangeReachesItsSubtreeFromTheSheetOrFromCode()
    {
        Bed bed = new Bed(".outer { color: #ff0000; } .outer.cool { color: #00ffff; }");
        bed.Panel.AddClass("cool");
        bed.Restyle();
        Assert.True(Same(bed.Label.TextColor, new Color(0.0f, 1.0f, 1.0f, 1.0f)));

        // Code's colour on the middle panel is its own, and the label below takes it.
        bed.Inner.TextColor = new Color(0.0f, 1.0f, 0.0f, 1.0f);
        bed.Restyle();
        Assert.True(Same(bed.Label.TextColor, new Color(0.0f, 1.0f, 0.0f, 1.0f)));
        bed.Panel.RemoveClass("cool");
        bed.Restyle();
        Assert.True(Same(bed.Inner.TextColor, new Color(0.0f, 1.0f, 0.0f, 1.0f)));
    }

    [Fact]
    public void InheritInitialAndUnset()
    {
        Bed bed = new Bed(
            ".outer { color: #ff0000; padding: 6px; } "
            + "label.mine { color: initial; } "
            + "label.pass { color: unset; } "
            + "panel.copy { padding: inherit; } "
            + "panel.grow { padding: 4px; width: 50px; }"
            + " panel.grow.reset { width: initial; padding: unset; }");

        bed.Label.AddClass("mine");
        bed.Restyle();

        // initial: its own, not the parent's.
        Assert.True(Same(bed.Label.TextColor, Color.White));
        bed.Label.RemoveClass("mine");
        bed.Label.AddClass("pass");
        bed.Restyle();

        // unset on an inherited property: inherit.
        Assert.True(Same(bed.Label.TextColor, new Color(1.0f, 0.0f, 0.0f, 1.0f)));

        bed.Inner.AddClass("copy");
        bed.Restyle();

        // inherit on one that does not: the parent's.
        Assert.True(Near(bed.Inner.Padding.Left, 6.0f));

        bed.Inner.RemoveClass("copy");
        bed.Inner.AddClass("grow");
        bed.Restyle();
        Assert.Equal(LayoutLength.Px(50.0f), bed.Inner.LayoutStyle.Width);
        bed.Inner.AddClass("reset");
        bed.Restyle();

        // initial: the table's (auto).
        Assert.True(bed.Inner.LayoutStyle.Width.IsAuto);

        // unset: initial, the node's own.
        Assert.True(Near(bed.Inner.Padding.Left, 0.0f));
    }

    [Fact]
    public void WhiteSpaceLineHeightAndLetterSpacingPassDownTextOverflowAndLineClampDoNot()
    {
        Bed bed = new Bed(
            ".outer { font-family: Serif; font-size: 20px; white-space: pre-wrap;"
            + " line-height: 1.5; letter-spacing: 2px; text-overflow: ellipsis; line-clamp: 2; } "
            + "label.fixed { line-height: 24px; white-space: nowrap; }"
            + " label.cut { text-overflow: ellipsis-middle; line-clamp: 3; }");

        UINode.TextStyle text = bed.Label.GetTextStyle();
        Assert.Equal(TextWhiteSpace.PreWrap, text.WhiteSpace);
        Assert.True(text.LineHeightFactor);

        // 1.5 of its own 20px.
        Assert.True(Near(text.LineHeightPixels, 30.0f));
        Assert.True(Near(text.LetterSpacing, 2.0f));

        // Not inherited.
        Assert.Equal(TextOverflow.Clip, bed.Label.TextOverflow);
        Assert.Equal(0, bed.Label.LineClamp);

        bed.Label.AddClass("fixed");
        bed.Label.AddClass("cut");
        bed.Restyle();
        Assert.Equal(TextWhiteSpace.NoWrap, bed.Label.GetTextStyle().WhiteSpace);
        Assert.True(Near(bed.Label.GetTextStyle().LineHeightPixels, 24.0f));
        Assert.Equal(TextOverflow.EllipsisMiddle, bed.Label.TextOverflow);
        Assert.Equal(3, bed.Label.LineClamp);

        bed.Label.RemoveClass("cut");
        bed.Panel.RemoveClass("outer");
        bed.Restyle();

        // The rule went: its own again.
        Assert.Equal(TextOverflow.Clip, bed.Label.TextOverflow);
        Assert.Equal(0, bed.Label.LineClamp);
        Assert.True(Near(bed.Label.GetTextStyle().LetterSpacing, 0.0f));

        // Code's value is code's.
        bed.Label.RemoveClass("fixed");
        bed.Label.WhiteSpace = TextWhiteSpace.Pre;
        bed.Panel.AddClass("outer");
        bed.Restyle();
        Assert.Equal(TextWhiteSpace.Pre, bed.Label.GetTextStyle().WhiteSpace);
    }
}
