using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Fonts;
using Diligent.Fonts.Bidi;
using Diligent.Fonts.HarfBuzz;
using Diligent.Fonts.TrueType;
using Diligent.VFS;
using Xunit;

namespace Diligent.GUI.Tests;

/// What the text tests share: the bundled fonts, loaded through a TrueType font service from the
/// data root, and doctest's Approx.
///
/// The GUI's text is shaped by HarfBuzz here, as its hosts shape it: every load installs it first,
/// and installing again changes nothing, so every font a test loads takes it.
internal static class TextFixtures
{
    public const string Roboto = "Engine/Fonts/roboto/Roboto-Regular.ttf";
    public const string RobotoBold = "Engine/Fonts/roboto/Roboto-Bold.ttf";
    public const string DejaVuMono = "Samples/Fonts/dejavu/DejaVuSansMono.ttf";

    /// Within a relative epsilon, scaled by one plus the larger magnitude. The Beef took this from
    /// doctest's Approx, which the C++ engine's text tests compared with.
    public static bool Near(float a, float b, float epsilon = 1.2e-5f) =>
        MathF.Abs(a - b) < epsilon * (1.0f + MathF.Max(MathF.Abs(a), MathF.Abs(b)));

    /// Loads the font file at `relative`, from the data root, into `service` as `family`.
    public static void Load(TrueTypeFontService service, string family, string relative)
    {
        ArgumentNullException.ThrowIfNull(service);

        HarfBuzzShaping.Install();
        TrueTypeFonts.Initialize();
        string path = DataRoot.DataPath(DataRoot.FindDataRoot(), relative);
        Assert.Equal(FontLoadResult.Success, service.LoadFont(family, path));
    }

    /// The plain text the glyphs on a line stand for, an ellipsis as a tilde.
    public static string Shown(TextLayout layout, string plain, int line)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(plain);

        StringBuilder outText = new StringBuilder();
        foreach (LaidOutGlyphs run in layout.GlyphRuns)
        {
            if (run.Line != line)
            {
                continue;
            }

            if (run.Run < 0)
            {
                outText.Append('~');
                continue;
            }

            for (int g = 0; g < run.Glyphs.Count; g++)
            {
                outText.Append(plain[run.GlyphStart[g]..run.GlyphEnd[g]]);
            }
        }

        return outText.ToString();
    }

    /// Shown, the runs taken in x order, since an ellipsis may be added after the runs it sits
    /// between. The layout's runs are reordered.
    public static string ShownInOrder(TextLayout layout, string plain, int line)
    {
        ArgumentNullException.ThrowIfNull(layout);

        List<LaidOutGlyphs> runs = layout.GlyphRuns;
        for (int i = 0; i < runs.Count; i++)
        {
            for (int j = i + 1; j < runs.Count; j++)
            {
                if (runs[j].X < runs[i].X)
                {
                    (runs[i], runs[j]) = (runs[j], runs[i]);
                }
            }
        }

        return Shown(layout, plain, line);
    }

    /// A document of one run of `text`, built by hand rather than through markup.
    public static TextDocument OneRun(string text, TextDocument outDocument)
    {
        ArgumentNullException.ThrowIfNull(outDocument);

        outDocument.Clear();
        outDocument.Runs.Add(new TextRun { Text = text });
        return outDocument;
    }

    /// The bidi resolver the formatter asks Fonts for, as a host installs it.
    public static void InstallBidi() => BidiAlgorithm.Install();
}

/// A clipboard in memory.
internal sealed class TestClipboard : IClipboard
{
    public string Text { get; set; } = string.Empty;

    public bool HasText => Text.Length != 0;

    public void GetText(StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);
        outText.Append(Text);
    }

    public void SetText(ReadOnlySpan<char> text) => Text = new string(text);
}
