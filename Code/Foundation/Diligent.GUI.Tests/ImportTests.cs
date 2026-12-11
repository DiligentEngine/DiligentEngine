using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Imaging;
using Diligent.VG.SVG;
using Xunit;

namespace Diligent.GUI.Tests;

/// Sheets by path; every load counted.
internal sealed class ImportSheets : ResourceProvider
{
    public List<string> Paths { get; } = [];

    public List<string> Texts { get; } = [];

    public List<string> Loaded { get; } = [];

    public void Add(string path, string text)
    {
        Paths.Add(path);
        Texts.Add(text);
    }

    public override ImageData? LoadImage(ReadOnlySpan<char> path) => null;

    public override SVGDocument? LoadSvg(ReadOnlySpan<char> path) => null;

    public override bool LoadText(ReadOnlySpan<char> path, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        Loaded.Add(path.ToString());
        for (int i = 0; i < Paths.Count; ++i)
        {
            if (path.Equals(Paths[i], StringComparison.Ordinal))
            {
                _ = outText.Clear();
                _ = outText.Append(Texts[i]);
                return true;
            }
        }

        return false;
    }
}

/// @import: the paths a sheet imports, as the parser reads them, and the sheets they bring in.
///
/// THE ONE CASE OF THE BEEF SUITE.
public class ImportTests
{
    [Fact]
    public void ImportedRulesComeFirstNestedImportsBeforeThemACycleStopsAMissingOneIsSkipped()
    {
        static bool Near(float a, float b) => NodeFixtures.Near(a, b);
        ImportSheets sheets = new ImportSheets();
        sheets.Add(
            "base.css",
            "@import url(tokens.css); .a { opacity: 0.25; } .b { opacity: 0.25; }");

        // Back to base: stops.
        sheets.Add(
            "tokens.css",
            "@import url(base.css); .a { opacity: 0.1; } .c { opacity: 0.1; }");

        SceneRoot root = SceneFixtures.NewScene();
        Panel a = new Panel();
        Panel b = new Panel();
        Panel c = new Panel();
        a.AddClass("a");
        b.AddClass("b");
        c.AddClass("c");
        root.AddChild(a);
        root.AddChild(b);
        root.AddChild(c);
        StyleManager styles = new StyleManager
        {
            ResourceProvider = sheets,
        };

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "@import url(base.css); @import url(missing.css); .b { opacity: 0.5; }",
            "main.css", sheet);

        styles.StyleSheet = sheet;
        styles.ApplyTree(root);

        // base.css after tokens.css: it wins.
        Assert.True(Near(a.Alpha, 0.25f));

        // The importing sheet after both.
        Assert.True(Near(b.Alpha, 0.5f));
        Assert.True(Near(c.Alpha, 0.1f));

        // base, tokens, missing; base not again.
        Assert.Equal(3, sheets.Loaded.Count);
        styles.ApplyTree(root);

        // Once per sheet.
        Assert.Equal(3, sheets.Loaded.Count);

        // A new sheet expands its imports again (hot reload).
        StyleSheet again = new StyleSheet();
        CSSParser.Parse("@import url(tokens.css);", "main.css", again);
        styles.StyleSheet = again;
        styles.ApplyTree(root);
        Assert.True(Near(c.Alpha, 0.1f));

        // tokens imports base ahead of itself: tokens wins now.
        Assert.True(Near(a.Alpha, 0.1f));
    }
}
