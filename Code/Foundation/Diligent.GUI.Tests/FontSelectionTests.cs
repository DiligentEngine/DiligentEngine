using Diligent.Fonts.TrueType;
using Xunit;

namespace Diligent.GUI.Tests;

/// font-weight and font-style: a run's face is the family's of the nearest weight in CSS's order,
/// its style matched first; bold and italic are synthesized only where no face has them. The faces
/// are named as font files name them ("Roboto Bold", "Roboto Light Italic"), each loaded under its
/// name.
///
/// ALL SIX CASES OF THE BEEF SUITE. Where the Beef said `using internal`, this reads
/// TextLayoutDetail through the module's InternalsVisibleTo for this project.
public class FontSelectionTests
{
    [Fact]
    public void WeightsAreTriedInCSSsOrder()
    {
        ushort[] order = new ushort[9];
        TextLayoutDetail.WeightOrder(400, order);
        ushort[] normal = [400, 500, 300, 200, 100, 600, 700, 800, 900];
        for (int i = 0; i < 9; i++)
        {
            Assert.Equal(normal[i], order[i]);
        }

        TextLayoutDetail.WeightOrder(300, order);
        ushort[] light = [300, 200, 100, 400, 500, 600, 700, 800, 900];
        for (int i = 0; i < 9; i++)
        {
            Assert.Equal(light[i], order[i]);
        }

        // To the nearest hundred: 700.
        TextLayoutDetail.WeightOrder(650, order);
        ushort[] bold = [700, 800, 900, 600, 500, 400, 300, 200, 100];
        for (int i = 0; i < 9; i++)
        {
            Assert.Equal(bold[i], order[i]);
        }

        Assert.Equal(700, TextLayoutDetail.Bolder(400));
        Assert.Equal(900, TextLayoutDetail.Bolder(700));
        Assert.Equal(400, TextLayoutDetail.Lighter(700));
        Assert.Equal(100, TextLayoutDetail.Lighter(400));
    }

    [Fact]
    public void TheNearestWeightsFaceTheStyleMatchedFirstTheRestSynthesized()
    {
        TrueTypeFontService service = new TrueTypeFontService();
        TextFixtures.Load(service, "X", TextFixtures.Roboto);
        TextFixtures.Load(service, "X Bold", TextFixtures.RobotoBold);
        TextFixtures.Load(service, "X Light Italic", TextFixtures.Roboto);

        TextLayoutDetail.FaceChoice face = new TextLayoutDetail.FaceChoice();
        TextLayoutDetail.ChooseFace(service, "X", 700, false, face);
        Assert.Equal("X Bold", face.Face);
        Assert.False(face.SyntheticBold);

        // None heavier: down to Bold.
        TextLayoutDetail.ChooseFace(service, "X", 900, false, face);
        Assert.Equal("X Bold", face.Face);

        // Up before down.
        TextLayoutDetail.ChooseFace(service, "X", 600, false, face);
        Assert.Equal("X Bold", face.Face);

        // 500 then down: the regular.
        TextLayoutDetail.ChooseFace(service, "X", 500, false, face);
        Assert.Equal("X", face.Face);
        TextLayoutDetail.ChooseFace(service, "X", 300, true, face);
        Assert.Equal("X Light Italic", face.Face);
        Assert.False(face.SyntheticItalic);

        // Italic before weight: the light italic face, emboldened.
        TextLayoutDetail.ChooseFace(service, "X", 700, true, face);
        Assert.Equal("X Light Italic", face.Face);
        Assert.True(face.SyntheticBold);
        Assert.False(face.SyntheticItalic);

        // No face of the family: asked for as it is, all of it synthesized.
        TextLayoutDetail.ChooseFace(service, "Y", 700, true, face);
        Assert.Equal("Y", face.Face);
        Assert.True(face.SyntheticBold);
        Assert.True(face.SyntheticItalic);
    }

