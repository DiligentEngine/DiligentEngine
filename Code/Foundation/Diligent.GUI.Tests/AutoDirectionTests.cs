using Diligent.Fonts;
using Diligent.Fonts.Bidi;
using Diligent.Fonts.TrueType;
using Xunit;

namespace Diligent.GUI.Tests;

/// direction: auto: each paragraph of a node's text runs as its first strong character reads, typed
/// or translated; one with none runs as the node's boxes do. With the resolver installed and
/// without. Over DejaVu Sans Mono, which draws Arabic.
///
/// ALL FOUR CASES OF THE BEEF SUITE.
public class AutoDirectionTests
{
    /// Salaam, then a Latin word.
    private const string ArabicFirst = "سلام ok";

    private const string LatinFirst = "ok سلام";

    private static TrueTypeFontService DejaVu()
    {
        TrueTypeFontService service = new TrueTypeFontService();
        TextFixtures.Load(service, "DejaVu", TextFixtures.DejaVuMono);
        return service;
    }

    private static TextLayout Lay(
        TrueTypeFontService font, string text, bool autoRightToLeft)
    {
        TextLayoutStyle style = new TextLayoutStyle
        {
            Font = font.GetFont("DejaVu", 16.0f),
            Family = "DejaVu",
            Size = 16.0f,
            Direction = TextDirection.Auto,
            AutoRightToLeft = autoRightToLeft,
        };

        return TextLayout.LayOutText(
            TextFixtures.OneRun(text, new TextDocument()), style, new TextLayout());
    }

    [Fact]
    public void AParagraphRunsAsItsFirstStrongCharacterReadsEachParagraphItsOwn()
    {
        TrueTypeFontService font = DejaVu();
        BidiAlgorithm.Install();
        try
        {
            Assert.True(Lay(font, ArabicFirst, false).Lines[0].RightToLeft);
            Assert.False(Lay(font, LatinFirst, true).Lines[0].RightToLeft);
            TextLayout layout = Lay(font, ArabicFirst + "\n" + LatinFirst, false);
            Assert.Equal(2, layout.Lines.Count);
            Assert.True(layout.Lines[0].RightToLeft);
            Assert.False(layout.Lines[1].RightToLeft);
        }
        finally
        {
            BidiAlgorithm.Uninstall();
        }
    }

    [Fact]
    public void DigitsAndPunctuationAloneRunAsTheNodeDoes()
    {
        TrueTypeFontService font = DejaVu();
        BidiAlgorithm.Install();
        try
        {
            Assert.True(Lay(font, "42 - 7", true).Lines[0].RightToLeft);
            Assert.False(Lay(font, "42 - 7", false).Lines[0].RightToLeft);

            // An empty field's caret on its node's start.
            Assert.True(Lay(font, "", true).Lines[0].RightToLeft);
        }
        finally
        {
            BidiAlgorithm.Uninstall();
        }
    }

    [Fact]
    public void WithoutAResolverTheFirstStrongCharacterStillDecides()
    {
        TrueTypeFontService font = DejaVu();
        Assert.True(Lay(font, ArabicFirst, false).Lines[0].RightToLeft);
        Assert.False(Lay(font, LatinFirst, true).Lines[0].RightToLeft);
    }

    [Fact]
    public void ASheetsDirectionAutoSetsALabelsParagraphsByItsTextItsBoxesByItsParent()
    {
        TrueTypeFontService font = DejaVu();
        BidiAlgorithm.Install();
        try
        {
            SceneRoot root = SceneFixtures.NewScene();
            Panel panel = new Panel();
            Label label = new Label();
            root.AddChild(panel);
            panel.AddChild(label);
            panel.AddClass("page");
            label.AddClass("field");
            label.Font = font.GetFont("DejaVu", 16.0f);
            StyleManager styles = new StyleManager();
            WidgetFixtures.UseSheet(
                styles, ".page { direction: rtl; } .field { direction: auto; }");

            styles.ApplyTree(root);

            Assert.Equal(Node.LayoutDirection.Auto, label.GetLayoutDirection());

            // Its boxes: as the page's.
            Assert.True(label.IsRightToLeft);
            Assert.Equal(TextDirection.Auto, label.GetTextLayout().Direction.Direction);
            Assert.True(label.GetTextLayout().Direction.AutoRightToLeft);
            label.Text = LatinFirst;
            Assert.False(label.GetTextLayout()
                .LayoutFor(new Rect(0.0f, 0.0f, 400.0f, 40.0f)).Lines[0].RightToLeft);

            label.Text = ArabicFirst;
            Assert.True(label.GetTextLayout()
                .LayoutFor(new Rect(0.0f, 0.0f, 400.0f, 40.0f)).Lines[0].RightToLeft);

            Assert.Equal("auto", label.Direction);
        }
        finally
        {
            BidiAlgorithm.Uninstall();
        }
    }
}
