using System;

namespace Diligent.Editor.Project;

/// The names the export uses for what it ships and where: the stock player's name, the platform
/// tags, the files staged beside a player.
public static class BuildLayout
{
    /// The stock desktop player's name, and a published player's when its preset names none.
    public const string PlayerBaseName = "Diligent.Player.Desktop";

    /// The engine's logo the web page's loading card shows, staged beside the page. It is a file in
    /// `Data/Branding`, so it keeps the name the data has.
    public const string WebLogoName = "diligent-logo.svg";

    /// The licences of the third-party components a binary carries, which their notices must go
    /// with: beside every player and editor as they build.
    public const string ThirdPartyNotices = "THIRD-PARTY-NOTICES.txt";

    /// The platform tag of the web build.
    public const string WebPlatform = "Web";

    /// The platform tag of the Android build.
    public const string AndroidPlatform = "Android64";

    public static string HostPlatformName
    {
        get
        {
            if (OperatingSystem.IsWindows())
            {
                return "Win64";
            }

            return OperatingSystem.IsMacOS() ? "macOS" : "Linux64";
        }
    }

    /// The executable's file name for a base name on the host.
    public static string ExecutableName(string baseName) =>
        OperatingSystem.IsWindows() ? baseName + ".exe" : baseName;
}
