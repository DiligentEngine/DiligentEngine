using System;
using System.Globalization;

namespace Diligent.Engine.Project;

/// The engine's own version, stamped into every saved project manifest.
///
/// Distinct from a type's data version: this says which ENGINE authored a project, so a launcher or
/// a migration can route on it.
///
/// THIS FILE is the one place: bump it here and nothing else needs touching.
///
/// Two versions: Version, the numbers alone, is what every compatibility check compares (a
/// project's manifest, an export template, a plugin's engine check), so a beta's projects and
/// plugins work with the final release; Display, Version with the release's Label, is what a person
/// reads (the About box, the startup log, the MCP hosts, the release's tag and the downloads that
/// come from it).
///
/// The NAME and the REPOSITORY are this tree's own, not the Beef's: they say which engine a project
/// was authored by and where its releases are, and this engine is not that one.
public static class EngineVersion
{
    public const uint Major = 0;
    public const uint Minor = 1;
    public const uint Patch = 0;

    /// `String` in the Beef, which a C# type cannot be called.
    public const string Version = "0.1.0";

    /// The version's label: "dev" on master between releases (0.1.0-dev, the version being worked
    /// toward); a release commit sets the release's ("beta" for a pre-release, empty for a final
    /// release) and master goes back to "dev" after it.
    public const string Label = "dev";

    /// Version with Label ("0.1.0-dev", "0.1.0-beta"; Version alone with no label). Set beside
    /// them: a test holds the three in step.
    public const string Display = "0.1.0-dev";

    /// The build number of a build handed out, set here by hand before building it; 0 is a local
    /// build.
    public const uint BuildNumber = 0;

    /// The engine's name, as the About box says it.
    public const string ProductName = "DiligentEngine";

    /// The GitHub repository (owner/name) whose releases carry what this engine downloads for its
    /// own version, such as the sample games. Kept here beside the version for the same reason.
    public const string ReleaseRepository = "DiligentEngine/DiligentEngine";

    /// Where `file` attached to this engine's own release is downloaded from: release v&lt;version&gt;
    /// of ReleaseRepository, the version with its label (the release's tag, v0.1.0-beta). A build
    /// between releases (0.1.0-dev) names a release that does not exist, and what asks says so (the
    /// Samples tab: not published).
    public static string ReleaseDownloadUrl(string file) =>
        string.Create(CultureInfo.InvariantCulture,
            $"https://github.com/{ReleaseRepository}/releases/download/v{Display}/{file}");

    /// How a build names itself to a person: the version, then its build number (or "local build"
    /// for 0) and `stamp` (ExecutableStamp). "0.1.0-beta (build 3, 2026-11-05T15:03:00Z)", or
    /// "0.1.0-beta (local build, 2026-11-05T15:03:00Z)". The startup log and --version write it, so
    /// a report names the exact build.
    public static string BuildIdentity(string stamp, uint buildNumber) =>
        (buildNumber == 0)
            ? string.Create(CultureInfo.InvariantCulture, $"{Display} (local build, {stamp})")
            : string.Create(CultureInfo.InvariantCulture,
                $"{Display} (build {buildNumber}, {stamp})");

    /// This build's identity: BuildIdentity over BuildNumber and the executable's stamp.
    public static string BuildIdentity() => BuildIdentity(ExecutableStamp(), BuildNumber);

    /// When the running executable was written (UTC, ISO 8601): what was linked, whatever was or
    /// was not recompiled into it. "unknown" where it cannot be read (a browser's).
    public static string ExecutableStamp()
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe) && System.IO.File.Exists(exe))
            {
                return System.IO.File.GetLastWriteTimeUtc(exe)
                    .ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            }
        }
        catch (System.IO.IOException)
        {
            // Unreadable: the answer below.
        }
        catch (UnauthorizedAccessException)
        {
        }

        return "unknown";
    }
}
