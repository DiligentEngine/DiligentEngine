using System;
using System.Collections.Generic;
using Diligent.I18N;
using Xunit;

namespace Diligent.GUI.Tests;

/// A widget that keeps the template markup gives it.
[GuiReflect(true, "test:Templated")]
public partial class TemplateProbe : UIWidget
{
    public string TemplateType { get; set; } = string.Empty;

    public string TemplateMarkup { get; set; } = string.Empty;

    public override bool SetMarkupTemplate(ReadOnlySpan<char> type, ReadOnlySpan<char> markup)
    {
        TemplateType = type.ToString();
        TemplateMarkup = markup.ToString();
        return true;
    }
}

/// The loader's tiers beyond the ported cases: nested tags to a tree (through a widget's child
/// host), a reflected property reached by its CSS name and by its own name, what it drops said with
/// the line it is on, identity and inline style, a binding both ways, a translation following the
/// tables, a template kept as markup and an item's attributes recorded for its row.
///
/// ALL EIGHT CASES OF THE BEEF SUITE. [TranslationTests] holds its TranslationTexts and
/// TranslationBed.
public class MarkupLoaderTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    [Fact]
    public void NestedTagsBecomeATreeInOrderAWidgetsChildHostTakingItsChildren()
    {
        Node? tree = MarkupFixtures.Load(
            "<Panel id=\"top\">\n"
            + "    <Panel id=\"left\"><Label id=\"a\"/><Label id=\"b\"/></Panel>\n"
            + "    <Expander id=\"more\"><Panel id=\"deep\"><Button id=\"c\"/></Panel></Expander>\n"
            + "</Panel>");

        Assert.NotNull(tree);
        Assert.Equal(2, tree.ChildCount);
        Panel? left = tree.GetChildAt(0) as Panel;
        Assert.NotNull(left);
        Assert.Equal("left", left.Id);
        Assert.Equal(2, left.ChildCount);
        Assert.Equal("a", ((Label)left.GetChildAt(0)!).Id);
        Assert.Equal("b", ((Label)left.GetChildAt(1)!).Id);
        Expander? more = tree.GetChildAt(1) as Expander;
        Assert.NotNull(more);

        // Into its content, not beside its header.
        Assert.Equal(1, more.Content.ChildCount);
        Panel? deep = more.Content.GetChildAt(0) as Panel;
        Assert.NotNull(deep);
        Assert.Equal("deep", deep.Id);
        Assert.IsType<Button>(deep.GetChildAt(0));
        Assert.Same(deep, MarkupFixtures.Find(tree, "c")!.Parent);
    }

    [Fact]
    public void AReflectedPropertyIsReachedByItsCssNameAndInABindingByItsOwnNameInAnyCase()
    {
        ElementTypes.RegisterGuiElements();
        SceneRoot scene = SceneFixtures.NewScene();
        _ = scene.Context.Data.Set("n", 7);
        ElementSet elements = new ElementSet();
        MarkupLoader loader = new MarkupLoader(elements);
        loader.SetDataModel(scene.Context.Data);
        Node? tree = loader.LoadFromString(
            "<Panel>\n"
            + "    <TextField max-length=\"5\"/>\n"
            + "    <TextField max-length=\"{{n}}\"/>\n"
            + "    <TextField maxLength=\"{{n}}\"/>\n"
            + "    <TextField MaxLength=\"{{n}}\"/>\n"
            + "</Panel>");

        Assert.NotNull(tree);

        // Its CSS name, as inline CSS.
        Assert.Equal(5, ((TextField)tree.GetChildAt(0)!).MaxLength);

        // Bound by its CSS name.
        Assert.Equal(7, ((TextField)tree.GetChildAt(1)!).MaxLength);

        // By its own name, any case.
        Assert.Equal(7, ((TextField)tree.GetChildAt(2)!).MaxLength);
        Assert.Equal(7, ((TextField)tree.GetChildAt(3)!).MaxLength);
        _ = scene.Context.Data.Set("n", 9);

        // Detached: at once.
        Assert.Equal(9, ((TextField)tree.GetChildAt(2)!).MaxLength);
    }

    [Fact]
    public void AnUnknownTagAndAnUnknownAttributeAreSaidWithTheirLines()
    {
        ElementTypes.RegisterGuiElements();
        ElementSet elements = new ElementSet();
        List<GuiDiagnostic> said = [];
        MarkupLoader loader = new MarkupLoader(elements);
        loader.SetDiagnostics(said);
        Node? tree = loader.LoadFromString(
            "<Panel>\n"
            + "\n"
            + "  <Nope><Label/></Nope>\n"
            + "  <Label\n"
            + "    text=\"a\"\n"
            + "    bogus=\"1\"/>\n"
            + "</Panel>");

        Assert.NotNull(tree);

        // <Nope> and the label in it left out.
        Assert.Equal(1, tree.ChildCount);
        Assert.Equal(2, said.Count);
        bool nope = false;
        bool bogus = false;
        foreach (GuiDiagnostic d in said)
        {
            Assert.Equal(GuiDiagnostic.Severity.Warning, d.Level);
            if (MarkupFixtures.Has(d.Message, "<Nope>"))
            {
                nope = true;
                Assert.Equal(3u, d.Line);
            }
            else if (MarkupFixtures.Has(d.Message, "'bogus'"))
            {
                bogus = true;
                Assert.Equal(6u, d.Line);
                Assert.True(MarkupFixtures.Has(d.Message, "<Label>"));
            }
        }

        Assert.True(nope && bogus);
    }

    [Fact]
    public void IdAndClassSetIdentityStyleAttributesAreKeptAsTheNodesInlineStyle()
    {
        Node? tree = MarkupFixtures.Load(
            "<Label id=\"name\" class=\" one\ttwo\nthree \" opacity=\"0.5\" padding=\"3\""
            + " rich=\"true\"/>");

        Assert.NotNull(tree);
        Label label = (Label)tree;
        Assert.Equal("name", label.Id);
        Assert.True(label.HasClass("one"));
        Assert.True(label.HasClass("two"));
        Assert.True(label.HasClass("three"));
        Assert.False(label.HasClass(""));

        // Applied as it loads.
        Assert.True(Near(label.Alpha, 0.5f));
        Assert.True(Near(label.Padding.Left, 3.0f));

        // Claimed by the label: not inline style.
        Assert.True(label.Rich);

        // opacity and padding; id, class and rich are none.
        Assert.Equal(2, label.InlineStyle.Count);
        Assert.Equal("opacity", label.InlineStyle[0].Name);
        Assert.Equal("0.5", label.InlineStyle[0].Value);
        Assert.Equal("padding", label.InlineStyle[1].Name);
    }

    [Fact]
    public void AnAttributeNoWidgetClaimsFallsThroughToInlineCssAsApplyAttributeDoes()
    {
        Node? tree = MarkupFixtures.Load("<Panel text=\"words\" opacity=\"0.25\"/>");
        Assert.NotNull(tree);
        Panel panel = (Panel)tree;
        Assert.True(Near(panel.Alpha, 0.25f));
        bool text = false;
        foreach (InlineStyleDeclaration d in panel.InlineStyle)
        {
            // A panel has no text: kept as CSS.
            text = text || ((d.Name == "text") && (d.Value == "words"));
        }

        Assert.True(text);

        Label label = new Label();

        // The label's own.
        MarkupLoader.ApplyAttribute(label, "text", "Bo");

        // Inline, for the style pass.
        MarkupLoader.ApplyAttribute(label, "opacity", "0.5");
        Assert.Equal("Bo", label.Text);
        Assert.Single(label.InlineStyle);
        Assert.Equal("opacity", label.InlineStyle[0].Name);
    }

    [Fact]
    public void ABindingToATwoWayPropertyFollowsTheDataAndWritesTheUsersChangeBack()
    {
        ElementTypes.RegisterGuiElements();
        SceneRoot scene = SceneFixtures.NewScene();
        DataModel data = scene.Context.Data;
        _ = data.Set("on", true);
        ElementSet elements = new ElementSet();
        MarkupLoader loader = new MarkupLoader(elements);
        loader.SetDataModel(data);
        Node? tree = loader.LoadFromString("<CheckBox checked=\"{{on}}\" text=\"Sound\"/>");
        Assert.NotNull(tree);
        scene.AddChild(tree);
        CheckBox box = (CheckBox)tree;
        Assert.True(box.Checked);

        // The value, and its write-back.
        Assert.Equal(2, box.BindingCount);

        // As a click does.
        box.Toggle();
        scene.Context.Update(SceneFixtures.Frame);
        Assert.IsType<bool>(data.Get("on"));
        Assert.False((bool)data.Get("on")!);

        // The game sets it.
        _ = data.Set("on", true);
        scene.Context.Update(SceneFixtures.Frame);
        Assert.True(box.Checked);
    }

    [Fact]
    public void ATranslatedAttributeFollowsTheTablesItResolvesThrough()
    {
        TranslationTexts texts = new TranslationTexts();
        TranslationBed bed = new TranslationBed();
        bed.Root.Context.Localization = texts.Loc;
        try
        {
            Node? page = bed.Load("<Label text=\"@menu.play\"/>");
            Assert.NotNull(page);
            bed.Root.AddChild(page);
            bed.Step();
            Label label = (Label)page;
            Assert.Equal("Play", label.Text);
            Assert.Equal("menu.play", label.TranslationKey("Text"));

            StringTable over = new StringTable();
            Assert.True(over.Set("menu.play", "en", "Start"));

            // The last added wins.
            texts.Loc.AddTable(over);
            bed.Step();
            Assert.Equal("Start", label.Text);
            texts.Loc.RemoveTable(over);
            bed.Step();
            Assert.Equal("Play", label.Text);
        }
        finally
        {
            bed.Root.Context.Localization = null;
        }
    }

    [Fact]
    public void ATemplateIsKeptAsMarkupByItsParentAndItemAttributesAreRecordedForTheRow()
    {
        ElementTypes.RegisterGuiElements();
        Assert.True(ElementTypes.Register(TemplateProbe.StaticGuiType));
        try
        {
            Node? probe = MarkupFixtures.Load(
                "<test:Templated><template type=\"row\">"
                + "<Label text=\"{{item.Name}}\"/></template>"
                + "<Label text=\"kept\"/></test:Templated>");

            Assert.NotNull(probe);
            TemplateProbe templated = (TemplateProbe)probe;

            // The template is no child.
            Assert.Equal(1, templated.ChildCount);
            Assert.Equal("kept", ((Label)templated.GetChildAt(0)!).Text);
            Assert.Equal("row", templated.TemplateType);
            Assert.True(MarkupFixtures.Has(templated.TemplateMarkup, "<Label"));
            Assert.True(MarkupFixtures.Has(templated.TemplateMarkup, "{{item.Name}}"));
        }
        finally
        {
            ElementTypes.Unregister(TemplateProbe.StaticGuiType);
        }

        ElementSet elements = new ElementSet();
        MarkupLoader loader = new MarkupLoader(elements);
        List<ItemBinding> bindings = [];
        loader.SetItemBindings(bindings);
        Node? row = loader.LoadFromString(
            "<Panel><Label text=\"{{item.Name}}\"/><Label text=\"#{{ index }}\"/>"
            + "<Label text=\"plain\"/></Panel>");

        Assert.NotNull(row);
        Assert.Equal(2, bindings.Count);
        Assert.Same(row.GetChildAt(0), bindings[0].Target);
        Assert.Equal("text", bindings[0].Attribute);
        Assert.Single(bindings[0].Parts);
        Assert.True(bindings[0].Parts[0].IsName);
        Assert.Equal("item.Name", bindings[0].Parts[0].Text);
        Assert.Equal(2, bindings[1].Parts.Count);
        Assert.False(bindings[1].Parts[0].IsName);
        Assert.Equal("#", bindings[1].Parts[0].Text);
        Assert.True(bindings[1].Parts[1].IsName);

        // Trimmed.
        Assert.Equal("index", bindings[1].Parts[1].Text);

        // Left for the row to fill.
        Assert.Equal(0, ((Label)row.GetChildAt(0)!).Text.Length);
        Assert.Equal("plain", ((Label)row.GetChildAt(2)!).Text);
    }
}
