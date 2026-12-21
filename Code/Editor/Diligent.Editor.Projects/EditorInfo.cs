using System;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Json;
using Diligent.Runtime;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Project;

/// How far along its release an editor's version is, from its label.
public enum EditorRelease
{
    /// "dev": a build between releases.
    Dev,

    /// Any other label ("beta"): a pre-release.
    PreRelease,

    /// No label: the release itself.
    Final,
}

/// What an editor says of itself: its version, and the executable that runs it.
///
/// An editor a release packs carries editor.json at its root, written by the packer: version (the
/// numbers alone, what a project's stamp is compared with), label, display (the version with its
/// label), buildNumber, platform and created, with the editor's executable beside it. A checkout
/// has none; its version is read from the engine's own version file, and its editor is the one
/// built in it (debug first), when it is built.
public sealed class EditorInfo
{
    /// The file a packed editor carries at its root.
    public const string InfoFile = "editor.json";

    /// The engine's version file under a checkout's root.
    public const string VersionFile = "Code/Engine/Diligent.Engine.Project/EngineVersion.cs";

    /// A checkout's build settings, where the target framework every project builds for is named.
    public const string BuildPropsFile = "Code/Directory.Build.props";

    /// The label of a build between releases.
    public const string DevLabel = "dev";

    /// The editor's executable, without its extension.
    public const string ExecutableName = "Diligent.Tools.Editor";

    /// The configurations a checkout's editor is looked for in, in order.
    private static readonly string[] CheckoutConfigurations = ["debug", "release"];

    /// Its root, absolute.
    public string Root = string.Empty;

    /// "major.minor.patch".
    public string Version = string.Empty;

    public string Label = string.Empty;

    /// Version with its label ("0.2.0-beta"), as a person reads it.
    public string Display = string.Empty;

    /// 0 for a local build.
    public uint BuildNumber;

    /// The platform it is built for (Linux64); a checkout's is this host's.
    public string Platform = string.Empty;

    /// When it was packed, as the packer wrote it; empty for a checkout.
    public string Created = string.Empty;

    /// The .NET a game built for it targets ("11.0"), whose SDK builds the game: editor.json's
    /// "dotnet", a checkout's target framework. Empty when it does not say.
    public string Dotnet = string.Empty;

    /// The version its engine's packages were packed at ("0.1.0-dev.412"), which a game made for
    /// it restores: editor.json's "packages". Empty when it does not say, and for a checkout.
    public string Packages = string.Empty;

    /// No editor.json: a source checkout.
    public bool IsCheckout;

    /// The executable that runs it; empty for a checkout whose editor is not built.
    public string Executable = string.Empty;

    public EditorRelease Release =>
        (Label.Length == 0)
            ? EditorRelease.Final
            : ((Label == DevLabel) ? EditorRelease.Dev : EditorRelease.PreRelease);

    /// The engine package version a game made for it names: what its packages were packed at,
    /// else its version (a final release's packages carry its plain number).
    public string PackageVersion => (Packages.Length > 0) ? Packages : Version;

    /// The executable's file name on this host.
    public static string ExecutableFile =>
        OperatingSystem.IsWindows() ? ExecutableName + ".exe" : ExecutableName;

    /// `path` made absolute against the working folder, its dots resolved.
    public static string Absolute(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return CorePath.NormalizeLexically(CorePath.IsAbsolute(path)
            ? path
            : CorePath.Join(FileSystem.CurrentDirectory, path));
    }

    /// The editor built in the checkout at `checkout` (debug first) into `executable`; false when
    /// none is.
    public static bool FindCheckoutBuild(string checkout, out string executable) =>
        FindCheckoutBuild(checkout, ExecutableName, out executable);

