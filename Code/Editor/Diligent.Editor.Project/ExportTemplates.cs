using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Runtime;
using Diligent.VFS;

using IoPath = System.IO.Path;
using Path = Diligent.Core.IO.Path;

namespace Diligent.Editor.Project;

/// What a created template is called, when not its canonical id and name: a second bundle for one
/// platform (a handheld build beside the desktop Linux one) sits beside the first rather than
/// replacing it. Empty fields keep the canonical ones.
public readonly struct TemplateIdentity
{
    public TemplateIdentity(string? id = null, string? name = null, string? notes = null,
        string? icon = null, string? pluginsRoot = null)
    {
        Id = id ?? string.Empty;
        Name = name ?? string.Empty;
        Notes = notes ?? string.Empty;
        Icon = icon ?? string.Empty;
        PluginsRoot = pluginsRoot ?? string.Empty;
    }

    public string Id { get; }

    public string Name { get; }

    public string Notes { get; }

    /// A built-in icon's name (TemplateIcons.BuiltInNames: `handheld` for a handheld build) or the
    /// path of an .svg to carry; empty gives the platform's built-in icon.
    public string Icon { get; }

    /// Where the packages of the plugins the player links are (an engine checkout's Code/Plugins),
    /// for their files; empty: the checkout the player's build directory is in.
    public string PluginsRoot { get; }
}

/// The template operations: the manifest file, the host synthesis, creating a bundle from a build,
/// importing and removing one, and where the templates root is.
public static class ExportTemplates
{
    public const string ManifestFile = "template.xml";

    public const string RootEnvironmentVariable = "DILIGENT_TEMPLATES_DIR";

    /// Where a bundle carries its plugins' files: plugins/&lt;id&gt;/, each its Plugin.xml and its
    /// deploy files for the template's platform.
    public const string PluginsDirectory = "plugins";

    /// The host template's plugins, by the player's modification time: refreshing the registry
    /// runs the player only when it was rebuilt.
    private static readonly object HostPluginsLock = new object();

    private static readonly List<TemplatePlugin> HostPluginCache = [];

    private static string s_hostPluginsPlayer = string.Empty;

    private static long s_hostPluginsTicks;

    public static Result LoadManifest(IFileSystem root, ExportTemplate template,
        string fileName = ManifestFile)
    {
        ArgumentNullException.ThrowIfNull(template);
        Result loaded = XmlDocumentFile.Load(root, template, fileName);
        if (loaded.IsError)
        {
            return loaded;
        }

        if (template.Config.Length == 0)
        {
            template.Config = "Release";
        }

        return Result.Ok;
    }

    public static Result SaveManifest(IWritableFileSystem writable, ExportTemplate template,
        string fileName = ManifestFile) =>
        XmlDocumentFile.Save(writable, template, fileName);

    /// The host implicit template from a player directory, the one beside the running tool: the
    /// platform, config and compiler of this build, the player, and the runtime files beside it as
    /// the sidecars.
    public static void SynthesizeHost(string playerDirectory, ExportTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        template.Platform = BuildLayout.HostPlatformName;
        template.Config = BuildLayout.BuildConfigName;
        template.Compiler = BuildLayout.CompilerName;
        template.Id = $"host-{template.Platform}-{template.Config}";
        template.Name = $"{template.Platform} {template.Config} (host build)";
        template.EngineVersion = Diligent.Engine.Project.EngineVersion.Version;
        template.PlayerBinary = BuildLayout.ExecutableName(BuildLayout.PlayerBaseName);
        template.Directory = playerDirectory;
        template.IsHost = true;
        template.Sidecars.Clear();
        if (FileSystem.DirectoryExists(playerDirectory))
        {
            BuildLayout.CollectSharedLibraries(playerDirectory, template.Sidecars);
        }

        // The shader compiler is the editor's, not the player's, which renders from the cooked
        // shader pack: a template never carries it. It would only add weight, and its glibc floor
        // would keep a template off an older system.
        for (int i = template.Sidecars.Count - 1; i >= 0; i--)
        {
            if (ExportStaging.IsDxcRuntimeLib(template.Sidecars[i]))
            {
                template.Sidecars.RemoveAt(i);
            }
        }

        // The third-party notices go with every copy of the player, a template and an export
        // included.
        if (FileSystem.FileExists(IoPath.Join(playerDirectory, BuildLayout.ThirdPartyNotices)))
        {
            template.Sidecars.Add(BuildLayout.ThirdPartyNotices);
        }

        // The plugins it links, as its --plugins lists them, and where their packages are.
        template.Plugins.Clear();
        template.PackagesRoot = PackagesRootOf(playerDirectory);
        HostPlugins(IoPath.Join(playerDirectory, template.PlayerBinary), template.Plugins);
    }

