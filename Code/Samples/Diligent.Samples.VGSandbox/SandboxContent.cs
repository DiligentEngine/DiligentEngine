using Diligent.Samples.Common;

namespace Diligent.Samples.VGSandbox;

/// Finds the repository's data next to wherever this was run from.
///
/// THE SHARED LIBRARY'S WALK, where the Beef sandbox walked up from the working directory itself:
/// `SampleContent` already finds the data root the way every sample does, so this is the one
/// path name the sandbox adds to it.
internal static class SandboxContent
{
    public const string FontFile = SampleContent.RobotoFont;

    /// The absolute path of a repository relative file, or false when this checkout has no data.
    /// False rather than an assertion, because the sample still draws everything that does not
    /// need it.
    public static bool FindFile(string relative, out string path) =>
        SampleContent.FindFile(relative, out path);

    public static bool FindDirectory(string relative, out string path) =>
        SampleContent.FindDirectory(relative, out path);
}
