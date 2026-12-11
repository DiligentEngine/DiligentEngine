using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.GUI.Testing;
using Diligent.I18N;
using Diligent.VFS;
using Diligent.VG;
using Diligent.Xml;
using Diligent.Xml.Serialization;
using CoreIO = Diligent.Core.IO;

namespace Diligent.GUI.FuzzTests;

// WHERE THE BEEF FUZZED BYTES, THIS FUZZES CODE UNITS. The Beef's text was a String of `char8`,
// so the mutator flipped bits in UTF-8 bytes and its token lists carried broken sequences
// ("\xF0\x9F", a lead byte with no tail; "\xC3", a stray one). A C# string is UTF-16, which this
// port decided for text everywhere, so the mutator works on code units and the broken sequences
// are LONE SURROGATES, which is what a broken sequence is in UTF-16: "\ud83d" is an emoji's lead
// with no tail, "\udc00" a stray tail. What the targets are asked to survive is unchanged: text no
// one would write, in the encoding the engine really reads.

/// A deterministic source of numbers (xorshift64*), so a failing mutation is found again from its
/// seed. Named for the fuzzer: Diligent.Core has a Random (PCG32) of its own.
public struct FuzzRandom
{
    public ulong State;

    public FuzzRandom(ulong seed) =>
        State = (seed != 0) ? seed : 0x9e3779b97f4a7c15UL;

    public ulong Next()
    {
        State ^= State >> 12;
        State ^= State << 25;
        State ^= State >> 27;
        return unchecked(State * 0x2545f4914f6cdd1dUL);
    }

    public uint Below(uint bound) => (bound == 0) ? 0 : (uint)(Next() % bound);

    public float Unit() => (float)(Next() >> 40) / (1u << 24);
}

/// The fuzz targets and what feeds them: seeds from the sandbox's own pages and string table, and
/// a deterministic mutator. A target takes any text and must neither crash nor hang; what it
/// builds is thrown away.
public static class FuzzTargets
{
    /// The tree the CSS target styles: one of each kind of element.
    public const string CssTree =
        "<Panel><Button text=\"b\"/><Label class=\"note\" text=\"l\"/><TextField/><Slider/>"
        + "<CheckBox/><ListBox/><ScrollView><Label text=\"in\"/></ScrollView></Panel>";

    private static readonly string[] CssTokenList =
    [
        "{", "}", ";", ":", "(", ")", ",", "\"", "'", "/*", "*/", "@media ", "@keyframes x ",
        "@import ", "var(--a)", "var(--a, var(--b))", "calc(1px + 50%)", "::thumb", ":hover",
        ":not(", ">", "+", "~", "*", "#id", ".cls", "[attr=v]", "!important", "url(",
        "rgba(1,2,3", "#ff00ff", "1e999", "-0.5px", "100%", "transition: all 1s;",
        "animation: x 1s infinite;", "--a: ", "\\", "\n", "\t", "\ud83d", "\udc00",
    ];

    private static readonly string[] MarkupTokenList =
    [
        "<", ">", "</", "/>", "=\"", "\"", "'", "&amp;", "&#x1F600;", "&bogus;", "<!--", "-->",
        "<![CDATA[", "]]>", "<?xml ?>", "<Button", "<Panel>", "</Panel>", "<Label text=\"",
        "<ScrollView>", "</ScrollView>", "<TextField", "<button", "style=\"", "class=\"", "id=\"",
        "{{name}}", "{{", "}}", "data-x=\"", "-count=\"", "-args=\"", "﻿", "\0", "‮",
    ];

    private static readonly string[] KeymapTokenList =
    [
        "Ctrl+", "Shift+", "Alt+", "Super+", "+", " ", "K", "F12", "Escape", "Pad.South", "Pad.",
        "&&", "||", "!", "(", ")", "editing", "menu && !popup", "é", "Ctrl+K Ctrl+", "++",
        "  ", "ctrl-", "shift-", "alt-", "super-", "-", "pad-", "pad-south", "f12", "escape",
        "ctrl-k ctrl-",
    ];

    private static readonly string[] XmlTokenList =
    [
        "<", ">", "</", "/>", "=\"", "\"", "<Entry", "<Locale", "</Locales>", "&lt;", "&#0;",
        "&#xFFFFFF;", "<?xml version=\"1.0\"?>", "<!DOCTYPE x>", "type=\"", "{0}",
        "{1, plural, one {a} other {b}}", "\udc00",
    ];

    // Every registered element type; what each target's loader makes from.
    private static readonly ElementSet Elements = ElementSet.All();

