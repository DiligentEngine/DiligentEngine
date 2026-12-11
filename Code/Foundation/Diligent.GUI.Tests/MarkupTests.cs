using System.Collections.Generic;
using Xunit;

namespace Diligent.GUI.Tests;

/// MarkupLoader: inflate a widget tree from XML, element to widget, nesting to children, id and
/// class to identity, claimed attributes (text) structural, and everything else applied as inline
/// CSS through the StyleApplier.
///
/// ALL ELEVEN CASES OF THE BEEF SUITE. The last one read the GUI's warnings through a RingLogger
/// hung on the global logger; this port's loader collects them in a list through SetDiagnostics,
/// which is what DiagnosticTests reads too, so the case asks the list instead of the log.
public class MarkupTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    [Fact]
    public void InflatesANestedTreeWithIdentityAndStructuralAttributes()
    {
        Node? root = MarkupFixtures.Load(
            "<Panel flex-direction=\"row\" gap=\"6\" id=\"root\">\n"
            + "    <Label text=\"Title\" text-align=\"center\"/>\n"
            + "    <Button text=\"OK\" class=\"accent primary\"/>\n"
            + "</Panel>");

        Assert.NotNull(root);

        Panel? layout = root as Panel;
        Assert.NotNull(layout);
        Assert.Equal("root", layout.Id);
        Assert.Equal(FlexDirection.Row, layout.LayoutStyle.Direction);
        Assert.True(Near(layout.LayoutStyle.ColumnGap, 6.0f));
        Assert.Equal(2, layout.ChildCount);

        Label? title = layout.GetChildAt(0) as Label;
        Assert.NotNull(title);
        Assert.Equal("Title", title.Text);
        Assert.Equal(TextHAlign.Center, title.TextAlignH);

        Button? button = layout.GetChildAt(1) as Button;
        Assert.NotNull(button);
        Assert.Equal("OK", button.Text);
        Assert.True(button.HasClass("accent"));
        Assert.True(button.HasClass("primary"));
    }

    [Fact]
    public void UnclaimedAttributesAreAppliedAsInlineCss()
    {
        Node? root = MarkupFixtures.Load(
            "<Label text=\"Hi\" width=\"120\" height=\"30\" background-color=\"#ff0000\""
            + " padding=\"4\"/>");

        Assert.NotNull(root);
        Label? label = root as Label;
        Assert.NotNull(label);
        _ = label.UpdateLayout();

        Assert.True(Near(label.Size.X, 120.0f));
        Assert.True(Near(label.Size.Y, 30.0f));
        Assert.True(Near(label.Padding.Left, 4.0f));
        Assert.True(Near(label.Box.BackgroundColor.R, 1.0f));
    }

    [Fact]
    public void CssLengthUnitsWorkInMarkupThroughTheApplier()
    {
        ElementTypes.RegisterGuiElements();
        ElementSet elements = new ElementSet();

        // 2rem to 20.
        LengthContext ctx = new LengthContext
        {
            RootFontSize = 10.0f,
        };

        MarkupLoader loader = new MarkupLoader(elements, null, null, ctx);
        Node? root = loader.LoadFromString("<Button width=\"2rem\"/>");
        Assert.NotNull(root);
        _ = root.UpdateLayout();
        Assert.True(Near(((Button)root).Size.X, 20.0f));
    }

    [Fact]
    public void AnUnknownRootElementYieldsNullUnknownChildrenAreSkipped()
    {
        Assert.Null(MarkupFixtures.Load("<NotAWidget/>"));

        Node? root = MarkupFixtures.Load(
            "<Panel><Label text=\"a\"/><Bogus/><Label text=\"b\"/></Panel>");

        Assert.NotNull(root);

        // The <Bogus/> child was skipped.
        Assert.Equal(2, root.ChildCount);
    }

    [Fact]
    public void AParseErrorYieldsNull()
    {
        // Unterminated.
        Assert.Null(MarkupFixtures.Load("<Panel><Label text=\"x\""));
    }

    [Fact]
    public void NameBindsToTheGUIsDataModelTwoWayWhereTheUserChangesIt()
    {
        ElementTypes.RegisterGuiElements();
        SceneRoot scene = SceneFixtures.NewScene();
        DataModel data = scene.Context.Data;
        _ = data.Set("score", 7);
        _ = data.Set("volume", 0.5);
        ElementSet elements = new ElementSet();
        MarkupLoader loader = new MarkupLoader(elements);
        loader.SetDataModel(scene.Context.Data);
        Node? tree = loader.LoadFromString(
            "<Panel>\n"
            + "    <Label text=\"Score: {{ score }} of {{max}}\"/>\n"
            + "    <Slider value=\"{{volume}}\"/>\n"
            + "    <Label text=\"{{volume}}\"/>\n"
            + "    <Label text=\"{{unclosed\"/>\n"
            + "</Panel>");

        Assert.NotNull(tree);
        scene.AddChild(tree);
        Label? score = tree.GetChildAt(0) as Label;
        Slider? slider = tree.GetChildAt(1) as Slider;
        Label? volume = tree.GetChildAt(2) as Label;
        Label? literal = tree.GetChildAt(3) as Label;
        Assert.NotNull(score);
        Assert.NotNull(slider);
        Assert.NotNull(volume);
        Assert.NotNull(literal);

        // max unset: empty, and followed.
        Assert.Equal("Score: 7 of ", score.Text);
        Assert.True(Near((float)slider.Value, 0.5f));
        Assert.Equal("0.5", volume.Text);

        // Malformed: as written.
        Assert.Equal("{{unclosed", literal.Text);

        // A label's text does not write back.
        Assert.Equal(1, volume.BindingCount);

        _ = data.Set("max", 10);

        // The user drags it.
        slider.Value = 0.25;

        // The write-back's followers run in the same flush.
        scene.Context.Update(SceneFixtures.Frame);
        Assert.Equal("Score: 7 of 10", score.Text);
        Assert.Equal("0.25", volume.Text);
    }

    [Fact]
    public void WidgetPropertiesReflectedWithCssNamesAreMarkupAttributes()
    {
        Node? tree = MarkupFixtures.Load(
            "<Panel>\n"
            + "    <TextField placeholder=\"Your name\" max-length=\"12\""
            + " tooltip=\"Who are you?\"/>\n"
            + "    <Panel display=\"grid\" grid-template-columns=\"1fr 1fr 1fr\" gap=\"6\"/>\n"
            + "    <ScrollView/>\n"
            + "    <ComboBox items=\"Apple | Banana|Cherry\"/>\n"
            + "    <ListBox items=\"One|Two\"/>\n"
            + "    <Window title=\"Tools\"/>\n"
            + "</Panel>");

        Assert.NotNull(tree);
        Assert.Equal(6, tree.ChildCount);
        TextField? field = tree.GetChildAt(0) as TextField;
        Assert.NotNull(field);
        Assert.Equal("Your name", field.Placeholder);

        // A whole number, converted from the attribute's text.
        Assert.Equal(12, field.MaxLength);
        Assert.Equal("Who are you?", field.TooltipText);

        // Layout attributes are inline CSS.
        Panel? grid = tree.GetChildAt(1) as Panel;
        Assert.NotNull(grid);
        Assert.Equal(Display.Grid, grid.LayoutStyle.Kind);
        Assert.Equal(3, grid.LayoutStyle.Columns.Count);
        Assert.True(Near(grid.LayoutStyle.RowGap, 6.0f));
        Assert.True(((ScrollView)tree.GetChildAt(2)!).IsScrollContainer);

        // Creatable by tag now.
        ComboBox? combo = tree.GetChildAt(3) as ComboBox;
        Assert.NotNull(combo);
        Assert.Equal(3, combo.ItemCount);
        Assert.Equal("Apple|Banana|Cherry", combo.ItemsText);
        Assert.Equal("Two", ((ListBox)tree.GetChildAt(4)!).GetItem(1));
        Assert.Equal("Tools", ((Window)tree.GetChildAt(5)!).Title);
    }

    [Fact]
    public void AScrollersAndAWindowsChildrenAreTheirContent()
    {
        Node? tree = MarkupFixtures.Load(
            "<Panel>\n"
            + "    <ScrollView><Label text=\"scrolled\"/></ScrollView>\n"
            + "    <Window><Label text=\"inside\"/></Window>\n"
            + "</Panel>");

        Assert.NotNull(tree);
        ScrollView? scroll = tree.GetChildAt(0) as ScrollView;
        Window? window = tree.GetChildAt(1) as Window;
        Assert.NotNull(scroll);
        Assert.NotNull(window);
        Assert.Equal(1, scroll.ChildCount);
        Assert.Equal("scrolled", ((Label)scroll.GetChildAt(0)!).Text);
        Assert.Equal(1, window.Content.ChildCount);
    }

    [Fact]
    public void TheTextWidgetsPasswordFilterLengthAndRowsAreAttributesAndRichTextAnElement()
    {
        Node? tree = MarkupFixtures.Load(
            "<Panel>\n"
            + "    <TextField password=\"true\" input-filter=\"digits\" max-length=\"4\"/>\n"
            + "    <TextArea rows=\"6\" read-only=\"true\"/>\n"
            + "    <RichText text=\"[b]bold[/b]\"/>\n"
            + "</Panel>");

        Assert.NotNull(tree);
        TextField? field = tree.GetChildAt(0) as TextField;
        Assert.NotNull(field);
        Assert.True(field.IsPassword);
        Assert.Equal("digits", field.InputFilterName);
        Assert.Equal(4, field.MaxLength);
        TextArea? area = tree.GetChildAt(1) as TextArea;
        Assert.NotNull(area);
        Assert.Equal(6, area.Rows);
        Assert.True(area.IsReadOnly);
        RichText? rich = tree.GetChildAt(2) as RichText;
        Assert.NotNull(rich);
        Assert.True(rich.Rich);
        Assert.True(rich.GetTextLayout().Document.Runs[0].Bold);
    }

    [Fact]
    public void AScrollerMayStickToItsEnd()
    {
        Node? root = MarkupFixtures.Load("<ScrollView stick-to-end=\"true\"/>");
        Assert.NotNull(root);
        Assert.True(root.StickToEnd);
    }

    [Fact]
    public void AnElementOrAnAttributeNothingTakesIsSaidNotDroppedInSilence()
    {
        ElementTypes.RegisterGuiElements();
        ElementSet elements = new ElementSet();
        List<GuiDiagnostic> said = [];
        MarkupLoader loader = new MarkupLoader(elements);
        loader.SetDiagnostics(said);
        Node? page = loader.LoadFromString(
            "<Panel padding=\"4\" border=\"1px solid #fff\" auto-translate=\"off\""
            + " colour=\"red\"><Lable text=\"x\"/></Panel>");

        Assert.NotNull(page);

        // colour, and <Lable>; the style property, the shorthand and the reflected one pass.
        Assert.Equal(2, said.Count);
        Assert.True(MarkupFixtures.Says(said, "colour"));
        Assert.True(MarkupFixtures.Says(said, "Lable"));
    }
}