    /// The program `name` (a tool's project name, such as Diligent.Tools.Launcher) built in the
    /// checkout at `checkout`, debug before release; false when it is built in neither.
    public static bool FindCheckoutBuild(string checkout, string name, out string executable)
    {
        ArgumentNullException.ThrowIfNull(checkout);
        ArgumentNullException.ThrowIfNull(name);
        string file = OperatingSystem.IsWindows() ? name + ".exe" : name;
        foreach (string configuration in CheckoutConfigurations)
        {
            string path = CorePath.Join(checkout, string.Create(CultureInfo.InvariantCulture,
                $"Bin/bin/{name}/{configuration}/{file}"));
            if (FileSystem.FileExists(path))
            {
                executable = path;
                return true;
            }
        }

        executable = string.Empty;
        return false;
    }

    /// Reads the editor at `root` into `outInfo`: its editor.json with the executable beside it,
    /// else (a checkout) the engine's version file and the editor built there, if any. NotFound
    /// when `root` holds neither, or a packed editor's executable is missing; InvalidArgument when
    /// what it has does not give a version ("major.minor.patch").
    public static Result Read(string root, EditorInfo outInfo)
    {
        ArgumentNullException.ThrowIfNull(outInfo);
        outInfo.Clear();
        string absolute = Absolute(root);
        Result read;
        if (ReadText(CorePath.Join(absolute, InfoFile), out string info))
        {
            read = ParseInfo(info, outInfo);
            string executable = CorePath.Join(absolute, ExecutableFile);
            if (read.IsOk && !FileSystem.FileExists(executable))
            {
                read = Result.Fail(ErrorCode.NotFound);
            }

            outInfo.Executable = executable;
        }
        else if (ReadText(CorePath.Join(absolute, VersionFile), out string source))
        {
            read = ParseVersionFile(source, outInfo);
            outInfo.IsCheckout = true;
            if (ReadText(CorePath.Join(absolute, BuildPropsFile), out string props))
            {
                outInfo.Dotnet = ParseTargetFramework(props);
            }

            outInfo.Platform = PluginHost.HostPlatform;
            outInfo.Executable = FindCheckoutBuild(absolute, out string executable)
                ? executable
                : string.Empty;
        }
        else
        {
            read = Result.Fail(ErrorCode.NotFound);
        }

        if (read.IsError)
        {
            outInfo.Clear();
            return read;
        }

        outInfo.Root = absolute;
        return Result.Ok;
    }

    /// editor.json's members into `outInfo` (its root and executable left as they are).
    /// InvalidArgument when the text is not one JSON object, or its version is missing or not
    /// "major.minor.patch". A display it lacks is the version with its label.
    public static Result ParseInfo(string json, EditorInfo outInfo)
    {
        ArgumentNullException.ThrowIfNull(outInfo);
        JsonParseResult parsed = new JsonParseResult();
        JsonParser.Parse(json, parsed);
        if (!parsed.Ok || !parsed.Value.IsObject)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        JsonValue info = parsed.Value;
        outInfo.Version = Text(info, "version");
        outInfo.Label = Text(info, "label");
        outInfo.Display = Text(info, "display");
        outInfo.Platform = Text(info, "platform");
        outInfo.Created = Text(info, "created");
        outInfo.Dotnet = Text(info, "dotnet");
        outInfo.Packages = Text(info, "packages");
        long number = info.Get("buildNumber")?.AsInt() ?? 0;
        outInfo.BuildNumber = (uint)System.Math.Clamp(number, 0, uint.MaxValue);
        if (!ProjectRegistry.ParseEngineVersion(outInfo.Version, out _))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        if (outInfo.Display.Length == 0)
        {
            outInfo.Display = ComposeDisplay(outInfo.Version, outInfo.Label);
        }

        return Result.Ok;
    }

    /// The constants of the engine's version file (Version, Label, Display and BuildNumber, each
    /// `public const &lt;type&gt; &lt;Name&gt; = &lt;value&gt;;`) into `outInfo`. InvalidArgument when its
    /// Version is missing or not "major.minor.patch", or it has no Label.
    public static Result ParseVersionFile(string source, EditorInfo outInfo)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(outInfo);
        if (!QuotedConstant(source, "Version", out outInfo.Version)
            || !ProjectRegistry.ParseEngineVersion(outInfo.Version, out _)
            || !QuotedConstant(source, "Label", out outInfo.Label))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        if (!QuotedConstant(source, "Display", out outInfo.Display)
            || (outInfo.Display.Length == 0))
        {
            outInfo.Display = ComposeDisplay(outInfo.Version, outInfo.Label);
        }

