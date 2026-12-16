using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Engine.Project;
using Diligent.Runtime;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

/// One behaviour class a generated player registers: the name the engine knows it by and its full
/// type name, as the cook's description of the game's code gives them.
public readonly record struct PlayerBehaviorClass(string ClassName, string FullName);

/// The player an export publishes: a project generated for the export, under
/// &lt;project&gt;/.cache/export/&lt;platform&gt;/, that compiles the game in.
///
/// Its Main is one call into the platform's startup, after two things only the generated project
/// can know. Each part it links registers itself from a module initializer: NativeAOT runs every
/// compiled module's initializer at startup, but under the JIT a module's runs only when its
/// assembly loads, so there the parts are loaded by name. And each of the game's behaviour classes
/// is registered by name, by its type: nothing else registers them in a player, where the editor
/// finds them by looking through the code it loaded, and naming the type keeps it through
/// trimming without reflection.
///
/// On the desktop a Release publish is NativeAOT, a Debug one framework-dependent and quick. The
/// project says so itself: given on the command line, the property would reach every project the
/// publish builds, the engine's source generator among them, and fail there. The parts' assemblies
/// are trimming roots, so their initializers are kept.
///
/// The web player is a browser build: the WebAssembly SDK, Mono compiled ahead of time and
/// emscripten's link, with the settings the web player's browser/ files give and its page
/// (wwwroot/) copied beside the project. Its publish makes the site, in wwwroot/ under the output.
public static class PlayerProject
{
    /// Where the generated players go, under the project.
    public const string ExportDir = ".cache/export";

    /// The startup a desktop player's Main calls, and its project relative to the checkout's Code/.
    public const string DesktopStartupCall = "Diligent.Player.DesktopMain.DesktopPlayerMain.Run";

    public const string DesktopStartupProject =
        "Player/Diligent.Player.DesktopMain/Diligent.Player.DesktopMain.csproj";

    /// The web player's startup and project, relative to the checkout's Code/ as the desktop's.
    public const string WebStartupCall = "Diligent.Player.Web.WebPlayerMain.Run";

    public const string WebStartupProject = "Player/Diligent.Player.Web/Diligent.Player.Web.csproj";

    /// The web platform's tag.
    public const string WebPlatform = "Web";

    /// The folder a web player's publish puts its site in, under the publish output.
    public const string WebSiteFolder = "wwwroot";

    /// The generated player's folder for `platform`.
    public static string Directory(string projectDirectory, string platform) =>
        IoPath.Join(projectDirectory, ExportDir, platform);

    /// The .NET runtime a platform's player is published for; empty for a platform this does not
    /// publish yet (Android, whose player is built differently).
    public static string RuntimeIdentifier(string platform) => platform switch
    {
        "Linux64" => "linux-x64",
        "Win64" => "win-x64",
        WebPlatform => "browser-wasm",
        _ => string.Empty,
    };

    /// Whether an export for `platform` publishes its player here: a desktop platform's on that
    /// platform, since NativeAOT compiles for the operating system it runs on, and the web's from
    /// any desktop.
    public static bool Publishes(string platform) => Publishes(platform, PluginHost.HostPlatform);

    /// Whether an export for `platform` publishes its player on a `host` desktop.
    public static bool Publishes(string platform, string host) =>
        (RuntimeIdentifier(platform).Length != 0)
        && ((platform == host) || (platform == WebPlatform));

    /// Writes the player for `platform` and answers its project file. `assemblyName` is the
    /// player's own (the dist's executable is named after it); `classes` the game's behaviour
    /// classes. Refused, with why in `error`, for a platform it cannot publish, a problem with a
    /// package, or a checkout without the startup.
    public static Result Generate(string projectDirectory, ProjectSettings settings, string checkout,
        string platform, string assemblyName, IReadOnlyList<PlayerBehaviorClass> classes,
        out string projectFile, out string error)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(classes);
        projectFile = string.Empty;
        error = string.Empty;
        if (RuntimeIdentifier(platform).Length == 0)
        {
            error = $"no player is published for '{platform}'";
            return Result.Fail(ErrorCode.NotSupported);
        }

        bool web = platform == WebPlatform;
        string code = IoPath.Join(checkout, "Code");
        string startup = IoPath.Join(code, web ? WebStartupProject : DesktopStartupProject);
        if (!FileSystem.FileExists(startup))
        {
            error = $"no player startup in '{code}'";
            return Result.Fail(ErrorCode.NotFound);
        }

