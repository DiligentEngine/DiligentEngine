using System.Collections.Generic;
using Diligent.Fonts;
using Diligent.Fonts.TrueType;
using Diligent.VFS;
using Xunit;

namespace Diligent.GUI.Tests;

/// @font-face: a sheet names a face of a family and its file; the style manager asks the host's
/// loader for each, once, under the name the face is chosen by ("Brand Bold"), before the restyle
/// that draws in it.
///
/// BOTH CASES OF THE BEEF SUITE that need a StyleManager and a SceneRoot. What the parser reads of
/// a face is [AtRuleTests]', and must not be ported again from here.
public class FontFaceTests
{
    [Fact]
    public void TheLoaderIsAskedOncePerFacePerSheetUnderTheNameTheFaceIsChosenBy()
    {
        TrueTypeFontService service = new TrueTypeFontService();
        List<string> asked = [];
        StyleManager styles = new StyleManager
        {
            FontService = service,
        };

        styles.SetFontFaceLoader((face, source) =>
        {
            asked.Add($"{face}={source}");
            return false;
        });

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "@font-face { font-family: Brand; src: url(b.ttf); font-weight: 700; }"
            + "@font-face { font-family: Brand; src: url(li.ttf); font-weight: 300;"
            + " font-style: italic; }"
            + "@font-face { font-family: Brand; src: url(r.ttf); }", sheet);

        styles.StyleSheet = sheet;
        SceneRoot root = SceneFixtures.NewScene();
        styles.ApplyTree(root);
        Assert.Equal(3, asked.Count);
        Assert.Equal("Brand Bold=b.ttf", asked[0]);
        Assert.Equal("Brand Light Italic=li.ttf", asked[1]);
        Assert.Equal("Brand=r.ttf", asked[2]);
        styles.ApplyTree(root);

        // Not again for the same sheet.
        Assert.Equal(3, asked.Count);
    }

    /// A page's own sheet names faces too: they are asked for when the sheet is set on the page,
    /// and a face the GUI's sheet names already is not asked for again once loaded.
    [Fact]
    public void APagesSheetHasItsFacesAskedForWhenItIsSet()
    {
        TrueTypeFontService service = new TrueTypeFontService();
        List<string> asked = [];
        StyleManager styles = new StyleManager
        {
            FontService = service,
        };

        styles.SetFontFaceLoader((face, source) =>
        {
            asked.Add($"{face}={source}");
            return false;
        });

        SceneRoot root = SceneFixtures.NewScene();
        Panel page = new Panel();
        root.AddChild(page);
        styles.ApplyTree(root);
        Assert.Empty(asked);

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse("@font-face { font-family: Title; src: url(t.ttf); font-weight: 600; }",
            sheet);
        Assert.True(styles.SetSubtreeSheet(page, sheet));
        styles.ApplyTree(root);
        Assert.Equal(["Title SemiBold=t.ttf"], asked);
        styles.ApplyTree(root);
        Assert.Single(asked);
    }

    [Fact]
    public void AFaceLoadedThroughTheHostDrawsTheLabelThatAsksForItsWeight()
    {
        TrueTypeFontService service = new TrueTypeFontService();
        TextFixtures.Load(service, "Brand", TextFixtures.Roboto);
        string dataRoot = DataRoot.FindDataRoot();
        int loads = 0;
        StyleManager styles = new StyleManager
        {
            FontService = service,
        };

        styles.SetFontFaceLoader((face, source) =>
        {
            ++loads;
            string path = DataRoot.DataPath(dataRoot, source.ToString());
            return service.LoadFont(face.ToString(), path) == FontLoadResult.Success;
        });

        // The regular face the service has already is not asked for.
        WidgetFixtures.UseSheet(
            styles,
            "@font-face { font-family: Brand;"
            + " src: url(Engine/Fonts/roboto/Roboto-Regular.ttf); }"
            + "@font-face { font-family: Brand; src: url(Engine/Fonts/roboto/Roboto-Bold.ttf);"
            + " font-weight: bold; }"
            + ".text { font-family: Brand; font-size: 16px; font-weight: 700; }");

        SceneRoot scene = SceneFixtures.NewScene();
        scene.Context.FontService = service;
        Label label = new Label();
        scene.AddChild(label);
        label.AddClass("text");
        label.Text = "Bold";
        styles.ApplyTree(scene);

        Assert.Equal(1, loads);
        Assert.Equal(700, label.GetTextStyle().Selection.Weight);
        Assert.Same(service.GetFont("Brand", 16.0f), label.GetTextLayout().Font);
        Assert.True(service.HasFamily("Brand Bold"));
        TextLayoutDetail.FaceChoice face = new TextLayoutDetail.FaceChoice();
        TextLayoutDetail.ChooseFace(service, "Brand", 700, false, face);
        Assert.Equal("Brand Bold", face.Face);
        Assert.Same(service, label.GetTextLayout().FontService);
        TextLayout layout = label.GetTextLayout().LayoutFor(
            new Rect(0.0f, 0.0f, 400.0f, 40.0f));

        Assert.NotEmpty(layout.GlyphRuns);
        Assert.Same(service.GetFont("Brand Bold", 16.0f), layout.GlyphRuns[0].Font);
        Assert.False(layout.GlyphRuns[0].SyntheticBold);
    }
}