        if (Constant(source, "uint", "BuildNumber", out string number)
            && uint.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture,
                out uint parsed))
        {
            outInfo.BuildNumber = parsed;
        }

        return Result.Ok;
    }

    /// Whether `a` is preferred to `b`, two editors of one version: a packed editor before a
    /// checkout; then a final release before a pre-release before a dev build; then the higher
    /// build number. Neither is preferred when all three are equal, so the first listed wins a tie.
    public static bool Prefer(EditorInfo a, EditorInfo b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (a.IsCheckout != b.IsCheckout)
        {
            return !a.IsCheckout;
        }

        if (a.Release != b.Release)
        {
            return a.Release > b.Release;
        }

        return a.BuildNumber > b.BuildNumber;
    }

    /// The .NET version a build file's `&lt;TargetFramework&gt;netX.Y&lt;/TargetFramework&gt;` names
    /// ("11.0"); empty when it names none.
    public static string ParseTargetFramework(string props)
    {
        ArgumentNullException.ThrowIfNull(props);
        const string open = "<TargetFramework>net";
        int at = props.IndexOf(open, StringComparison.Ordinal);
        if (at < 0)
        {
            return string.Empty;
        }

        int start = at + open.Length;
        int end = props.IndexOf('<', start);
        if (end < 0)
        {
            return string.Empty;
        }

        string version = props[start..end].Trim();
        return System.Version.TryParse(version, out _) ? version : string.Empty;
    }

    public void CopyFrom(EditorInfo other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Root = other.Root;
        Version = other.Version;
        Label = other.Label;
        Display = other.Display;
        BuildNumber = other.BuildNumber;
        Platform = other.Platform;
        Created = other.Created;
        Dotnet = other.Dotnet;
        Packages = other.Packages;
        IsCheckout = other.IsCheckout;
        Executable = other.Executable;
    }

    private void Clear() => CopyFrom(new EditorInfo());

    /// The version, and "-&lt;label&gt;" when there is one, as the engine composes Display.
    private static string ComposeDisplay(string version, string label) =>
        (label.Length == 0) ? version : version + "-" + label;

    private static string Text(JsonValue item, string key) =>
        item.Get(key)?.AsString() ?? string.Empty;

    private static bool ReadText(string path, out string text)
    {
        text = string.Empty;
        System.Collections.Generic.List<byte> bytes = [];
        if (!FileSystem.FileExists(path) || FileSystem.ReadFile(path, bytes).IsError)
        {
            return false;
        }

        text = System.Text.Encoding.UTF8.GetString(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(bytes));
        return true;
    }

    /// The value of a string constant `name` in `source`, without its quotes.
    private static bool QuotedConstant(string source, string name, out string value)
    {
        if (!Constant(source, "string", name, out string quoted) || (quoted.Length < 2)
            || (quoted[0] != '"') || (quoted[^1] != '"'))
        {
            value = string.Empty;
            return false;
        }

        value = quoted[1..^1];
        return true;
    }

    /// The text between `public const &lt;type&gt; &lt;name&gt; =` and the `;` after it in `source`,
    /// trimmed.
    private static bool Constant(string source, string type, string name, out string value)
    {
        value = string.Empty;
        string declaration = string.Create(CultureInfo.InvariantCulture,
            $"public const {type} {name} =");
        int at = source.IndexOf(declaration, StringComparison.Ordinal);
        if (at < 0)
        {
            return false;
        }

        int start = at + declaration.Length;
        int end = source.IndexOf(';', start);
        if (end < 0)
        {
            return false;
        }

        value = source[start..end].Trim();
        return true;
    }
}