        List<ProjectPackage> packages = [];
        List<string> problems = [];
        ProjectPackages.Packages(projectDirectory, settings, packages, problems);
        if (problems.Count > 0)
        {
            error = problems[0];
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        List<string> parts = [];
        EngineCheckout.PluginParts(checkout, settings, parts, platform);
        ProjectPackages.PartProjects(packages, HostRole.Player, parts);

        string folder = IoPath.Join(Directory(projectDirectory, platform), assemblyName);
        projectFile = IoPath.Join(folder, $"{assemblyName}.csproj");
        string text = web
            ? WebProjectText(assemblyName, startup, parts)
            : ProjectText(assemblyName, startup, parts);
        if (!WriteIfChanged(projectFile, text)
            || !WriteIfChanged(IoPath.Join(folder, "Program.cs"),
                ProgramText(web ? WebStartupCall : DesktopStartupCall, parts, classes,
                    loadPartsAlways: web))
            || (web && !WritePage(checkout, IoPath.Join(folder, WebSiteFolder), out error)))
        {
            if (error.Length == 0)
            {
                error = $"could not write the player in '{folder}'";
            }

            return Result.Fail(ErrorCode.Internal);
        }

        return Result.Ok;
    }

    /// The files of the web player's page, from its project's wwwroot/, and the engine's logo its
    /// loading card shows.
    private static bool WritePage(string checkout, string siteFolder, out string error)
    {
        error = string.Empty;
        string page = IoPath.Join(checkout, "Code", IoPath.GetDirectoryName(WebStartupProject)!,
            WebSiteFolder);
        List<string> sources = [];
        _ = FileSystem.ListDirectory(page, (name, isDirectory) =>
        {
            if (!isDirectory)
            {
                sources.Add(IoPath.Join(page, name.ToString()));
            }
        });

        sources.Add(IoPath.Join(checkout, "Data", "Branding", BuildLayout.WebLogoName));
        foreach (string source in sources)
        {
            List<byte> content = [];
            if (FileSystem.ReadFile(source, content).IsError
                || !WriteIfChanged(IoPath.Join(siteFolder, IoPath.GetFileName(source)),
                    Encoding.UTF8.GetString(content.ToArray())))
            {
                error = $"could not copy the web page's '{IoPath.GetFileName(source)}'";
                return false;
            }
        }

        return true;
    }

