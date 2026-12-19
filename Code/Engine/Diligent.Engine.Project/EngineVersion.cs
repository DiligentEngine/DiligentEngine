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

    /// The configuration this build was compiled in, "Debug" or "Release": a Debug build runs far
    /// slower, which a report on speed needs to say.
#if DEBUG
    public const string Configuration = "Debug";
#else
    public const string Configuration = "Release";
#endif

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
    /// for 0) and `stamp` (BuildStamp). "0.1.0-beta (build 3, 5036ba87f @ 2026-11-05 15:03)", or
    /// "0.1.0-beta (local build, 5036ba87f-dirty.1a2b3c4d @ 2026-11-05 15:03)". The startup log and
    /// --version write it, so a report names the exact build.
    public static string BuildIdentity(string stamp, uint buildNumber) =>
        (buildNumber == 0)
            ? string.Create(CultureInfo.InvariantCulture, $"{Display} (local build, {stamp})")
            : string.Create(CultureInfo.InvariantCulture,
                $"{Display} (build {buildNumber}, {stamp})");

    /// This build's identity: BuildIdentity over BuildNumber and BuildStamp.
    public static string BuildIdentity() => BuildIdentity(BuildStamp(), BuildNumber);

    /// The commit this build was made from, "-dirty." and a fingerprint of its uncommitted changes
    /// when it had any, and when that was first built (UTC): "5036ba87f @ 2026-11-05 15:03".
    /// Compiled in, so every platform names its own build (a phone's executable is the system's
    /// app launcher, whose file date says nothing of the game); "nogit" for a tree with no git.
    public static string BuildStamp() => GeneratedBuildStamp.Text;
}
