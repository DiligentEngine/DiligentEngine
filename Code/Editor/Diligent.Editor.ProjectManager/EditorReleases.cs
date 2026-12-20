using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.Json;
using Diligent.Runtime;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App;

/// An editor a release offers for this platform, as the release's index
/// (editors-&lt;platform&gt;.json) gives it.
public sealed class AvailableEditor
{
    /// The release's tag ("v0.2.0-beta").
    public string Tag = string.Empty;

    /// "major.minor.patch", what a project's stamp is compared with.
    public string Version = string.Empty;

    public string Label = string.Empty;

    /// Version with its label, as a person reads it.
    public string Display = string.Empty;

    public string Platform = string.Empty;

    /// The editor's zip in the release, its digest (64 lowercase hex digits), its bytes and what it
    /// unpacks to.
    public string Archive = string.Empty;

    public string Sha256 = string.Empty;

    public ulong Size;

    public ulong UnpackedSize;

    /// Where the zip is fetched from, set by whoever listed it.
    public string ArchiveUrl = string.Empty;

    public EditorRelease Release =>
        (Label.Length == 0)
            ? EditorRelease.Final
            : ((Label == EditorInfo.DevLabel) ? EditorRelease.Dev : EditorRelease.PreRelease);

    public void CopyFrom(AvailableEditor other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Tag = other.Tag;
        Version = other.Version;
        Label = other.Label;
        Display = other.Display;
        Platform = other.Platform;
        Archive = other.Archive;
        Sha256 = other.Sha256;
        Size = other.Size;
        UnpackedSize = other.UnpackedSize;
        ArchiveUrl = other.ArchiveUrl;
    }
}

/// A file attached to a release: its name, where it is downloaded from, and its bytes.
public sealed class ReleaseAsset
{
    public string Name = string.Empty;

    public string Url = string.Empty;

    public ulong Size;
}

/// One release of the engine's repository, as the releases list gives it.
public sealed class EngineRelease
{
    public string Tag = string.Empty;

    public bool PreRelease;

    public List<ReleaseAsset> Assets { get; } = [];

    /// The asset named `name`; null when the release has none.
    public ReleaseAsset? Find(string name)
    {
        foreach (ReleaseAsset asset in Assets)
        {
            if (asset.Name == name)
            {
                return asset;
            }
        }

        return null;
    }
}

/// The engine's releases as the launcher reads them: GitHub's list of the repository's releases
/// (EngineVersion.ReleaseRepository), and in each release that has an editor for this platform its
/// index, editors-&lt;platform&gt;.json, written by the release's packer:
///
///     {"version": "0.2.0", "label": "beta", "display": "0.2.0-beta", "platform": "Linux64",
///      "archive": "diligent-editor-0.2.0-beta-linux64.zip", "sha256": "&lt;64 hex digits&gt;",
///      "size": 1234, "unpackedSize": 5678}
public static class EditorReleases
{
    /// The index's name for this platform ("editors-linux64.json").
    public static string IndexFile =>
        string.Create(CultureInfo.InvariantCulture,
            $"editors-{PluginHost.HostPlatform.ToLowerInvariant()}.json");

    /// GitHub's list of the engine repository's releases, newest first.
    public static string DefaultReleasesUrl =>
        string.Create(CultureInfo.InvariantCulture,
            $"https://api.github.com/repos/{EngineVersion.ReleaseRepository}/releases");

    /// Where `file` of the release tagged `tag` is downloaded from.
    public static string DownloadUrl(string tag, string file) =>
        string.Create(CultureInfo.InvariantCulture,
            $"https://github.com/{EngineVersion.ReleaseRepository}/releases/download/{tag}/{file}");