    /// Roboto's regular and bold faces, loaded under the names a family's faces take.
    private static TrueTypeFontService LoadRoboto()
    {
        TrueTypeFontService service = new TrueTypeFontService();
        TextFixtures.Load(service, "Roboto", TextFixtures.Roboto);
        TextFixtures.Load(service, "Roboto Bold", TextFixtures.RobotoBold);
        return service;
    }

    /// A label of class `text` in a panel of class `outer`, in a GUI over `faces`, styled by `css`.
    private sealed class Scene
    {
        public Scene(TrueTypeFontService faces, string css)
        {
            Root = SceneFixtures.NewScene();
            Panel = new Panel();
            Label = new Label();
            Styles = new StyleManager();
            Root.Context.FontService = faces;
            Root.AddChild(Panel);
            Panel.AddChild(Label);
            Panel.AddClass("outer");
            Label.AddClass("text");
            Label.Text = "Words";
            Styles.FontService = faces;
            WidgetFixtures.UseSheet(Styles, css);
            Styles.ApplyTree(Root);
        }

        public SceneRoot Root { get; }

        public Panel Panel { get; }

        public Label Label { get; }

        public StyleManager Styles { get; }

        public LaidOutGlyphs FirstRun
        {
            get
            {
                TextLayout layout = Label.GetTextLayout().LayoutFor(
                    new Rect(0.0f, 0.0f, 400.0f, 40.0f));

                Assert.NotEmpty(layout.GlyphRuns);
                return layout.GlyphRuns[0];
            }
        }
    }

    [Fact]
    public void FontWeightInASheetDrawsALabelInTheFamilysBoldFace()
    {
        TrueTypeFontService faces = LoadRoboto();
        Scene scene = new Scene(
            faces, ".text { font-family: Roboto; font-size: 16px; font-weight: bold; }");

        Assert.Equal(700, scene.Label.GetTextStyle().Selection.Weight);
        LaidOutGlyphs run = scene.FirstRun;
        Assert.Same(faces.GetFont("Roboto Bold", 16.0f), run.Font);
        Assert.False(run.SyntheticBold);
        Assert.False(run.SyntheticItalic);
    }

    [Fact]
    public void ALightWeightRobotoLacksFallsToTheRegularItalicItLacksIsSlanted()
    {
        TrueTypeFontService faces = LoadRoboto();
        Scene scene = new Scene(
            faces,
            ".text { font-family: Roboto; font-size: 16px; font-weight: 300;"
            + " font-style: italic; }");

        LaidOutGlyphs run = scene.FirstRun;
        Assert.Same(faces.GetFont("Roboto", 16.0f), run.Font);
        Assert.False(run.SyntheticBold);
        Assert.True(run.SyntheticItalic);
    }

    [Fact]
    public void WeightAndStyleInheritBolderAndLighterAreOfTheParents()
    {
        TrueTypeFontService faces = LoadRoboto();
        Scene scene = new Scene(
            faces,
            ".outer { font-family: Roboto; font-size: 16px; font-weight: 700;"
            + " font-style: italic; } .text { font-weight: bolder; }");

        Assert.Equal(900, scene.Label.GetTextStyle().Selection.Weight);
        Assert.True(scene.Label.GetTextStyle().Selection.Italic);
        WidgetFixtures.UseSheet(
            scene.Styles, ".outer { font-weight: 700; } .text { font-weight: lighter; }");

        scene.Styles.ApplyTree(scene.Root);
        Assert.Equal(400, scene.Label.GetTextStyle().Selection.Weight);
        Assert.False(scene.Label.GetTextStyle().Selection.Italic);
    }

    [Fact]
    public void CodesWeightIsPinnedOverTheSheets()
    {
        TrueTypeFontService faces = LoadRoboto();
        Scene scene = new Scene(
            faces, ".text { font-family: Roboto; font-size: 16px; font-weight: 300; }");

        scene.Label.SetFontWeight(700);
        scene.Styles.ApplyTree(scene.Root);
        Assert.Equal(700, scene.Label.GetTextStyle().Selection.Weight);
        Assert.Same(faces.GetFont("Roboto Bold", 16.0f), scene.FirstRun.Font);
    }
}
