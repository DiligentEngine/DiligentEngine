using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Fonts;
using Diligent.Fonts.TrueType;
using Diligent.VFS;

namespace Diligent.Editor.App.Tests;

/// Where the suite finds the repository's own files.
///
/// The Beef walked UP from the test font it already had a path to, four levels, to reach Data/.
/// The port asks the data root for itself (`DataRoot.FindDataRoot`, the marker file the engine
/// finds its assets by), which is the same directory and does not break if the font moves.
internal static class TestPaths
{
    /// The engine data root, or empty when the suite is run somewhere without one.
    internal static string DataRoot() => VFS.DataRoot.FindDataRoot();

    /// The font the drawing cases measure with: the one the engine itself falls back to.
    internal static string FontPath() =>
        VFS.DataRoot.DataPath(DataRoot(), "Engine/Fonts/roboto/Roboto-Regular.ttf");

    /// That font's bytes, empty when it is not there.
    internal static byte[] FontBytes()
    {
        List<byte> bytes = [];
        return FileSystem.ReadFile(FontPath(), bytes).IsOk ? [.. bytes] : [];
    }

    /// The font the atlas cases bake, null when the asset is not there, so a checkout without
    /// the data skips rather than reporting the editor broken.
    internal static IFont? LoadFont()
    {
        string path = FontPath();
        if (!FileSystem.FileExists(path))
        {
            return null;
        }

        TrueTypeFontParser parser = new TrueTypeFontParser();
        Result<IFont, FontLoadResult> parsed =
            parser.ParseFromFile(path, FontLoadOptions.Default());
        return parsed.IsOk ? parsed.Value : null;
    }

    /// A small distance-field range keeps the bake quick.
    internal static FontLoadOptions SmallDistanceField()
    {
        FontLoadOptions options = FontLoadOptions.DistanceField();
        options.PixelHeight = 32.0f;
        options.FirstCodepoint = 32;
        options.LastCodepoint = 96;
        options.AtlasWidth = 512;
        options.AtlasHeight = 512;
        return options;
    }
}