    public static string DefaultRoot() =>
        IoPath.Join(SystemPaths.GetUserDataDirectory(), "templates");

    /// An explicit override, else $DILIGENT_TEMPLATES_DIR, else &lt;user-data&gt;/templates.
    public static string ResolveRoot(string overrideRoot)
    {
        if (!string.IsNullOrEmpty(overrideRoot))
        {
            return overrideRoot;
        }

        string? fromEnvironment = Environment.GetEnvironmentVariable(RootEnvironmentVariable);
        return string.IsNullOrEmpty(fromEnvironment) ? DefaultRoot() : fromEnvironment;
    }

    /// Empty and the host's own version both match; only a foreign stamp does not.
    public static bool EngineMatches(ExportTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return (template.EngineVersion.Length == 0)
            || (template.EngineVersion == Diligent.Engine.Project.EngineVersion.Version);
    }

    /// Packages a build's player directory into a template bundle: the manifest synthesized from
    /// it, the config and platform read off the build directory, a web dist recognised by its page.
    /// Install puts it under &lt;destRoot&gt;/&lt;id&gt;, ExportFolder into &lt;destRoot&gt;. The identity, when
    /// given, replaces the canonical id, name and notes, and names its icon (an unknown name is
    /// InvalidArgument, a missing .svg NotFound, both before anything is written).
    public static Result Create(string playerDirectory, string destinationRoot, TemplateOutput mode,
        out string id, out string directory, TemplateIdentity identity = default)
    {
        id = string.Empty;
        directory = string.Empty;
        ExportTemplate template = new ExportTemplate();
        SynthesizeHost(playerDirectory, template);
        template.IsHost = false;
        string webPage = $"{BuildLayout.WebPlayerBaseName}.html";
        if (FileSystem.FileExists(IoPath.Join(playerDirectory, webPage)))
        {
            template.Platform = BuildLayout.WebPlatform;
            template.PlayerBinary = webPage;
            template.Compiler = "Emscripten";

            // A web dist is another toolchain's build: the tool's own config says nothing about it,
            // so only its folder can name one: the profiling build's dist-profile, else the
            // shipping build's.
            template.Config = string.Empty;
            if (IoPath.GetFileName(playerDirectory.TrimEnd('/', '\\')) == BuildLayout.WebProfileDist)
            {
                template.Config = "Profile";
            }

            template.Sidecars.Clear();
            BuildLayout.CollectWebParts(playerDirectory, webPage, template.Sidecars);

            // The web player links none.
            template.Plugins.Clear();
        }

        // An Android player's folder (the android-app script stages it beside the Android build):
        // the library the app loads and the app's Gradle project, which an export builds the app
        // with. A host packages it for another platform, so its plugins are not the host's.
        string androidPlayer = ExportPlatform.PlayerFile(BuildLayout.AndroidPlatform,
            BuildLayout.AndroidPlayerBaseName);
        if (FileSystem.FileExists(IoPath.Join(playerDirectory, androidPlayer)))
        {
            template.Platform = BuildLayout.AndroidPlatform;
            template.PlayerBinary = androidPlayer;
            template.Sidecars.Clear();
            BuildLayout.CollectAndroidParts(playerDirectory, template.Sidecars);
            template.Plugins.Clear();
        }

        BuildLayout.ParseBuildDirectory(playerDirectory, out string parsedConfig,
            out string parsedPlatform);
        if (parsedConfig.Length > 0)
        {
            template.Config = BuildLayout.TemplateConfigFor(parsedConfig);
        }

        if (template.Config.Length == 0)
        {
            template.Config = "Release";
        }

        if ((parsedPlatform.Length > 0) && (template.Platform != BuildLayout.WebPlatform)
            && (template.Platform != BuildLayout.AndroidPlatform))
        {
            template.Platform = parsedPlatform;
        }

        template.Id = string.Concat(BuildLayout.TemplateIdPrefix, "-",
            template.Platform.ToLowerInvariant(), "-", template.Config.ToLowerInvariant(), "-",
            template.EngineVersion);
        template.Name = $"{template.Platform} {template.Config} {template.EngineVersion}";
        if (identity.Id?.Length > 0)
        {
            template.Id = identity.Id;
        }

        if (identity.Name?.Length > 0)
        {
            template.Name = identity.Name;
        }

        if (identity.Notes?.Length > 0)
        {
            template.Notes = identity.Notes;
        }

        if (!FileSystem.FileExists(IoPath.Join(playerDirectory, template.PlayerBinary)))
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        // The icon the template carries: an .svg given by path is copied in; otherwise the built-in
        // one named, or the platform's. Refused rather than shipping without the icon its maker
        // asked for.
        string wantedIcon = identity.Icon ?? string.Empty;
        bool customIcon = wantedIcon.EndsWith(".svg", StringComparison.Ordinal);
        string builtInIcon = customIcon
            ? string.Empty
            : TemplateIcons.BuiltInSvg((wantedIcon.Length == 0)
                ? TemplateIcons.DefaultName(template.Platform)
                : wantedIcon);
        if (customIcon && !FileSystem.FileExists(wantedIcon))
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        if (!customIcon && (builtInIcon.Length == 0))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        string bundleDirectory;
        if (mode == TemplateOutput.Install)
        {
            bundleDirectory = IoPath.Join(destinationRoot, template.Id);

            // Installing an id REPLACES its bundle: a sidecar the new build no longer has must not
            // linger and ship with every export made from it.
            if (FileSystem.DirectoryExists(bundleDirectory))
            {
                _ = FileSystem.RemoveDirectoryRecursive(bundleDirectory);
            }
        }
        else
        {
            bundleDirectory = destinationRoot;
        }

        if (!FileSystem.CreateDirectory(bundleDirectory))
        {
            return Result.Fail(ErrorCode.NotSupported);
        }

        if (!CopyFile(playerDirectory, template.PlayerBinary, bundleDirectory, template.PlayerBinary))
        {
            return Result.Fail(ErrorCode.Internal);
        }

        foreach (string sidecar in template.Sidecars)
        {
            if (!CopyFile(playerDirectory, sidecar, bundleDirectory, sidecar))
            {
                return Result.Fail(ErrorCode.Internal);
            }
        }

        Result carried = CarryPluginFiles(template,
            string.IsNullOrEmpty(identity.PluginsRoot) ? template.PackagesRoot : identity.PluginsRoot,
            bundleDirectory);
        if (carried.IsError)
        {
            return carried;
        }

        // Read and written whole: a copy over a longer icon must not keep its tail.
        List<byte> iconBytes = [];
        if (customIcon)
        {
            if (FileSystem.ReadFile(wantedIcon, iconBytes).IsError)
            {
                return Result.Fail(ErrorCode.NotFound);
            }
        }
        else
        {
            iconBytes.AddRange(Encoding.UTF8.GetBytes(builtInIcon));
        }

        if (FileSystem.WriteFile(IoPath.Join(bundleDirectory, TemplateIcons.IconFile),
            iconBytes.ToArray()).IsError)
        {
            return Result.Fail(ErrorCode.Internal);
        }

        template.Icon = TemplateIcons.IconFile;
        template.Directory = bundleDirectory;
        NativeFileSystem bundle = new NativeFileSystem(bundleDirectory);
        Result saved = SaveManifest(bundle, template);
        if (saved.IsError)
        {
            return saved;
        }

        id = template.Id;
        directory = bundleDirectory;
        return Result.Ok;
    }

