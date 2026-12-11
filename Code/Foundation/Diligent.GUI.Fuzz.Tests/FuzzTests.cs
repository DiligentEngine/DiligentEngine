using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.I18N;
using Diligent.VFS;
using Diligent.Xml;
using Diligent.Xml.Serialization;
using Xunit;

namespace Diligent.GUI.FuzzTests;

/// The fuzz targets as tests: each target takes every seed, then a seeded run of mutations of each,
/// and must neither crash nor hang. A crash a long fuzzer run finds goes in as a seed
/// (Data/Tests/GUI/Fuzz/&lt;kind&gt;/), so every run takes it from then on. The count of mutations
/// per seed is GUI_FUZZ_RUNS (default 40), so a long local run is one variable away.
public class FuzzTests
{
    /// Bindings in the syntax the keymap reads: a seed written "Ctrl+S" binds nothing, so its
    /// mutations would never reach a binding.
    private const string BindingSeed =
        "ctrl-s|file.save|\nctrl-k ctrl-c|edit.comment|editing && !readonly\n"
        + "pad-south|ui.activate|menu";

    [Fact]
    public void TheCssParserAndCascadeTakeAnySheet()
    {
        List<string> seeds = [];
        FuzzTargets.SandboxSeeds(".css", seeds);
        FuzzTargets.FoundSeeds("css", seeds);
        seeds.Add(string.Empty);
        seeds.Add(
            "@media (min-width: 10px) { button { color: red } } "
            + "@keyframes k { 0% { opacity: 0 } }");
        seeds.Add("a { b: c; } } } { { ; ;; : : var(--x, var(--y, var(--z)))");
        Run(seeds, FuzzTargets.CssTokens, FuzzTargets.FuzzCss);
    }

    [Fact]
    public void TheMarkupLoaderTakesAnyMarkup()
    {
        List<string> seeds = [];
        FuzzTargets.SandboxSeeds(".xml", seeds);
        FuzzTargets.FoundSeeds("markup", seeds);
        seeds.Add(string.Empty);
        seeds.Add(
            "<Panel><Panel><Panel><Button text=\"{{a.b}}\" style=\"color: red\"/>"
            + "</Panel></Panel></Panel>");
        seeds.Add("<unknown attr=\"\"><Label text=\"&#x110000;\"/></unknown>");
        Run(seeds, FuzzTargets.MarkupTokens, FuzzTargets.FuzzMarkup);
    }

    [Fact]
    public void TheKeymapTakesAnyBindings()
    {
        List<string> seeds = [];
        FuzzTargets.FoundSeeds("keymap", seeds);
        seeds.Add(
            "Ctrl+S|file.save|\nCtrl+K Ctrl+C|edit.comment|editing && !readonly\n"
            + "Pad.South|ui.activate|menu");
        seeds.Add("|||\n+\nCtrl+\n(((((\n");
        seeds.Add(BindingSeed);
        Run(seeds, FuzzTargets.KeymapTokens, text => _ = FuzzTargets.FuzzKeymap(text));
    }

    [Fact]
    public void TheStringTableReaderTakesAnyXml()
    {
        List<string> seeds = [];
        string? sandbox = FuzzTargets.ReadText(SandboxStringsPath());
        Assert.NotNull(sandbox);
        Assert.NotEmpty(sandbox!);
        seeds.Add(FuzzTargets.Restamp(sandbox!));

        // cells-not-one-a-locale: an entry short of the locales' cells.
        List<string> found = [];
        FuzzTargets.FoundSeeds("strings", found);
        foreach (string seed in found)
        {
            seeds.Add(FuzzTargets.Restamp(seed));
        }

        seeds.Add("<?xml version=\"1.0\"?><a><b/></a>");
        Run(seeds, FuzzTargets.XmlTokens, FuzzTargets.FuzzStringTable);
    }

