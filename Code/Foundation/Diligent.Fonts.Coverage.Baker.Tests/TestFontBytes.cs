using System.IO;

namespace Diligent.Fonts.Coverage.Baker.Tests;

/// Finds the Roboto the bake runs over, and reads its bytes.
///
/// The baker takes BYTES rather than a path, because a caller may be baking something it pulled
/// out of an archive. So these tests read the file themselves.
internal static class TestFontBytes
{
    private const string Relative = "Data/Engine/Fonts/roboto/Roboto-Regular.ttf";

    /// Walks up from the working directory looking for the asset.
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

    /// The fixture's bytes, or null when the asset is not there.
    ///
    /// Null rather than a failed assertion, so a checkout without the data skips these rather
    /// than reporting the baker broken.
    public static byte[]? Read()
    {
        string? path = FindPath();
        if (path is null)
        {
            return null;
        }

        byte[] bytes = File.ReadAllBytes(path);
        return bytes.Length == 0 ? null : bytes;
    }
}
