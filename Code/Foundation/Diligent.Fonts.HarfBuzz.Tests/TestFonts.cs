using System.IO;
using Diligent.Core;
using Diligent.Fonts.TrueType;

namespace Diligent.Fonts.HarfBuzz.Tests;

/// The bundled fonts the shaper is tested over, found by walking up from the working directory to
/// the repository's Data/.
internal static class TestFonts
{
    public const string Roboto = "Data/Engine/Fonts/roboto/Roboto-Regular.ttf";
    public const string DejaVuMono = "Data/Samples/Fonts/dejavu/DejaVuSansMono.ttf";

    public static string? FindPath(string relative)
    {
        DirectoryInfo? directory = new DirectoryInfo(Directory.GetCurrentDirectory());
        for (int depth = 0; (depth < 12) && (directory is not null); depth++)
        {
            string candidate = Path.Combine(directory.FullName, relative);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return null;
    }

    /// The font at `pixelHeight`; null when the asset is not there.
    public static TrueTypeFont? Load(string relative, float pixelHeight = 32.0f)
    {
        string? path = FindPath(relative);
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
