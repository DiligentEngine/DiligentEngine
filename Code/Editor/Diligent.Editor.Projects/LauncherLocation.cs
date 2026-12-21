using System;
using Diligent.Core.IO;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Project;

/// Where an editor finds the launcher it hands back to (Close Project, a start with no project): the
/// one that started it, else the one that ran last, else the one beside the editor's own install.
public static class LauncherLocation
{
    public const string ExecutableName = "Diligent.Tools.Launcher";

    public static string ExecutableFile =>
        OperatingSystem.IsWindows() ? ExecutableName + ".exe" : ExecutableName;

    /// The launcher's executable into `path`: `named` (the --launcher an editor was started with)
    /// when it is there; else the one `registry` records as having run last, when it is there;
    /// else one beside the install whose data root is `dataRoot`: at the install's root (a packed
    /// editor) or built in it (a checkout). False when none is there.
    public static bool Find(string named, EditorRegistry? registry, string dataRoot,
        out string path)
    {
        ArgumentNullException.ThrowIfNull(named);
        ArgumentNullException.ThrowIfNull(dataRoot);
        if ((named.Length > 0) && FileSystem.FileExists(named))
        {
            path = EditorInfo.Absolute(named);
            return true;
        }

        if ((registry != null) && registry.LauncherPath(out string last)
            && FileSystem.FileExists(last))
        {
            path = last;
            return true;
        }

        if (dataRoot.Length > 0)
        {
            // The data root is the install's Data, in a packed editor and a checkout alike.
            string root = new string(CorePath.Parent(EditorInfo.Absolute(dataRoot)));
            string beside = CorePath.Join(root, ExecutableFile);
            if (FileSystem.FileExists(beside))
            {
                path = beside;
                return true;
            }

            if (EditorInfo.FindCheckoutBuild(root, ExecutableName, out string built))
            {
                path = built;
                return true;
            }
        }

        path = string.Empty;
        return false;
    }
}
