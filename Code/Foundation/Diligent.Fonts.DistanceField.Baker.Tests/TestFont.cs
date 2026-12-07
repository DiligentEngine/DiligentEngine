using System.IO;
using Diligent.Core;
using Diligent.Fonts.TrueType;

namespace Diligent.Fonts.DistanceField.Baker.Tests;

/// Finds and loads the Roboto the bakes run over.
internal static class TestFont
{
    private const string Relative = "Data/Engine/Fonts/roboto/Roboto-Regular.ttf";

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

    /// The font at `pixelHeight`; null when the asset is not there, so a checkout without the
    /// data skips these rather than reporting the baker broken.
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
