using System;
using System.Text;
using Diligent.I18N;
using Xunit;

namespace Diligent.GUI.Tests;

/// English and Portuguese texts, with English's plural rule.
internal sealed class TranslationTexts
{
    public TranslationTexts()
    {
        Table = new StringTable();
        Loc = new Localization();
        Assert.True(Table.Set("menu.play", "en", "Play"));
        Assert.True(Table.Set("menu.play", "pt", "Jogar"));
        Assert.True(Table.Set("menu.tip", "en", "Start the game"));
        Assert.True(Table.Set("field.hint", "en", "Your name"));
        Assert.True(Table.Set("greet", "en", "Hello, {0}"));
        Assert.True(Table.SetPluralRule("en", "one: n = 1"));
        Assert.True(Table.SetPlural("lives", "en", PluralCategory.One, "{0} life"));
        Assert.True(Table.SetPlural("lives", "en", PluralCategory.Other, "{0} lives"));
        Loc.AddTable(Table);
    }

    public StringTable Table { get; }

    public Localization Loc { get; }
}

/// A GUI whose markup binds to its data.
internal sealed class TranslationBed
{
    public TranslationBed() => Root = SceneFixtures.NewScene();

    public SceneRoot Root { get; }

    /// `markup` inflated with the GUI's data model; null when it does not load.
    public Node? Load(ReadOnlySpan<char> markup)
    {
        ElementTypes.RegisterGuiElements();
        ElementSet elements = new ElementSet();
        MarkupLoader loader = new MarkupLoader(elements);
        loader.SetDataModel(Root.Context.Data);
        return loader.LoadFromString(markup);
    }

    public void Step() => Root.Context.Update(SceneFixtures.Seconds(1.0 / 60.0));
}