    /// The releases list (GitHub's JSON) into `releases`, drafts passed by. False with `error`,
    /// said for a person, when it is not a list of releases.
    public static bool ParseReleases(string json, List<EngineRelease> releases, out string error)
    {
        ArgumentNullException.ThrowIfNull(releases);
        error = string.Empty;
        JsonParseResult parsed = new JsonParseResult();
        JsonParser.Parse(json, parsed);
        if (!parsed.Ok || !parsed.Value.IsArray)
        {
            error = "the list of releases could not be read";
            return false;
        }

        for (int i = 0; i < parsed.Value.Count; i++)
        {
            JsonValue? item = parsed.Value.At(i);
            if ((item == null) || !item.IsObject || Flag(item, "draft"))
            {
                continue;
            }

            string tag = Text(item, "tag_name");
            if (tag.Length == 0)
            {
                continue;
            }

            EngineRelease release = new EngineRelease
            {
                Tag = tag,
                PreRelease = Flag(item, "prerelease"),
            };
            JsonValue? assets = item.Get("assets");
            for (int a = 0; a < (assets?.Count ?? 0); a++)
            {
                JsonValue? file = assets!.At(a);
                if ((file == null) || !file.IsObject
                    || !CorePath.IsPlainComponent(Text(file, "name")))
                {
                    continue;
                }

                release.Assets.Add(new ReleaseAsset
                {
                    Name = Text(file, "name"),
                    Url = Text(file, "browser_download_url"),
                    Size = (ulong)System.Math.Max(0L, Number(file, "size")),
                });
            }

            releases.Add(release);
        }

        return true;
    }

    /// A release's index into `editor` (its tag and URL left as they are). False with `error` when
    /// it is not one: a version that is not "major.minor.patch", or an archive or display that is
    /// not a plain name, or a digest that is not 64 digits, refuses it.
    public static bool ParseIndex(string json, AvailableEditor editor, out string error)
    {
        ArgumentNullException.ThrowIfNull(editor);
        error = string.Empty;
        JsonParseResult parsed = new JsonParseResult();
        JsonParser.Parse(json, parsed);
        if (!parsed.Ok || !parsed.Value.IsObject)
        {
            error = "the release's editor index could not be read";
            return false;
        }

        JsonValue index = parsed.Value;
        editor.Version = Text(index, "version");
        editor.Label = Text(index, "label");
        editor.Display = Text(index, "display");
        editor.Platform = Text(index, "platform");
        editor.Archive = Text(index, "archive");
        editor.Sha256 = Text(index, "sha256");
        editor.Size = (ulong)System.Math.Max(0L, Number(index, "size"));
        editor.UnpackedSize = (ulong)System.Math.Max(0L, Number(index, "unpackedSize"));
        if (editor.Display.Length == 0)
        {
            editor.Display = (editor.Label.Length == 0)
                ? editor.Version
                : editor.Version + "-" + editor.Label;
        }

        if (!ProjectRegistry.ParseEngineVersion(editor.Version, out _)
            || !CorePath.IsPlainComponent(editor.Archive) || (editor.Sha256.Length != 64)
            || !CorePath.IsPlainComponent(editor.Display))
        {
            error = "the release's editor index names an editor this launcher cannot fetch";
            return false;
        }

        return true;
    }

    /// Whether `a` is listed before `b`: the higher version, then, of one version, a final
    /// release before a pre-release before a dev build.
    public static bool Newer(AvailableEditor a, AvailableEditor b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        bool readsA = ProjectRegistry.ParseEngineVersion(a.Version, out uint[] versionA);
        bool readsB = ProjectRegistry.ParseEngineVersion(b.Version, out uint[] versionB);
        if (readsA != readsB)
        {
            return readsA;
        }

        for (int i = 0; i < 3; i++)
        {
            if (versionA[i] != versionB[i])
            {
                return versionA[i] > versionB[i];
            }
        }

        return a.Release > b.Release;
    }

    private static string Text(JsonValue item, string key) =>
        item.Get(key)?.AsString() ?? string.Empty;

    private static long Number(JsonValue item, string key) => item.Get(key)?.AsInt() ?? 0;

    private static bool Flag(JsonValue item, string key) => item.Get(key)?.AsBool() ?? false;
}
