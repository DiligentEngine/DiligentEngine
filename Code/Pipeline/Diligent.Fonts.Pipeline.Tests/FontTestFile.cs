using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core.IO;

namespace Diligent.Fonts.Pipeline.Tests;

/// Finding the typeface these cases bake.
///
/// A REAL face, because what a bake produces is glyph shapes and metrics, and a synthesised one
/// would only have whatever it was built with.
internal static class FontTestFile
{
    public const string Roboto = "Data/Engine/Fonts/roboto/Roboto-Regular.ttf";

    /// Has the Arabic Roboto lacks.
    public const string DejaVuMono = "Data/Samples/Fonts/dejavu/DejaVuSansMono.ttf";

    /// Walks up from the working directory looking for the asset.
    ///
    /// The tests run from their output directory and the data sits at the repository root, but
    /// neither is guaranteed: the runner's working directory has moved before.
    public static bool FindPath(out string path, string relative = Roboto)
    {
        string directory = FileSystem.CurrentDirectory;

        for (int depth = 0; depth < 8; depth++)
        {
            string candidate = Path.Join(directory, relative);
            if (FileSystem.FileExists(candidate))
            {
                path = candidate;
                return true;
            }

            string parent = Path.Parent(directory).ToString();
            if ((parent.Length == 0) || (parent == directory))
            {
                break;
            }

            directory = parent;
        }

        path = string.Empty;
        return false;
    }

    /// Copies the face into a mount directory under the given name.
    ///
    /// FALSE rather than a failed assertion when the data is not there, so a checkout without it
    /// skips these rather than reporting the font code broken.
    public static bool StageInto(string directory, string name, string relative = Roboto)
    {
        if (!FindPath(out string source, relative))
        {
            return false;
        }

        List<byte> bytes = [];
        if (!FileSystem.ReadFile(source, bytes).IsOk)
        {
            return false;
        }

        return FileSystem.WriteFile(Path.Join(directory, name),
            CollectionsMarshal.AsSpan(bytes)).IsOk;
    }
}