    /// Which target a run of text goes to.
    public enum Target
    {
        Css,
        Markup,
        Keymap,
        StringTable,
        Input,
    }

    public static ReadOnlySpan<string> CssTokens => CssTokenList;

    public static ReadOnlySpan<string> MarkupTokens => MarkupTokenList;

    public static ReadOnlySpan<string> KeymapTokens => KeymapTokenList;

    public static ReadOnlySpan<string> XmlTokens => XmlTokenList;

    /// Mutates `text` a few times: a code unit flipped, a span cut or doubled, a piece of syntax
    /// or a stray unit put in, the end cut off. `tokens` is the target's syntax.
    public static void Mutate(StringBuilder text, ref FuzzRandom random,
        ReadOnlySpan<string> tokens)
    {
        ArgumentNullException.ThrowIfNull(text);

        uint edits = 1 + random.Below(6);
        for (uint e = 0; e < edits; e++)
        {
            int size = text.Length;
            int at = (size == 0) ? 0 : (int)random.Below((uint)size);
            switch (random.Below(7))
            {
                case 0:

                    // Flip a bit of a code unit.
                    if (size > 0)
                    {
                        text[at] = (char)(text[at] ^ (1 << (int)random.Below(8)));
                    }

                    break;
                case 1:

                    // Cut a span.
                    if (size > 0)
                    {
                        _ = text.Remove(
                            at,
                            1 + (int)random.Below((uint)System.Math.Min(size - at, 64)));
                    }

                    break;
                case 2:

                    // Double a span.
                    if (size > 0)
                    {
                        int length = 1
                            + (int)random.Below((uint)System.Math.Min(size - at, 64));
                        _ = text.Insert(at, text.ToString(at, length));
                    }

                    break;
                case 3:

                    // A piece of syntax.
                    _ = text.Insert(at, tokens[(int)random.Below((uint)tokens.Length)]);
                    break;
                case 4:

                    // A code unit of anything, a lone surrogate among them.
                    _ = text.Insert(at, (char)random.Below(256));
                    break;
                case 5:

                    // The end cut off.
                    _ = text.Remove(at, size - at);
                    break;
                default:

                    // A run nested deep.
                    int count = 1 + (int)random.Below(200);
                    char c = tokens[(int)random.Below((uint)tokens.Length)][0];
                    _ = text.Insert(at, new string(c, count));
                    break;
            }
        }
    }