/// Translation: markup's @key resolves through the context's Localization, follows a language
/// change, takes a plural count and arguments from the GUI's data, waits for a node to join a GUI,
/// stops under auto-translate off; :lang() matches a node's language.
///
/// ALL EIGHT CASES OF THE BEEF SUITE.
public class TranslationTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    private static Node? Find(Node node, ReadOnlySpan<char> id) => MarkupFixtures.Find(node, id);

    [Fact]
    public void MarkupsKeyResolvesThroughTheContextsLocalizationAndFollowsALanguageChange()
    {
        TranslationTexts texts = new TranslationTexts();
        TranslationBed bed = new TranslationBed();
        bed.Root.Context.Localization = texts.Loc;
        try
        {
            Node? page = bed.Load(
                "<Panel>\n"
                + "    <Label id=\"title\" text=\"@menu.play\"/>\n"
                + "    <Button id=\"go\" text=\"@menu.play\" tooltip=\"@menu.tip\"/>\n"
                + "    <TextField id=\"name\" placeholder=\"@field.hint\"/>\n"
                + "    <Label id=\"literal\" text=\"@@home\"/>\n"
                + "    <Label id=\"plain\" text=\"Plain words\"/>\n"
                + "</Panel>");

            Assert.NotNull(page);
            bed.Root.AddChild(page);
            bed.Step();
            Assert.Equal("Play", ((Label)Find(page, "title")!).Text);
            Assert.Equal("Play", ((Button)Find(page, "go")!).Text);
            Assert.Equal("Start the game", ((UIWidget)Find(page, "go")!).TooltipText);
            Assert.Equal("Your name", ((TextField)Find(page, "name")!).Placeholder);

            // @@ is a literal @.
            Assert.Equal("@home", ((Label)Find(page, "literal")!).Text);
            Assert.Equal("Plain words", ((Label)Find(page, "plain")!).Text);
            Assert.NotNull(Find(page, "title")!.TranslationKey("Text"));

            texts.Loc.SetLanguage("pt");
            bed.Step();
            Assert.Equal("Jogar", ((Label)Find(page, "title")!).Text);

            // English's, the fallback.
            Assert.Equal("Start the game", ((UIWidget)Find(page, "go")!).TooltipText);

            // None: a key shows as itself.
            bed.Root.Context.Localization = null;
            bed.Step();
            Assert.Equal("menu.play", ((Label)Find(page, "title")!).Text);
        }
        finally
        {
            bed.Root.Context.Localization = null;
        }
    }

    [Fact]
    public void ACountAndArgumentsFromTheGUIsDataPickThePluralFormAndFillIt()
    {
        TranslationTexts texts = new TranslationTexts();
        TranslationBed bed = new TranslationBed();
        bed.Root.Context.Localization = texts.Loc;
        try
        {
            DataModel data = bed.Root.Context.Data;
            _ = data.Set("lives", 1);
            _ = data.Set("player", "Ana");
            Node? page = bed.Load(
                "<Panel>\n"
                + "    <Label id=\"lives\" text=\"@lives\" text-count=\"{{lives}}\"/>\n"
                + "    <Label id=\"greet\" text=\"@greet\" text-args=\"{{player}}\"/>\n"
                + "</Panel>");

            Assert.NotNull(page);
            bed.Root.AddChild(page);
            bed.Step();
            Assert.Equal("1 life", ((Label)Find(page, "lives")!).Text);
            Assert.Equal("Hello, Ana", ((Label)Find(page, "greet")!).Text);
            _ = data.Set("lives", 3);
            _ = data.Set("player", "Rui");
            bed.Step();
            Assert.Equal("3 lives", ((Label)Find(page, "lives")!).Text);
            Assert.Equal("Hello, Rui", ((Label)Find(page, "greet")!).Text);
        }
        finally
        {
            bed.Root.Context.Localization = null;
        }
    }

    [Fact]
    public void ANodeMadeBeforeItJoinsAGUIResolvesWhenItJoinsAutoTranslateOffKeepsKeys()
    {
        TranslationTexts texts = new TranslationTexts();
        TranslationBed bed = new TranslationBed();
        bed.Root.Context.Localization = texts.Loc;
        try
        {
            Node? page = bed.Load(
                "<Panel>\n"
                + "    <Label id=\"title\" text=\"@menu.play\"/>\n"
                + "    <Panel id=\"raw\" auto-translate=\"off\">\n"
                + "        <Label id=\"inside\" text=\"@menu.play\"/>\n"
                + "    </Panel>\n"
                + "</Panel>");

            Assert.NotNull(page);

            // In no GUI yet.
            Assert.Equal("menu.play", ((Label)Find(page, "title")!).Text);
            bed.Root.AddChild(page);
            bed.Step();
            Assert.Equal("Play", ((Label)Find(page, "title")!).Text);

            // auto-translate is set by the style pass (an inline style); set it here as that pass
            // would.
            Find(page, "raw")!.SetAutoTranslate(Node.AutoTranslate.Off);
            bed.Step();
            Assert.Equal("menu.play", ((Label)Find(page, "inside")!).Text);
            Find(page, "raw")!.SetAutoTranslate(Node.AutoTranslate.Inherit);
            bed.Step();
            Assert.Equal("Play", ((Label)Find(page, "inside")!).Text);
        }
        finally
        {
            bed.Root.Context.Localization = null;
        }
    }

    [Fact]
    public void APropertyNotMarkedTranslatableTakesAtLiterally()
    {
        TranslationBed bed = new TranslationBed();
        Node? page = bed.Load("<Panel id=\"@not-a-key\"/>");
        Assert.NotNull(page);
        Assert.Equal("@not-a-key", ((UIWidget)page).Id);
    }

    [Fact]
    public void LangMatchesANodesLanguageItsOwnOrTheGUIsAndALanguageChangeRestyles()
    {
        TranslationTexts texts = new TranslationTexts();
        TranslationBed bed = new TranslationBed();
        bed.Root.Context.Localization = texts.Loc;
        try
        {
            Panel page = new Panel();
            bed.Root.AddChild(page);
            Panel arabic = new Panel
            {
                Lang = "ar-EG",
            };

            page.AddChild(arabic);
            Panel inside = new Panel();
            arabic.AddChild(inside);
            StyleManager styles = new StyleManager();
            WidgetFixtures.UseSheet(
                styles,
                "panel { opacity: 1; } panel:lang(pt) { opacity: 0.5; }"
                + " panel:lang(ar) { opacity: 0.25; }");

            styles.ApplyTree(bed.Root);

            // English.
            Assert.True(Near(page.Alpha, 1.0f));
            Assert.True(Near(arabic.Alpha, 0.25f));

            // Inherited.
            Assert.True(Near(inside.Alpha, 0.25f));
            StringBuilder language = new StringBuilder();
            inside.Language(language);
            Assert.Equal("ar-EG", language.ToString());
            texts.Loc.SetLanguage("pt-BR");
            styles.ApplyTree(bed.Root);

            // pt-BR under :lang(pt).
            Assert.True(Near(page.Alpha, 0.5f));
            Assert.True(Near(arabic.Alpha, 0.25f));
        }
        finally
        {
            bed.Root.Context.Localization = null;
        }
    }

    [Fact]
    public void AnAttributeEndingInCountOrArgsIsTheWidgetsOwnUnlessItsPropertyIsAKey()
    {
        TranslationBed bed = new TranslationBed();
        Node? page = bed.Load(
            "<Panel id=\"box\" animation-iteration-count=\"3\" tooltip-args=\"kept\"/>");

        Assert.NotNull(page);
        UINode node = (UINode)page;
        bool count = false;
        bool args = false;
        foreach (InlineStyleDeclaration d in node.InlineStyle)
        {
            count = count || (d.Name == "animation-iteration-count");
            args = args || (d.Name == "tooltip-args");
        }

        // Not taken for a translation's count.
        Assert.True(count);

        // tooltip is no @key here.
        Assert.True(args);
    }

    [Fact]
    public void APropertyMarkupNamesByItsCssNameTakesKeyAndBindingByThatName()
    {
        TranslationTexts texts = new TranslationTexts();
        TranslationBed bed = new TranslationBed();
        bed.Root.Context.Localization = texts.Loc;
        try
        {
            _ = bed.Root.Context.Data.Set("who", "Ana");
            Node? page = bed.Load(
                "<Panel>\n"
                + "    <Button id=\"go\" aria-label=\"@menu.play\"/>\n"
                + "    <Button id=\"named\" aria-label=\"{{who}}\"/>\n"
                + "</Panel>");

            Assert.NotNull(page);
            bed.Root.AddChild(page);
            bed.Step();
            Assert.Equal("Play", ((UIWidget)Find(page, "go")!).AccessLabel);
            Assert.Equal("Ana", ((UIWidget)Find(page, "named")!).AccessLabel);

            // Recorded by its own name.
            Assert.NotNull(Find(page, "go")!.TranslationKey("AccessLabel"));
        }
        finally
        {
            bed.Root.Context.Localization = null;
        }
    }

    [Fact]
    public void BindingAPropertyAgainReplacesItsBindingATranslationsIncluded()
    {
        TranslationTexts texts = new TranslationTexts();
        TranslationBed bed = new TranslationBed();
        bed.Root.Context.Localization = texts.Loc;
        try
        {
            DataModel data = bed.Root.Context.Data;
            _ = data.Set("a", "first");
            _ = data.Set("b", "second");
            Label label = new Label();
            bed.Root.AddChild(label);
            Assert.True(label.BindTranslation("text", "menu.play", bed.Root.Context.Data));
            int bindings = label.BindingCount;
            Assert.True(label.BindData("text", bed.Root.Context.Data, "a"));
            Assert.True(label.BindData("text", bed.Root.Context.Data, "b"));
            bed.Step();
            Assert.Equal("second", label.Text);

            // No longer translated.
            Assert.Null(label.TranslationKey("Text"));
            _ = data.Set("a", "changed");
            texts.Loc.SetLanguage("pt");
            bed.Step();

            // Neither the old data binding nor the translation runs.
            Assert.Equal("second", label.Text);

            // The data binding, and its write-back at most.
            Assert.True(label.BindingCount <= bindings + 1);
        }
        finally
        {
            bed.Root.Context.Localization = null;
        }
    }
}
