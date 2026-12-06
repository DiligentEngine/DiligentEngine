using Xunit;

namespace Diligent.I18N.Tests;

/// The resolver: the fallback chain, the last table winning, misses, plural forms by the language
/// the text came from, positional formatting, direction, pseudolocalization and change callbacks.
public class LocalizationTests
{
    /// Each hop of the chain: the language, its parent, the fallback, the key.
    [Fact]
    public void EachHopOfTheChain()
    {
        StringTable t = new StringTable();
        Base(t);
        Localization loc = new Localization();
        loc.AddTable(t);
        loc.SetLanguage("pt-BR");
        Assert.Equal("Opções", loc.Text("menu.options")); // the language itself
        Assert.Equal("Jogar", loc.Text("menu.play")); // its parent
        Assert.Equal("Quit", loc.Text("menu.quit")); // the fallback
        Assert.Equal("menu.none", loc.Text("menu.none")); // a miss: the key itself
        Assert.True(loc.Has("menu.quit"));
        Assert.False(loc.Has("menu.none"));
        loc.SetFallbackLanguage("en-GB"); // the fallback's parent
        Assert.Equal("Quit", loc.Text("menu.quit"));
    }

    /// A miss is kept once, with the language it was asked in.
    [Fact]
    public void AMissIsKeptOnce()
    {
        StringTable t = new StringTable();
        Base(t);
        Localization loc = new Localization();
        loc.AddTable(t);
        loc.SetLanguage("pt");
        loc.Text("menu.none");
        loc.Text("menu.none");
        loc.Text("menu.other");
        Assert.Equal(2, loc.MissingKeys.Count);
        Assert.Equal("menu.none", loc.MissingKeys[0].Key);
        Assert.Equal("pt", loc.MissingKeys[0].Language);
        loc.ClearMissingKeys();
        Assert.Empty(loc.MissingKeys);
    }

    /// The last table wins, and removing it uncovers the one below.
    [Fact]
    public void TheLastTableWins()
    {
        StringTable baseTable = new StringTable();
        Base(baseTable);
        StringTable patch = new StringTable();
        Assert.True(patch.Set("menu.play", "en", "Start"));
        Localization loc = new Localization();
        loc.AddTable(baseTable);
        loc.AddTable(patch);
        Assert.Equal("Start", loc.Text("menu.play"));
        loc.RemoveTable(patch);
        Assert.Equal("Play", loc.Text("menu.play"));
    }

    /// A plural form by the rule of the language whose text was found.
    [Fact]
    public void APluralFormByTheRuleOfTheLanguageItCameFrom()
    {
        StringTable t = new StringTable();
        Base(t);
        Localization loc = new Localization();
        loc.AddTable(t);
        Assert.Equal("{0} file", loc.Plural("files.count", 1));
        Assert.Equal("{0} files", loc.Plural("files.count", 2));

        // Portuguese has no text for it: English's text, by English's rule.
        loc.SetLanguage("pt");
        Assert.Equal("{0} file", loc.Plural("files.count", 1));

        // A locale with no rule counts all as other.
        Assert.True(t.SetPlural("files.count", "pt", PluralCategory.One, "{0} arquivo"));
        Assert.True(t.SetPlural("files.count", "pt", PluralCategory.Other, "{0} arquivos"));
        Assert.Equal(PluralCategory.Other, loc.PluralCategoryOf("pt", 1));
        Assert.Equal("{0} arquivos", loc.Plural("files.count", 1));

        // Another table gives Portuguese its rule; the last such wins.
        StringTable rules = new StringTable();
        Assert.True(rules.AddLocale("pt"));
        Assert.True(rules.SetPluralRule("pt", "one: n = 1"));
        loc.AddTable(rules);
        Assert.Equal("{0} arquivo", loc.Plural("files.count", 1));
        Assert.Equal("{0} arquivos", loc.Text("files.count")); // Text is the other form
        Assert.Equal("Jogar", loc.Plural("menu.play", 3)); // a plain key: its text
    }

    /// Positional formatting, reordered, escaped, and a missing argument shown.
    [Fact]
    public void PositionalFormatting()
    {
        StringTable t = new StringTable();
        Assert.True(t.Set("greet", "en", "{1}, {0}!"));
        Assert.True(t.Set("brace", "en", "{{{0}}} and {3}"));
        Assert.True(t.SetPluralRule("en", "one: n = 1"));
        Assert.True(t.SetPlural("lives", "en", PluralCategory.One, "{0} life left"));
        Assert.True(t.SetPlural("lives", "en", PluralCategory.Other, "{0} lives left"));
        Localization loc = new Localization();
        loc.AddTable(t);

        Assert.Equal("Hello, Ana!", loc.Format("greet", "Ana", "Hello"));
        Assert.Equal("{7} and {3}", loc.Format("brace", 7));
        Assert.Equal("3 lives left", loc.FormatPlural("lives", 3, 3L));
        Assert.Equal("none.true", loc.Format("none.{0}", true, 1.5, "x"));

        // Both languages spell a bool capitalised; the text says it as the translations do.
        Assert.Equal("false, 1.5!", loc.Format("greet", 1.5f, false));
    }