    [Fact]
    public void APageTakesAnyStreamOfInput()
    {
        // Each sandbox page with its own sheet (both in name order, so a page meets its own),
        // under random input streams.
        List<string> pages = [];
        List<string> sheets = [];
        FuzzTargets.SandboxSeeds(".xml", pages);
        FuzzTargets.SandboxSeeds(".css", sheets);
        Assert.NotEmpty(pages);
        int runs = System.Math.Max(1, Runs() / 8);
        StringBuilder stream = new StringBuilder();
        for (int p = 0; p < pages.Count; p++)
        {
            string sheet = (sheets.Count == 0) ? string.Empty : sheets[p % sheets.Count];
            for (int r = 0; r < runs; r++)
            {
                FuzzRandom random = new FuzzRandom(
                    0x1a7e0000UL + ((ulong)p * 7919UL) + (ulong)r);
                _ = stream.Clear();
                for (uint n = 0; n < 2000; n++)
                {
                    _ = stream.Append((char)random.Below(256));
                }

                FuzzTargets.FuzzInput(pages[p], sheet, stream.ToString());
            }
        }
    }

    // === What the runs rest on ===

    /// A mutation is found again from its seed: the same seed makes the same numbers and the same
    /// mutation; a zero seed does not stick at zero (xorshift would).
    [Fact]
    public void AMutationIsFoundAgainFromItsSeed()
    {
        // xorshift64* exactly, so a seed always names the same mutation.
        FuzzRandom known = new FuzzRandom(0x5eed0000);
        Assert.Equal(0xa590073e3c770093UL, known.Next());
        Assert.Equal(0x81d6b2d7da67749cUL, known.Next());
        Assert.Equal(0x39985f217b70e9c0UL, known.Next());
        FuzzRandom zero = new FuzzRandom(0);
        FuzzRandom fallback = new FuzzRandom(0x9e3779b97f4a7c15UL);
        Assert.Equal(fallback.Next(), zero.Next());
        Assert.NotEqual(0UL, zero.Next());
        Assert.Equal(0u, zero.Below(0));
        for (int i = 0; i < 100; i++)
        {
            float unit = zero.Unit();
            Assert.True((unit >= 0.0f) && (unit < 1.0f));
            Assert.True(zero.Below(7) < 7);
        }

        ReadOnlySpan<string> tokens = FuzzTargets.MarkupTokens;
        bool differs = false;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            StringBuilder first = new StringBuilder("<Panel><Button text=\"a\"/></Panel>");
            StringBuilder second = new StringBuilder(first.ToString());
            FuzzRandom a = new FuzzRandom(seed);
            FuzzRandom b = new FuzzRandom(seed);
            FuzzTargets.Mutate(first, ref a, tokens);
            FuzzTargets.Mutate(second, ref b, tokens);
            Assert.Equal(second.ToString(), first.ToString());
            Assert.Equal(b.State, a.State);
            if (!string.Equals(
                first.ToString(),
                "<Panel><Button text=\"a\"/></Panel>",
                StringComparison.Ordinal))
            {
                differs = true;
            }
        }