    /// The plugins in a player's --plugins output, one `id|version` line each, appended. A line
    /// without the bar is not one (an older player, asked as ReadPlayerPlugins asks, prints its
    /// version instead).
    public static void ParsePlugins(string lines, List<TemplatePlugin> outPlugins)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(outPlugins);
        foreach (string raw in lines.Split('\n'))
        {
            string line = raw.Trim();
            int bar = line.IndexOf('|', StringComparison.Ordinal);
            if (bar <= 0)
            {
                continue;
            }

            outPlugins.Add(new TemplatePlugin
            {
                Id = line[..bar],
                Version = line[(bar + 1)..],
            });
        }
    }

    /// The plugins the player at `playerPath` links, appended: it is run for its --plugins, with
    /// --version after it, so a player from before the flag prints its version and lists nothing
    /// rather than starting a game. None for a player that does not run here.
    public static void ReadPlayerPlugins(string playerPath, List<TemplatePlugin> outPlugins)
    {
        ProcessResult result = new ProcessResult();
        Process.Run(playerPath, ["--plugins", "--version"], result);
        if (result.ExitCode == 0)
        {
            ParsePlugins(result.Output, outPlugins);
        }
    }

    /// The engine checkout's plugin packages a player in its build directory was built from:
    /// &lt;checkout&gt;/Code/Plugins.
    ///
    /// THE WALK IS TWO FOLDERS SHORTER than the Beef's, because the artifacts layout is
    /// `Bin/bin/&lt;Project&gt;/&lt;config&gt;` where the Beef's was `Code/build/&lt;Config&gt;_&lt;Platform&gt;/&lt;Project&gt;`:
    /// Bin is a sibling of Code rather than a folder inside it. Empty when there is none.
    public static string PackagesRootOf(string playerDirectory)
    {
        if (string.IsNullOrEmpty(playerDirectory))
        {
            return string.Empty;
        }

        string trimmed = playerDirectory.TrimEnd('/', '\\');
        string? current = trimmed;
        for (int i = 0; (i < 3) && (current != null); i++)
        {
            current = IoPath.GetDirectoryName(current);
        }

        if (string.IsNullOrEmpty(current))
        {
            return string.Empty;
        }

        string root = IoPath.Join(current, "Code", "Plugins");
        return FileSystem.DirectoryExists(root) ? root : string.Empty;
    }

    /// The package folder under `packagesRoot` whose Plugin.xml is plugin `id`'s.
    public static bool FindPackage(string packagesRoot, string id, out string directory)
    {
        directory = string.Empty;
        if (string.IsNullOrEmpty(packagesRoot))
        {
            return false;
        }

        List<string> names = [];
        _ = FileSystem.ListDirectory(packagesRoot, (name, isDirectory) =>
        {
            if (isDirectory)
            {
                names.Add(name.ToString());
            }
        });

        foreach (string name in names)
        {
            string candidate = IoPath.Join(packagesRoot, name);
            PluginManifest manifest = new PluginManifest();
            if (PluginManifest.Load(candidate, manifest).IsOk && (manifest.Id == id))
            {
                directory = candidate;
                return true;
            }
        }

        return false;
    }

    /// Installs a bundle from `sourceDirectory` into the templates root under its manifest's id.
    public static Result Import(string sourceDirectory, string templatesRoot, out string id)
    {
        id = string.Empty;
        NativeFileSystem source = new NativeFileSystem(sourceDirectory);
        ExportTemplate manifest = new ExportTemplate();
        if (LoadManifest(source, manifest).IsError || (manifest.Id.Length == 0))
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        // The id names the folder it lands in: one plain name, never a path out of the root.
        if (!Path.IsPlainComponent(manifest.Id))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        _ = FileSystem.CreateDirectory(templatesRoot);
        string destination = IoPath.Join(templatesRoot, manifest.Id);

        // As an install does, the bundle is replaced whole; unless it IS the source, a bundle
        // re-imported from where it is installed.
        if (FileSystem.DirectoryExists(destination) && !SameDirectory(sourceDirectory, destination))
        {
            _ = FileSystem.RemoveDirectoryRecursive(destination);
        }

        if (!CopyTree(sourceDirectory, destination))
        {
            return Result.Fail(ErrorCode.Internal);
        }

        id = manifest.Id;
        return Result.Ok;
    }

    /// Deletes an installed bundle: the folder whose template.xml names `templateId`, among the
    /// root's own folders. Never a path built from the id (which a bundle wrote), and the right
    /// folder when one was renamed by hand. NotFound when there is none.
    public static Result Remove(string templatesRoot, string templateId)
    {
        if (string.IsNullOrEmpty(templateId))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        NativeFileSystem root = new NativeFileSystem(templatesRoot);
        List<DirEntry> entries = [];
        if (root.Enumerate(string.Empty, entries).IsError)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        foreach (DirEntry entry in entries)
        {
            if (!entry.IsDirectory)
            {
                continue;
            }

            ExportTemplate manifest = new ExportTemplate();
            if (LoadManifest(root, manifest, IoPath.Join(entry.Name, ManifestFile)).IsError
                || (manifest.Id != templateId))
            {
                continue;
            }

            return FileSystem.RemoveDirectoryRecursive(IoPath.Join(templatesRoot, entry.Name))
                ? Result.Ok
                : Result.Fail(ErrorCode.Internal);
        }

        // Nothing to delete, so it was not there.
        return Result.Fail(ErrorCode.NotFound);
    }

    /// A file copied between directories; the caller's names.
    public static bool CopyFile(string sourceDirectory, string sourceName, string destinationDirectory,
        string destinationName)
    {
        string source = IoPath.Join(sourceDirectory, sourceName);
        List<byte> bytes = [];
        if (FileSystem.ReadFile(source, bytes).IsError)
        {
            return false;
        }

        string destination = IoPath.Join(destinationDirectory, destinationName);
        string? parent = IoPath.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(parent))
        {
            _ = FileSystem.CreateDirectory(parent);
        }

        if (FileSystem.WriteFile(destination, bytes.ToArray()).IsError)
        {
            return false;
        }

        // The bytes alone make a file nothing can run: a player copied into a template, and from
        // there into a dist, would not start. What was executable stays so.
        //
        // The Beef imported access() and chmod() for this; the framework answers both, and on
        // Windows there is no execute bit to carry.
        if (!OperatingSystem.IsWindows())
        {
            try
            {
                System.IO.UnixFileMode mode = System.IO.File.GetUnixFileMode(source);
                if ((mode & System.IO.UnixFileMode.UserExecute) != 0)
                {
                    System.IO.File.SetUnixFileMode(destination,
                        System.IO.UnixFileMode.UserRead | System.IO.UnixFileMode.UserWrite
                        | System.IO.UnixFileMode.UserExecute | System.IO.UnixFileMode.GroupRead
                        | System.IO.UnixFileMode.GroupExecute | System.IO.UnixFileMode.OtherRead
                        | System.IO.UnixFileMode.OtherExecute);
                }
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException
                or PlatformNotSupportedException)
            {
                // The copy stands; only its mode could not be carried.
            }
        }

        return true;
    }

    /// A directory tree copied, files overwritten.
    public static bool CopyTree(string source, string destination)
    {
        if (!FileSystem.CreateDirectory(destination))
        {
            return false;
        }

        bool ok = true;
        List<(string Name, bool IsDirectory)> entries = [];
        _ = FileSystem.ListDirectory(source, (name, isDirectory) =>
            entries.Add((name.ToString(), isDirectory)));
        foreach ((string Name, bool IsDirectory) entry in entries)
        {
            ok = entry.IsDirectory
                ? CopyTree(IoPath.Join(source, entry.Name), IoPath.Join(destination, entry.Name)) && ok
                : CopyFile(source, entry.Name, destination, entry.Name) && ok;
        }

        return ok;
    }

    private static void HostPlugins(string playerPath, List<TemplatePlugin> outPlugins)
    {
        if (!FileSystem.TryStat(playerPath, out _, out long ticks))
        {
            return;
        }

        lock (HostPluginsLock)
        {
            if ((s_hostPluginsPlayer != playerPath) || (s_hostPluginsTicks != ticks))
            {
                HostPluginCache.Clear();
                ReadPlayerPlugins(playerPath, HostPluginCache);
                s_hostPluginsPlayer = playerPath;
                s_hostPluginsTicks = ticks;
            }

            foreach (TemplatePlugin plugin in HostPluginCache)
            {
                outPlugins.Add(new TemplatePlugin
                {
                    Id = plugin.Id,
                    Version = plugin.Version,
                });
            }
        }
    }

    /// Copies each of `template`'s plugins' Plugin.xml and its deploy files for the template's
    /// platform from its package under `packagesRoot` into `bundleDirectory`/plugins/&lt;id&gt;/, so an
    /// export has them with no engine checkout. A plugin with no package there is warned about and
    /// carries nothing; a deploy file its manifest names that is not there fails.
    private static Result CarryPluginFiles(ExportTemplate template, string packagesRoot,
        string bundleDirectory)
    {
        foreach (TemplatePlugin plugin in template.Plugins)
        {
            if (!FindPackage(packagesRoot, plugin.Id, out string package))
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Template: the player links plugin '{plugin.Id}', whose package is not under '{packagesRoot}': its files are not carried");
                continue;
            }

            string pluginsDirectory = IoPath.Join(bundleDirectory, PluginsDirectory);
            string into = IoPath.Join(pluginsDirectory, plugin.Id);
            _ = FileSystem.CreateDirectory(pluginsDirectory);
            _ = FileSystem.CreateDirectory(into);
            if (!CopyFile(package, PluginManifest.FileName, into, PluginManifest.FileName))
            {
                return Result.Fail(ErrorCode.Internal);
            }

            PluginManifest manifest = new PluginManifest();
            if (PluginManifest.Load(package, manifest).IsError)
            {
                return Result.Fail(ErrorCode.Internal);
            }

            PluginPlatform? platform = manifest.FindPlatform(template.Platform);
            if (platform == null)
            {
                continue;
            }

            foreach (string file in platform.Deploy)
            {
                if (!CopyFile(package, file, into, file))
                {
                    GlobalLogger.Log(LogLevel.Error,
                        $"Template: plugin '{plugin.Id}' deploys '{file}' on {template.Platform}, which its package lacks");
                    return Result.Fail(ErrorCode.NotFound);
                }
            }
        }

        return Result.Ok;
    }

    private static bool SameDirectory(string a, string b)
    {
        string fullA = IoPath.GetFullPath(a).TrimEnd('/', '\\');
        string fullB = IoPath.GetFullPath(b).TrimEnd('/', '\\');
        return fullA == fullB;
    }
}
