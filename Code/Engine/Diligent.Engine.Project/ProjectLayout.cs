using System;
using System.Text;

namespace Diligent.Engine.Project;

/// A project's fixed directory layout, and the layout an export stages.
///
/// Shared by the runtime and the editor, so the two cannot disagree about where anything lives. The
/// editor's own project type builds on this; mounts, databases and per user state stay editor side.
public static class ProjectLayout
{
    public const string ManifestFile = "Project.xml";
    public const string ContentDir = "Content";
    public const string SourcesDir = "Sources";

    /// A project's code (scripts and their project files), beside Sources/: the editor lays it into
    /// the sources mount as their code group, so a source path starting Code/ names a file here.
    public const string CodeDir = "Code";

    public const string CookedDir = "Cooked";
    public const string EditorDir = "Editor";
    public const string CacheDir = ".cache";

    /// Where the editor's exports go.
    public const string DistDir = "Dist";

    /// The project's local plugins, packages it carries beside its game's own code (which is under
    /// Code/): Plugins/&lt;Name&gt;/, each a Plugin.xml and its parts.
    public const string PluginsDir = "Plugins";

    /// The group a project's source database shows the enabled plugins' content in, one linked
    /// group per plugin (Plugins/&lt;id&gt;), and the folder of the sources mount their Sources/
    /// are at.
    public const string PluginContentGroup = "Plugins";

    /// Readable and diffable envelopes, against the binary ones a cook produces. Without the dot,
    /// as a ContentDatabase takes them: it adds its own, and a dotted one here had the player
    /// scanning for `..xasset`.
    public const string SourceAssetExtension = "xasset";
    public const string CookedAssetExtension = "rasset";

    // ---- distribution ----------------------------------------------------------------------

    /// What the export stages. The player detects a distribution by the pak.
    public const string DistContentPak = "Content.pak";
    public const string DistManifestFile = "player.xml";

    /// Whether a project's top-level folder `name` is one the editor, a cook or an export writes
    /// (Cooked and each target's Cooked-&lt;target&gt;, Editor, .cache, Dist): generated, never a file
    /// of the project's own to pick.
    public static bool IsOutputFolder(ReadOnlySpan<char> name) =>
        name.Equals(CookedDir, StringComparison.Ordinal)
        || name.StartsWith("Cooked-", StringComparison.Ordinal)
        || name.Equals(EditorDir, StringComparison.Ordinal)
        || name.Equals(CacheDir, StringComparison.Ordinal)
        || name.Equals(DistDir, StringComparison.Ordinal);

    // ---- a project's packages --------------------------------------------------------------

    /// A plugin id from a package's name ("NativeSample" gives "nativesample"): lower case,
    /// anything but letters, digits and underscores an underscore, prefixed with "game_" when it
    /// does not start with a letter, so it is always a valid id.
    public static string PluginIdFromName(ReadOnlySpan<char> name)
    {
        StringBuilder id = new StringBuilder(name.Length);
        foreach (char c in name)
        {
            char lower = char.ToLowerInvariant(c);
            bool ok = ((lower >= 'a') && (lower <= 'z')) || ((lower >= '0') && (lower <= '9'))
                || (lower == '_');
            _ = id.Append(ok ? lower : '_');
        }

        if ((id.Length == 0) || !((id[0] >= 'a') && (id[0] <= 'z')))
        {
            _ = id.Insert(0, "game_");
        }

        return id.ToString();
    }

    // ---- a game's saves --------------------------------------------------------------------

    /// A game's saves folder, `&lt;project&gt;.saves`, holding its global store and its slots: the
    /// player keeps it in the user data directory and a Game tab in the project's Editor/ folder,
    /// the same name in both, so saves copied between them are found.
    public static string SavesFolderName(ReadOnlySpan<char> projectName) =>
        string.Concat(projectName.IsEmpty ? "project" : projectName.ToString(), ".saves");
}