        // The mutator changes what it is given.
        Assert.True(differs);
    }

    /// The CSS target's tree loads, one of each kind of element: a tree that did not would leave
    /// the sheet styling an empty root (as lower case tags would).
    [Fact]
    public void TheCssTargetsTreeHasOneOfEachKindOfElement()
    {
        ElementTypes.RegisterGuiElements();
        ElementSet elements = ElementSet.All();
        MarkupLoader loader = new MarkupLoader(elements);
        Node? tree = loader.LoadFromString(FuzzTargets.CssTree);
        Assert.NotNull(tree);
        Assert.IsType<Panel>(tree);
        Assert.Equal(7, tree!.ChildCount);
        Assert.IsType<Button>(tree.GetChildAt(0));
        Assert.IsType<Label>(tree.GetChildAt(1));
        Assert.IsType<TextField>(tree.GetChildAt(2));
        Assert.IsType<Slider>(tree.GetChildAt(3));
        Assert.IsType<CheckBox>(tree.GetChildAt(4));
        Assert.IsType<ListBox>(tree.GetChildAt(5));
        Assert.IsType<ScrollView>(tree.GetChildAt(6));
    }

    /// The seeds reach past the parsers: the keymap seed binds each of its lines, the sandbox's
    /// string table reads whole (its texts in both languages), and the fuzzer's find reads as a
    /// failed payload that still answers.
    [Fact]
    public void TheSeedsReachPastTheParsers()
    {
        Assert.Equal(3, FuzzTargets.FuzzKeymap(BindingSeed));

        string? sandbox = FuzzTargets.ReadText(SandboxStringsPath());
        Assert.NotNull(sandbox);
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse(FuzzTargets.Restamp(sandbox!)));
        XmlSerializer reader = new XmlSerializer(document);
        StringTable table = new StringTable();
        table.Serialize(reader);
        Assert.True(reader.IsPayloadOk);
        Localization localization = new Localization();
        localization.AddTable(table);
        Assert.Equal("Language: English", localization.Text("lang.changed"));
        localization.SetLanguage("ar");
        Assert.Equal("موافق", localization.Text("gui.ok"));

        List<string> found = [];
        FuzzTargets.FoundSeeds("strings", found);
        Assert.Single(found);
        foreach (string seed in found)
        {
            XmlDocument broken = new XmlDocument();
            Assert.Equal(XmlResult.Ok, broken.Parse(FuzzTargets.Restamp(seed)));
            XmlSerializer brokenReader = new XmlSerializer(broken);
            StringTable brokenTable = new StringTable();
            brokenTable.Serialize(brokenReader);

            // gui.ok's cells are one, the locales two.
            Assert.False(brokenReader.IsPayloadOk);
            Localization brokenText = new Localization();
            brokenText.AddTable(brokenTable);
            brokenText.SetLanguage("ar");
            _ = brokenText.Text("gui.ok");
        }
    }

    /// Every target takes the others' input: each target's own seeds (its CSS, markup, bindings
    /// and XML) through every target, the input target putting them on a sandbox page as a stream.
    [Fact]
    public void EveryTargetTakesTheOthersInput()
    {
        List<string> pages = [];
        List<string> sheets = [];
        FuzzTargets.SandboxSeeds(".xml", pages);
        FuzzTargets.SandboxSeeds(".css", sheets);
        Assert.NotEmpty(pages);
        string[] inputs =
        [
            string.Empty,
            "@media (min-width: 10px) { button { color: red } } "
                + "@keyframes k { 0% { opacity: 0 } }",
            "<Panel><Panel><Panel><Button text=\"{{a.b}}\" style=\"color: red\"/>"
                + "</Panel></Panel></Panel>",
            "<unknown attr=\"\"><Label text=\"&#x110000;\"/></unknown>",
            BindingSeed,
            "|||\n+\nCtrl+\n(((((\n",
            "<?xml version=\"1.0\"?><a><b/></a>",
            FuzzTargets.CssTree,
        ];

        foreach (string input in inputs)
        {
            for (int t = 0; t <= (int)FuzzTargets.Target.Input; t++)
            {
                FuzzTargets.FuzzOne((FuzzTargets.Target)t, input, pages, sheets);
            }
        }
    }

    /// Every sandbox page loads as a tree, so the markup and input runs reach the styles, the
    /// layout and the input past the loader rather than an empty root.
    [Fact]
    public void EverySandboxPageLoadsAsATree()
    {
        List<string> pages = [];
        FuzzTargets.SandboxSeeds(".xml", pages);
        Assert.True(pages.Count >= 20);
        int loaded = 0;
        foreach (string page in pages)
        {
            if (FuzzTargets.Loads(page))
            {
                loaded++;
            }
        }

        Assert.Equal(pages.Count, loaded);
    }

    private static int Runs()
    {
        string? value = Environment.GetEnvironmentVariable("GUI_FUZZ_RUNS");
        if (value != null)
        {
            // A value that is no number: at least one run, as strtol reads it.
            return int.TryParse(value, CultureInfo.InvariantCulture, out int runs)
                ? System.Math.Max(1, runs)
                : 1;
        }

        return 40;
    }

    private static string SandboxStringsPath() => DataRoot.DataPath(
        DataRoot.FindDataRoot(), "Samples/UI/sandbox/i18n/sandbox.strings.xml");

    // Every seed, then Runs() mutations of each, through `target`; the seed of a mutation is its
    // index, so a failure names what to replay.
    private static void Run(List<string> seeds, ReadOnlySpan<string> tokens,
        Action<string> target)
    {
        Assert.NotEmpty(seeds);
        foreach (string seed in seeds)
        {
            target(seed);
        }

        int runs = Runs();
        for (int s = 0; s < seeds.Count; s++)
        {
            for (int r = 0; r < runs; r++)
            {
                FuzzRandom random = new FuzzRandom(
                    0x5eed0000UL + ((ulong)s * 100003UL) + (ulong)r);
                StringBuilder text = new StringBuilder(seeds[s]);
                FuzzTargets.Mutate(text, ref random, tokens);
                target(text.ToString());
            }
        }
    }
}
