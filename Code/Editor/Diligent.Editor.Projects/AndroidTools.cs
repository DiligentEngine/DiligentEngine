using System;
using Diligent.Core.IO;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Project;

/// Where an Android build's tools are: the SDK (Gradle's Android plugin reads it) and the NDK the
/// player is built with. The export and the launcher's Setup find them the same way.
public static class AndroidTools
{
    /// The variable that names the Android SDK.
    public const string SdkVariable = "ANDROID_HOME";

    /// The variable that names the Android NDK, which the player is built with.
    public const string NdkVariable = "ANDROID_NDK_HOME";

    /// The SDK the editor's export runs: the folder its preferences name, else ANDROID_HOME. Empty
    /// when neither names one.
    public static string SdkFolder(EditorExportSettings? settings)
    {
        if ((settings != null) && (settings.AndroidSdk.Length > 0))
        {
            return settings.AndroidSdk;
        }

        return Environment.GetEnvironmentVariable(SdkVariable) ?? string.Empty;
    }

    /// The Android NDK: ANDROID_NDK_HOME when it names one, else the newest under the SDK's ndk/
    /// (`sdk`). An NDK is a folder with the LLVM toolchain the player links with.
    public static bool FindNdk(string sdk, out string ndk)
    {
        ndk = Environment.GetEnvironmentVariable(NdkVariable) ?? string.Empty;
        if ((ndk.Length > 0) && IsNdk(ndk))
        {
            return true;
        }

        ndk = string.Empty;
        if (string.IsNullOrEmpty(sdk))
        {
            return false;
        }

        string root = CorePath.Join(sdk, "ndk");
        if (!FileSystem.DirectoryExists(root))
        {
            return false;
        }

        Version newest = new Version(0, 0);
        foreach (string found in System.IO.Directory.GetDirectories(root))
        {
            string name = System.IO.Path.GetFileName(found);
            string candidate = CorePath.Join(root, name);
            if (Version.TryParse(name, out Version? version)
                && (version > newest) && IsNdk(candidate))
            {
                newest = version;
                ndk = candidate;
            }
        }

        return ndk.Length > 0;
    }

    private static bool IsNdk(string folder) =>
        FileSystem.DirectoryExists(CorePath.Join(folder, "toolchains/llvm/prebuilt"));
}