    /// The file's text; null when it does not read. The Beef appended its bytes to a String; here
    /// the file is read as the text it is.
    public static string? ReadText(string path)
    {
        List<byte> bytes = [];
        if (CoreIO.FileSystem.ReadFile(path, bytes).IsError)
        {
            return null;
        }

        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    /// A string table seed as this build reads it: the Beef engine wrote the sandbox's table and
    /// the fuzzer's find, so their version envelope carries the hash of
    /// `Sedulous.I18N.StringTable` and this build refuses them before the table is read at all.
    /// The stored id is RE-STAMPED with this build's, which is what the content migration will do
    /// to the files themselves; PluginManifest's suite does the same for the engine's own
    /// packages. Nothing registers a rename: open question 5 decided a clean break, and a seed
    /// that stopped at the envelope would never reach the reader this target is for.
    public static string Restamp(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return text.Replace(
            Core.Serialization.TypeId.Of("Sedulous.I18N.StringTable")
                .ToString(CultureInfo.InvariantCulture),
            StringTable.TypeId.ToString(CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    /// The sandbox's pages with this extension (`.css`, `.xml`), its main sheet among them: real
    /// input, every feature the GUI has written down once.
    public static void SandboxSeeds(string extension, List<string> outSeeds)
    {
        ArgumentNullException.ThrowIfNull(outSeeds);

        string root = DataRoot.FindDataRoot();
        string @base = DataRoot.DataPath(root, "Samples/UI/sandbox");
        ReadDirectory(@base, extension, outSeeds);
        ReadDirectory(CoreIO.Path.Join(@base, "pages"), extension, outSeeds);
    }

    /// Inputs a fuzzer found once, kept to run every time: Data/Tests/GUI/Fuzz/&lt;kind&gt;/*.
    public static void FoundSeeds(string kind, List<string> outSeeds)
    {
        string root = DataRoot.FindDataRoot();
        string relative = string.Create(
            CultureInfo.InvariantCulture, $"Tests/GUI/Fuzz/{kind}");
        ReadDirectory(DataRoot.DataPath(root, relative), string.Empty, outSeeds);
    }

    /// A root of a GUI of its own, `width` by `height`.
    public static SceneRoot NewRoot(float width, float height) =>
        new SceneRoot(new GUIContext())
        {
            Size = new Float2(width, height),
        };

    // === The targets ===

    /// A sheet parsed, then applied to a small tree of every element kind.
    public static void FuzzCss(string text)
    {
        ElementTypes.RegisterGuiElements();
        SceneRoot root = NewRoot(320.0f, 240.0f);
        MarkupLoader loader = new MarkupLoader(Elements);
        Node? tree = loader.LoadFromString(CssTree);
        if (tree != null)
        {
            _ = root.AddChild(tree);
        }

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(text, sheet);
        StyleManager styles = new StyleManager(sheet);
        styles.ApplyTree(root);
        root.UpdateLayout();
    }

    /// Whether `text` loads as a tree at all: a seed that does not reaches no further than the
    /// loader, and the targets past it run on an empty root.
    public static bool Loads(string text)
    {
        ElementTypes.RegisterGuiElements();
        MarkupLoader loader = new MarkupLoader(Elements);
        return loader.LoadFromString(text) != null;
    }

    /// Markup loaded into a root, styled, laid out and drawn.
    public static void FuzzMarkup(string text)
    {
        ElementTypes.RegisterGuiElements();
        SceneRoot root = NewRoot(320.0f, 240.0f);
        MarkupLoader loader = new MarkupLoader(Elements);
        Node? tree = loader.LoadFromString(text);
        if (tree == null)
        {
            return;
        }

        _ = root.AddChild(tree);
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse("* { padding: 2; } button { background-color: #333; }", sheet);
        StyleManager styles = new StyleManager(sheet);
        styles.ApplyTree(root);
        root.UpdateLayout();
        VGContext canvas = new VGContext();
        DrawContext dc = new DrawContext(canvas);
        root.Draw(dc);
    }

    /// Lines of `keys|command|context` bound into a keymap, each line's keys parsed as a keystroke
    /// too. The count of lines that bound.
    public static int FuzzKeymap(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        Keymap keymap = new Keymap();
        int bound = 0;
        int start = 0;
        while (start <= text.Length)
        {
            int end = text.IndexOf('\n', start);
            if (end < 0)
            {
                end = text.Length;
            }

            ReadOnlySpan<char> line = text.AsSpan(start, end - start);
            int a = line.IndexOf('|');
            int b = (a < 0) ? -1 : line[(a + 1)..].IndexOf('|');
            if (b >= 0)
            {
                b += a + 1;
            }

            ReadOnlySpan<char> keys = (a < 0) ? line : line[..a];
            ReadOnlySpan<char> command = (a < 0)
                ? "c"
                : ((b < 0) ? line[(a + 1)..] : line[(a + 1)..b]);
            ReadOnlySpan<char> context = (b < 0) ? default : line[(b + 1)..];
            if (keymap.Bind(keys, command, context))
            {
                bound++;
            }

            _ = Keys.ParseKeystroke(keys);
            start = end + 1;
        }

        return bound;
    }

    /// A string table read from XML, then asked for its texts.
    public static void FuzzStringTable(string text)
    {
        XmlDocument document = new XmlDocument();
        if (document.Parse(text) != XmlResult.Ok)
        {
            return;
        }

        XmlSerializer reader = new XmlSerializer(document);
        StringTable table = new StringTable();
        table.Serialize(reader);
        Localization localization = new Localization();
        localization.AddTable(table);
        _ = localization.Text("lang.changed");
        localization.SetLanguage("ar");
        _ = localization.Text("gui.ok");
    }

    /// A sandbox page under a stream of input the text decides: pointer, wheel, keys, text and
    /// composition (lone surrogates included), touch, pad, file drops, and frames between them.
    public static void FuzzInput(string markup, string sheetText, string units)
    {
        ArgumentNullException.ThrowIfNull(units);

        ElementTypes.RegisterGuiElements();
        SceneRoot root = NewRoot(640.0f, 480.0f);
        MarkupLoader loader = new MarkupLoader(Elements);
        Node? tree = loader.LoadFromString(markup);
        if (tree != null)
        {
            _ = root.AddChild(tree);
        }

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(sheetText, sheet);
        StyleManager styles = new StyleManager(sheet);
        Tester tester = new Tester(root, styles);
        EventDispatcher input = root.EventDispatcher!;
        InputUnits stream = new InputUnits(units);
        StringBuilder text = new StringBuilder();
        string[] drop = ["/tmp/a file.png"];
        while (!stream.AtEnd)
        {
            switch (stream.Next() % 14)
            {
                case 0:
                    _ = input.InjectMouseMove(stream.Point(), stream.Next() & 15);
                    break;
                case 1:
                    _ = input.InjectMouseDown(
                        stream.Point(),
                        (MouseButton)(stream.Next() % 5),
                        stream.Next() & 15);
                    break;
                case 2:
                    _ = input.InjectMouseUp(
                        stream.Point(),
                        (MouseButton)(stream.Next() % 5),
                        stream.Next() & 15);
                    break;
                case 3:
                    Float2 at = stream.Point();
                    float dx = stream.Next() - 128.0f;
                    float dy = stream.Next() - 128.0f;
                    _ = input.InjectMouseWheel(at, new Float2(dx, dy));
                    break;
                case 4:

                    // Unknown codes among them.
                    _ = input.InjectKeyDown(stream.Next() % 80, stream.Next() & 15);
                    break;
                case 5:
                    _ = input.InjectKeyUp(stream.Next() % 80, stream.Next() & 15);
                    break;
                case 6:
                    _ = text.Clear();
                    for (uint n = stream.Next() % 6; n > 0; n--)
                    {
                        _ = text.Append((char)stream.Next());
                    }

                    _ = input.InjectText(text.ToString());
                    break;
                case 7:
                    _ = text.Clear();
                    for (uint n = stream.Next() % 6; n > 0; n--)
                    {
                        _ = text.Append((char)stream.Next());
                    }

                    _ = input.InjectComposition(
                        text.ToString(), (int)(stream.Next() % 8) - 2);
                    break;
                case 8:
                    _ = input.InjectTouchDown(stream.Next() % 3, stream.Point());
                    break;
                case 9:
                    _ = input.InjectTouchMove(stream.Next() % 3, stream.Point());
                    break;
                case 10:
                    _ = input.InjectTouchUp(stream.Next() % 3, stream.Point());
                    break;
                case 11:
                    input.InjectPadButton((PadButton)(stream.Next() % 8));
                    break;
                case 12:
                    _ = input.InjectFileDrop(stream.Point(), drop);
                    break;
                default:
                    double seconds = stream.Next() / 255.0f;
                    tester.Advance(
                        TimeSpan.FromTicks((long)(seconds * TimeSpan.TicksPerSecond)));
                    break;
            }
        }

        tester.Frame();
        VGContext final = new VGContext();
        DrawContext dc = new DrawContext(final);
        root.Draw(dc);
    }

    /// `text` through `target`: what a libFuzzer entry (LLVMFuzzerTestOneInput) does with one
    /// input. The input target puts it on one of `pages` (with one of `sheets`), chosen by its
    /// length; with no pages it does nothing.
    public static void FuzzOne(Target target, string text, IReadOnlyList<string> pages,
        IReadOnlyList<string> sheets)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(sheets);

        switch (target)
        {
            case Target.Css:
                FuzzCss(text);
                break;
            case Target.Markup:
                FuzzMarkup(text);
                break;
            case Target.Keymap:
                _ = FuzzKeymap(text);
                break;
            case Target.StringTable:
                FuzzStringTable(text);
                break;
            default:
                if (pages.Count != 0)
                {
                    FuzzInput(
                        pages[text.Length % pages.Count],
                        (sheets.Count == 0) ? string.Empty : sheets[text.Length % sheets.Count],
                        text);
                }

                break;
        }
    }

    /// Each file directly in `directory` with this extension (empty: every file), read into
    /// `outSeeds` in name order. A directory's order is left open by the platform; by name, a
    /// mutation's seed index names the same input everywhere.
    private static void ReadDirectory(string directory, string extension, List<string> outSeeds)
    {
        List<string> names = [];
        _ = CoreIO.FileSystem.ListDirectory(directory, (name, isDirectory) =>
        {
            if (isDirectory)
            {
                return;
            }

            if ((extension.Length != 0)
                && !CoreIO.Path.Extension(name).SequenceEqual(extension))
            {
                return;
            }

            names.Add(name.ToString());
        });

        names.Sort(StringComparer.Ordinal);
        foreach (string name in names)
        {
            outSeeds.Add(ReadText(CoreIO.Path.Join(directory, name)) ?? string.Empty);
        }
    }

    /// The code units of an input stream, read one at a time; past the end, zero.
    private struct InputUnits
    {
        private readonly string m_units;
        private int m_at;

        public InputUnits(string units)
        {
            m_units = units;
            m_at = 0;
        }

        public bool AtEnd => m_at >= m_units.Length;

        public uint Next() => (m_at < m_units.Length) ? (uint)(byte)m_units[m_at++] : 0;

        public Float2 Point()
        {
            float x = (Next() * 2.6f) - 10.0f;
            float y = (Next() * 2.0f) - 10.0f;
            return new Float2(x, y);
        }
    }
}