    /// The player's project: the startup and every part by path, the parts as trimming roots,
    /// NativeAOT for Release, and neither symbols nor documentation copied beside it.
    public static string ProjectText(string assemblyName, string startupProject,
        IReadOnlyList<string> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        StringBuilder text = new StringBuilder();
        _ = text.Append("<Project Sdk=\"Microsoft.NET.Sdk\">\n\n");
        _ = text.Append("  <PropertyGroup>\n");
        _ = text.Append("    <TargetFramework>net11.0</TargetFramework>\n");
        _ = text.Append("    <OutputType>Exe</OutputType>\n");
        _ = text.Append("    <Nullable>enable</Nullable>\n");
        _ = text.Append("    <ImplicitUsings>disable</ImplicitUsings>\n");
        _ = text.Append("    <InvariantGlobalization>true</InvariantGlobalization>\n");
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "    <AssemblyName>{0}</AssemblyName>\n", assemblyName);
        _ = text.Append(
            "    <PublishAot Condition=\"'$(Configuration)' == 'Release'\">true</PublishAot>\n");
        _ = text.Append("    <PublishDocumentationFiles>false</PublishDocumentationFiles>\n");
        _ = text.Append(
            "    <PublishReferencesDocumentationFiles>false</PublishReferencesDocumentationFiles>\n");
        _ = text.Append(
            "    <AllowedReferenceRelatedFileExtensions>.dll.config</AllowedReferenceRelatedFileExtensions>\n");
        _ = text.Append("    <DebugType>none</DebugType>\n");
        _ = text.Append("  </PropertyGroup>\n\n");
        AppendReferences(text, startupProject, parts);
        _ = text.Append("</Project>\n");
        return text.ToString();
    }

    /// The web player's project: a browser build with the web player's settings (its browser/
    /// props and targets, which gather the native code the references need for the link), the
    /// startup and every part by path, the parts as trimming roots.
    public static string WebProjectText(string assemblyName, string startupProject,
        IReadOnlyList<string> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        // Beside the startup's project, with its separators: MSBuild takes either.
        int slash = startupProject.LastIndexOfAny(['/', '\\']);
        string build = $"{startupProject[..(slash + 1)]}browser/{IoPath.GetFileNameWithoutExtension(startupProject)}";
        StringBuilder text = new StringBuilder();
        _ = text.Append("<Project Sdk=\"Microsoft.NET.Sdk.WebAssembly\">\n\n");
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "  <Import Project=\"{0}.props\" />\n\n", build);
        _ = text.Append("  <PropertyGroup>\n");
        _ = text.Append("    <TargetFramework>net11.0</TargetFramework>\n");
        _ = text.Append("    <OutputType>Exe</OutputType>\n");
        _ = text.Append("    <Nullable>enable</Nullable>\n");
        _ = text.Append("    <ImplicitUsings>disable</ImplicitUsings>\n");
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "    <AssemblyName>{0}</AssemblyName>\n", assemblyName);
        _ = text.Append("    <DebugType>none</DebugType>\n");
        _ = text.Append("  </PropertyGroup>\n\n");
        AppendReferences(text, startupProject, parts);
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "  <Import Project=\"{0}.targets\" />\n\n", build);
        _ = text.Append("</Project>\n");
        return text.ToString();
    }

    /// The startup and every part by path, and the parts as trimming roots.
    private static void AppendReferences(StringBuilder text, string startupProject,
        IReadOnlyList<string> parts)
    {
        _ = text.Append("  <ItemGroup>\n");
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "    <ProjectReference Include=\"{0}\" />\n", startupProject);
        foreach (string part in parts)
        {
            _ = text.AppendFormat(CultureInfo.InvariantCulture,
                "    <ProjectReference Include=\"{0}\" />\n", part);
        }

        _ = text.Append("  </ItemGroup>\n\n");
        _ = text.Append("  <ItemGroup>\n");
        foreach (string part in parts)
        {
            _ = text.AppendFormat(CultureInfo.InvariantCulture,
                "    <TrimmerRootAssembly Include=\"{0}\" />\n", AssemblyOf(part));
        }

        _ = text.Append("  </ItemGroup>\n\n");
    }

    /// The player's Main, in the global namespace, where a game's own classes are: a namespace
    /// named after the game would collide with a class of that name. `loadPartsAlways` for a
    /// runtime that never runs a module's initializer before its assembly loads (the web's Mono);
    /// else the parts load by name only under the JIT.
    public static string ProgramText(string startupCall, IReadOnlyList<string> parts,
        IReadOnlyList<PlayerBehaviorClass> classes, bool loadPartsAlways = false)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(classes);
        StringBuilder text = new StringBuilder();
        _ = text.Append("internal static class GeneratedPlayer\n{\n");
        _ = text.Append("    private static int Main(string[] args)\n    {\n");
        if (parts.Count > 0)
        {
            string indent = "        ";
            if (loadPartsAlways)
            {
                _ = text.Append("        // A part's module initializer runs only when its assembly loads, so they load by name.\n");
            }
            else
            {
                _ = text.Append("        // Under NativeAOT every compiled module's initializer runs at startup; under the\n");
                _ = text.Append("        // JIT a part's runs only when its assembly loads, so there they load by name.\n");
                _ = text.Append("        if (System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported)\n");
                _ = text.Append("        {\n");
                indent = "            ";
            }

            foreach (string part in parts)
            {
                _ = text.AppendFormat(CultureInfo.InvariantCulture,
                    "{0}System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(System.Reflection.Assembly.Load(\"{1}\").ManifestModule.ModuleHandle);\n",
                    indent, AssemblyOf(part));
            }

            _ = text.Append(loadPartsAlways ? "\n" : "        }\n\n");
        }

        foreach (PlayerBehaviorClass behavior in classes)
        {
            _ = text.AppendFormat(CultureInfo.InvariantCulture,
                "        Diligent.Behavior.BehaviorRegistry.Shared.Register<global::{0}>(\"{1}\");\n",
                behavior.FullName.Replace('+', '.'), behavior.ClassName);
        }

        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "        return {0}(args);\n    }}\n}}\n", startupCall);
        return text.ToString();
    }

    /// A part's assembly: its project's name.
    private static string AssemblyOf(string projectFile) =>
        IoPath.GetFileNameWithoutExtension(projectFile);

    /// Writes `text` unless the file holds it already, making the folders on the way.
    private static bool WriteIfChanged(string path, string text)
    {
        List<byte> existing = [];
        if (FileSystem.ReadFile(path, existing).IsOk
            && (Encoding.UTF8.GetString(existing.ToArray()) == text))
        {
            return true;
        }

        string? parent = IoPath.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(parent) && !MakeDirectories(parent))
        {
            return false;
        }

        return FileSystem.WriteFile(path, Encoding.UTF8.GetBytes(text)).IsOk;
    }

    private static bool MakeDirectories(string directory)
    {
        if (string.IsNullOrEmpty(directory) || FileSystem.DirectoryExists(directory))
        {
            return true;
        }

        string? parent = IoPath.GetDirectoryName(directory);
        if (!string.IsNullOrEmpty(parent) && !MakeDirectories(parent))
        {
            return false;
        }

        return FileSystem.CreateDirectory(directory) || FileSystem.DirectoryExists(directory);
    }
}