    /// The direction the tables say, through parents; left to right when none says.
    [Fact]
    public void TheDirectionTheTablesSay()
    {
        StringTable t = new StringTable();
        Assert.True(t.AddLocale("ar"));
        t.SetDirection("ar", TextDirection.RightToLeft);
        Localization loc = new Localization();
        loc.AddTable(t);
        Assert.False(loc.IsRightToLeft());
        loc.SetLanguage("ar-EG");
        Assert.True(loc.IsRightToLeft());
        Assert.False(loc.IsRightToLeft("fr"));

        StringTable over = new StringTable();
        Assert.True(over.AddLocale("ar"));
        over.SetDirection("ar", TextDirection.LeftToRight); // the last table wins
        loc.AddTable(over);
        Assert.False(loc.IsRightToLeft());
    }

    /// Pseudolocalization transforms text, leaving placeholders and named markup.
    [Fact]
    public void PseudolocalizationTransformsText()
    {
        StringTable t = new StringTable();
        Assert.True(t.Set("msg", "en", "Hi {0} [b]x[/b]"));
        Localization loc = new Localization();
        loc.AddTable(t);

        PseudoOptions pseudo = new PseudoOptions
        {
            Enabled = true,
            Lengthen = 0.0f,
        };

        pseudo.Untouched.Add(new UntouchedSpan("[", "]"));
        loc.SetPseudolocalization(pseudo);

        // x has no look-alike in Latin-1 or Latin Extended-A, so it stays.
        Assert.Equal("[Ĥî {0} [b]x[/b]]", loc.Text("msg"));

        pseudo.Lengthen = 0.5f;
        pseudo.Brackets = false;
        pseudo.Untouched.Clear();
        pseudo.ShowKeys = true;
        loc.SetPseudolocalization(pseudo);
        Assert.True(t.Set("two", "en", "ab"));
        Assert.Equal("two: áb~", loc.Text("two")); // half again as long
        Assert.Equal("gone: ĝöñé~~", loc.Text("gone")); // a miss transformed too

        // A mirrored direction: wrapped in a right to left embedding (U+202B) and its pop
        // (U+202C). One char each in UTF-16, where the Beef checked the three UTF-8 bytes.
        pseudo.ShowKeys = false;
        pseudo.Lengthen = 0.0f;
        pseudo.RightToLeft = true;
        loc.SetPseudolocalization(pseudo);
        string mirrored = loc.Text("two");
        Assert.Equal("‫áb‬", mirrored);
        Assert.Equal('‫', mirrored[0]);
        Assert.Equal('‬', mirrored[^1]);
    }

    /// Changes call back; a removed token does not.
    [Fact]
    public void ChangesCallBack()
    {
        StringTable t = new StringTable();
        Localization loc = new Localization();
        int calls = 0;
        uint token = loc.OnChanged(() => calls++);
        loc.SetLanguage("de");
        loc.AddTable(t);
        loc.RemoveTable(t);
        loc.SetPseudolocalization(new PseudoOptions());
        Assert.Equal(4, calls);
        loc.RemoveOnChanged(token);
        loc.SetLanguage("fr");
        Assert.Equal(4, calls);
    }

    /// English (the fallback) and Portuguese, with a Brazilian override for one key.
    private static void Base(StringTable t)
    {
        Assert.True(t.AddLocale("en"));
        Assert.True(t.AddLocale("pt"));
        Assert.True(t.SetPluralRule("en", "one: n = 1"));
        Assert.True(t.Set("menu.play", "en", "Play"));
        Assert.True(t.Set("menu.play", "pt", "Jogar"));
        Assert.True(t.Set("menu.quit", "en", "Quit"));
        Assert.True(t.Set("menu.options", "pt-BR", "Opções"));
        Assert.True(t.Set("menu.options", "en", "Options"));
        Assert.True(t.SetPlural("files.count", "en", PluralCategory.One, "{0} file"));
        Assert.True(t.SetPlural("files.count", "en", PluralCategory.Other, "{0} files"));
    }
}
