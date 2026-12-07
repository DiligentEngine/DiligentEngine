using System.IO;
using Diligent.Core;

namespace Diligent.Fonts.TrueType.Tests;

/// Finds and loads the Roboto the tests parse.
///
/// A REAL typeface, because what is under test is the parsing of the name, glyph and kerning
/// tables, and a synthesised fixture would only have the shapes it was built with. The cost is
/// that the assertions are about RELATIONS between metrics rather than exact numbers, since the
/// numbers belong to this typeface.
internal static class TestFont
{
    private const string Relative = "Data/Engine/Fonts/roboto/Roboto-Regular.ttf";

    /// Walks up from the working directory looking for the asset.
    ///
    /// The tests run from the output directory, and the data sits at the repository root, so
    /// walking up is what makes the fixture findable from wherever it is run.
    public static string? FindPath()
    {
        DirectoryInfo? directory = new DirectoryInfo(Directory.GetCurrentDirectory());
        for (int depth = 0; (depth < 12) && (directory is not null); depth++)
        {
            string candidate = Path.Combine(directory.FullName, Relative);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return null;
    }

    /// The font at the default size, or null when the asset is not there.
    ///
    /// Null rather than a failed assertion, so a checkout without the data skips these rather
    /// than reporting the font code broken. TheTestFontIsPresent is the case that fails if the
    /// asset has gone, so the suite cannot look healthy while testing nothing.
    public static TrueTypeFont? Load(float pixelHeight = 32.0f)
    {
        string? path = FindPath();
        if (path is null)
        {
            return null;
        }

        TrueTypeFontParser parser = new TrueTypeFontParser();
        FontLoadOptions options = FontLoadOptions.Default();
        options.PixelHeight = pixelHeight;

        Result<IFont, FontLoadResult> parsed = parser.ParseFromFile(path, options);
        return parsed.IsOk ? (TrueTypeFont)parsed.Value : null;
    }
}
