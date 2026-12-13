using Diligent.VFS;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Samples.Common;

/// The data root, for samples that are not applications and so have no host to ask.
///
/// A DefaultApplication sample takes DataRoot and DataPath from the base class instead: the
/// application resolves the root once at Configure and everything below reads relative to it.
/// This is for the few places that run before or outside one.
public static class SampleContent
{
    /// The layout under the root, spelled here once for the samples that share it.
    public const string AssetRoot = "Samples";

    public const string AudioDir = "Samples/Audio/playground";

    public const string RobotoFont = "Engine/Fonts/roboto/Roboto-Regular.ttf";

    private static string? s_root;

    /// The data root, discovered once and kept. Empty when there is none, which every caller
    /// treats as "that content is absent" rather than as a failure.
    public static string Root => s_root ??= DataRoot.FindDataRoot();

    /// A root relative path as an absolute one, or false when this checkout has no data.
    public static bool FindFile(string relative, out string path)
    {
        path = DataRoot.DataPath(Root, relative);
        if ((Root.Length != 0) && FileExists(path))
        {
            return true;
        }

        path = string.Empty;
        return false;
    }

    public static bool FindDirectory(string relative, out string path)
    {
        path = DataRoot.DataPath(Root, relative);
        if ((Root.Length != 0) && DirectoryExists(path))
        {
            return true;
        }

        path = string.Empty;
        return false;
    }
}
