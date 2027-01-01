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
public readonly record struct PlayerBehaviorClass(string FullName);

/// The player an export publishes: a project generated for the export, under
/// &lt;project&gt;/.cache/export/&lt;platform&gt;/, that compiles the game in.
///
/// It names the engine as the game's own projects do: the platform's startup and the official
/// plugins' Engine parts by package, at the version the project pins (DiligentVersion). It sits
/// under the project, so the project's build settings apply to it, and inside an engine checkout
/// the project's DiligentFromSource turns those packages into the checkout's projects, as it does
/// for the game. The project's own parts are referenced by path.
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
/// emscripten's link, with the settings and the page the web player's browser/ files give (the
/// package's build files, or imported from the checkout when the engine is its source). Its
/// publish makes the site, in wwwroot/ under the output.
///
/// The Android player is one shared library, libmain.so, compiled ahead of time for linux-bionic
/// with the Android NDK, its native archives linked in, with the build the Android player's
/// android/ files give (from its package or the checkout, as the web's). Its entry is native:
/// SDL's activity calls the library's DiligentMain. Its publish puts the app's Gradle project
/// beside the library, in android-app/.
public static class PlayerProject
{
    /// Where the generated players go, under the project.
    public const string ExportDir = ".cache/export";

    /// The startup a desktop player's Main calls, its package, and its project relative to the
    /// checkout's Code/.
    public const string DesktopStartupCall = "Diligent.Player.DesktopMain.DesktopPlayerMain.Run";

    public const string DesktopStartupPackage = "Diligent.Player.DesktopMain";

    public const string DesktopStartupProject =
        "Player/Diligent.Player.DesktopMain/Diligent.Player.DesktopMain.csproj";

    /// The web player's startup, package and project, relative to the checkout's Code/ as the
    /// desktop's.
    public const string WebStartupCall = "Diligent.Player.Web.WebPlayerMain.Run";

    public const string WebStartupPackage = "Diligent.Player.Web";

    public const string WebStartupProject = "Player/Diligent.Player.Web/Diligent.Player.Web.csproj";

    /// The web platform's tag.
    public const string WebPlatform = "Web";

    /// The Android player's startup, package and project, relative to the checkout's Code/.
    public const string AndroidStartupCall = "Diligent.Player.Android.AndroidPlayerMain.Run";

    public const string AndroidStartupPackage = "Diligent.Player.Android";

    public const string AndroidStartupProject =
        "Player/Diligent.Player.Android/Diligent.Player.Android.csproj";

    /// The Android platform's tag.
    public const string AndroidPlatform = "Android64";

    /// The folder an Android player's publish puts the app's Gradle project in, under the output.
    public const string AndroidAppFolder = "android-app";

    /// The library an Android player's publish makes, which the app carries under this name.
    public const string AndroidLibrary = "libmain.so";

    /// The desktop an Android player is published on: NativeAOT compiles for the operating system
    /// it runs on, and the NDK named is its Linux build.
    public const string AndroidHost = "Linux64";

    /// The folder a web player's publish puts its site in, under the publish output.
    public const string WebSiteFolder = "wwwroot";

    /// The generated player's folder for `platform`.
    public static string Directory(string projectDirectory, string platform) =>
        IoPath.Join(projectDirectory, ExportDir, platform);

    /// The .NET runtime a platform's player is published for; empty for a platform this does not
    /// publish.
    public static string RuntimeIdentifier(string platform) => platform switch
    {
        "Linux64" => "linux-x64",
        "Win64" => "win-x64",
        WebPlatform => "browser-wasm",
        AndroidPlatform => "linux-bionic-arm64",
        _ => string.Empty,
    };

    /// Whether an export for `platform` publishes its player here: a desktop platform's on that
    /// platform, since NativeAOT compiles for the operating system it runs on, the web's from any
    /// desktop, and Android's from Linux.
    public static bool Publishes(string platform) => Publishes(platform, PluginHost.HostPlatform);

    /// Whether an export for `platform` publishes its player on a `host` desktop.
    public static bool Publishes(string platform, string host) =>
        (RuntimeIdentifier(platform).Length != 0)
        && ((platform == host) || (platform == WebPlatform)
            || ((platform == AndroidPlatform) && (host == AndroidHost)));

    /// Writes the player for `platform` and answers its project file. `assemblyName` is the
    /// player's own (the dist's executable is named after it); `classes` the game's behaviour
    /// classes; `checkout` the engine checkout whose official plugins the project may enable.
    /// Refused, with why in `error`, for a platform it cannot publish or a problem with a package.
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

        List<ProjectPackage> packages = [];
        List<string> problems = [];
        ProjectPackages.Packages(projectDirectory, settings, packages, problems);
        if (problems.Count > 0)
        {
            error = problems[0];
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        // The official plugins' Engine parts by package: each packs under its project's name.
        List<string> pluginParts = [];
        EngineCheckout.PluginParts(checkout, settings, pluginParts, platform);
        List<string> enginePackages = pluginParts.ConvertAll(AssemblyOf);
        List<string> gameParts = [];
        ProjectPackages.PartProjects(packages, HostRole.Player, gameParts);

        bool web = platform == WebPlatform;
        bool android = platform == AndroidPlatform;
        string folder = IoPath.Join(Directory(projectDirectory, platform), assemblyName);
        projectFile = IoPath.Join(folder, $"{assemblyName}.csproj");
        string text = web
            ? WebProjectText(assemblyName, enginePackages, gameParts)
            : android
                ? AndroidProjectText(assemblyName, enginePackages, gameParts)
                : ProjectText(assemblyName, enginePackages, gameParts);
        string startupCall = web ? WebStartupCall : android ? AndroidStartupCall : DesktopStartupCall;
        List<string> parts = [.. enginePackages, .. gameParts];
        if (!WriteIfChanged(projectFile, text)
            || !WriteIfChanged(IoPath.Join(folder, "Directory.Build.props"), BuildPropsText)
            || !WriteIfChanged(IoPath.Join(folder, "Directory.Build.targets"), BuildTargetsText)
            || !WriteIfChanged(IoPath.Join(folder, "Program.cs"),
                ProgramText(startupCall, parts, classes, loadPartsAlways: web,
                    nativeEntry: android)))
        {
            error = $"could not write the player in '{folder}'";
            return Result.Fail(ErrorCode.Internal);
        }

        return Result.Ok;
    }

    /// The generated player's build settings, beside its project. The project's own settings come
    /// first: a Directory.Build file here ends MSBuild's walk up, so each continues it to the
    /// project's. Then what a project made without the game template lacks: the engine as the
    /// checkout's source when the project is in one, as the template decides, and otherwise a
    /// plain refusal when it pins no engine version for the packages.
    public const string BuildPropsText = """
        <Project>

          <!-- The project's own settings, then the template's default where it sets none. -->
          <PropertyGroup>
            <_DiligentProjectProps>$([MSBuild]::GetPathOfFileAbove('Directory.Build.props', '$(MSBuildThisFileDirectory)..'))</_DiligentProjectProps>
          </PropertyGroup>
          <Import Project="$(_DiligentProjectProps)" Condition="'$(_DiligentProjectProps)' != ''" />

          <PropertyGroup>
            <DiligentRoot Condition="'$(DiligentRoot)' == ''">$([MSBuild]::GetDirectoryNameOfFileAbove('$(MSBuildThisFileDirectory)', 'Code/DiligentEngine.slnx'))</DiligentRoot>
            <DiligentFromSource Condition="'$(DiligentFromSource)' == '' and '$(DiligentRoot)' != ''">true</DiligentFromSource>
          </PropertyGroup>

        </Project>

        """;

    public const string BuildTargetsText = """
        <Project>

          <!-- The project's own targets, then the engine from source where they did not bring it. -->
          <PropertyGroup>
            <_DiligentProjectTargets>$([MSBuild]::GetPathOfFileAbove('Directory.Build.targets', '$(MSBuildThisFileDirectory)..'))</_DiligentProjectTargets>
          </PropertyGroup>
          <Import Project="$(_DiligentProjectTargets)" Condition="'$(_DiligentProjectTargets)' != ''" />
          <Import Project="$(DiligentRoot)/Code/Packages/Diligent.FromSource.targets"
                  Condition="'$(DiligentFromSource)' == 'true' and '$(_DiligentSourceRoot)' == ''" />

          <Target Name="DiligentPlayerNeedsAnEngineVersion" BeforeTargets="CollectPackageReferences"
                  Condition="'$(DiligentFromSource)' != 'true' and '$(DiligentVersion)' == ''">
            <Error Text="The project pins no engine version: set DiligentVersion in its Directory.Packages.props, as the game template does." />
          </Target>

        </Project>

        """;

    /// The desktop player's project: the startup and the official plugins' parts by package, the
    /// project's own parts by path, every part a trimming root, NativeAOT for Release, and neither
    /// symbols nor documentation copied beside it.
    public static string ProjectText(string assemblyName, IReadOnlyList<string> enginePackages,
        IReadOnlyList<string> gameParts)
    {
        ArgumentNullException.ThrowIfNull(enginePackages);
        ArgumentNullException.ThrowIfNull(gameParts);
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
        AppendReferences(text, DesktopStartupPackage, enginePackages, gameParts);
        _ = text.Append("</Project>\n");
        return text.ToString();
    }

    /// The web player's project: a browser build with the web player's settings and page, which
    /// its package's build files bring; when the engine is the checkout's source there is no
    /// package, so the same files are imported from the checkout. The references and trimming
    /// roots are the desktop's.
    public static string WebProjectText(string assemblyName, IReadOnlyList<string> enginePackages,
        IReadOnlyList<string> gameParts)
    {
        ArgumentNullException.ThrowIfNull(enginePackages);
        ArgumentNullException.ThrowIfNull(gameParts);
        string fromSource = "'$(DiligentFromSource)' == 'true'";
        string build = $"$(DiligentRoot)/Code/{IoPath.GetDirectoryName(WebStartupProject)!.Replace('\\', '/')}/browser/{WebStartupPackage}";
        StringBuilder text = new StringBuilder();
        _ = text.Append("<Project Sdk=\"Microsoft.NET.Sdk.WebAssembly\">\n\n");
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "  <Import Project=\"{0}.props\" Condition=\"{1}\" />\n\n", build, fromSource);
        _ = text.Append("  <PropertyGroup>\n");
        _ = text.Append("    <TargetFramework>net11.0</TargetFramework>\n");
        _ = text.Append("    <OutputType>Exe</OutputType>\n");
        _ = text.Append("    <Nullable>enable</Nullable>\n");
        _ = text.Append("    <ImplicitUsings>disable</ImplicitUsings>\n");
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "    <AssemblyName>{0}</AssemblyName>\n", assemblyName);
        _ = text.Append("    <DebugType>none</DebugType>\n");
        _ = text.Append("    <DiligentPlayerPage>true</DiligentPlayerPage>\n");
        _ = text.Append("  </PropertyGroup>\n\n");
        AppendReferences(text, WebStartupPackage, enginePackages, gameParts);
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "  <Import Project=\"{0}.targets\" Condition=\"{1}\" />\n\n", build, fromSource);
        _ = text.Append("</Project>\n");
        return text.ToString();
    }

    /// The Android player's project: a library, the native one its build files make of it, with
    /// the Android player's settings and link, which its package's build files bring; when the
    /// engine is the checkout's source there is no package, so the same files are imported from the
    /// checkout. The references and trimming roots are the desktop's.
    public static string AndroidProjectText(string assemblyName,
        IReadOnlyList<string> enginePackages, IReadOnlyList<string> gameParts)
    {
        ArgumentNullException.ThrowIfNull(enginePackages);
        ArgumentNullException.ThrowIfNull(gameParts);
        string fromSource = "'$(DiligentFromSource)' == 'true'";
        string build = $"$(DiligentRoot)/Code/{IoPath.GetDirectoryName(AndroidStartupProject)!.Replace('\\', '/')}/android/{AndroidStartupPackage}";
        StringBuilder text = new StringBuilder();
        _ = text.Append("<Project Sdk=\"Microsoft.NET.Sdk\">\n\n");
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "  <Import Project=\"{0}.props\" Condition=\"{1}\" />\n\n", build, fromSource);
        _ = text.Append("  <PropertyGroup>\n");
        _ = text.Append("    <TargetFramework>net11.0</TargetFramework>\n");
        _ = text.Append("    <OutputType>Library</OutputType>\n");
        _ = text.Append("    <Nullable>enable</Nullable>\n");
        _ = text.Append("    <ImplicitUsings>disable</ImplicitUsings>\n");
        _ = text.Append("    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>\n");
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "    <AssemblyName>{0}</AssemblyName>\n", assemblyName);
        _ = text.Append("    <PublishDocumentationFiles>false</PublishDocumentationFiles>\n");
        _ = text.Append(
            "    <PublishReferencesDocumentationFiles>false</PublishReferencesDocumentationFiles>\n");
        _ = text.Append(
            "    <AllowedReferenceRelatedFileExtensions>.dll.config</AllowedReferenceRelatedFileExtensions>\n");
        _ = text.Append("  </PropertyGroup>\n\n");
        AppendReferences(text, AndroidStartupPackage, enginePackages, gameParts);
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "  <Import Project=\"{0}.targets\" Condition=\"{1}\" />\n\n", build, fromSource);
        _ = text.Append("</Project>\n");
        return text.ToString();
    }

    /// The startup and the official plugins' parts by package at the project's engine version, the
    /// project's own parts by path, and every part a trimming root: with every project they
    /// reference, however deep, since a game's own library read by reflection (its cards' properties,
    /// say) is trimmed to nothing otherwise, and without a word under NativeAOT.
    private static void AppendReferences(StringBuilder text, string startupPackage,
        IReadOnlyList<string> enginePackages, IReadOnlyList<string> gameParts)
    {
        _ = text.Append("  <ItemGroup>\n");
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "    <PackageReference Include=\"{0}\" Version=\"$(DiligentVersion)\" />\n",
            startupPackage);
        foreach (string package in enginePackages)
        {
            _ = text.AppendFormat(CultureInfo.InvariantCulture,
                "    <PackageReference Include=\"{0}\" Version=\"$(DiligentVersion)\" />\n",
                package);
        }

        foreach (string part in gameParts)
        {
            _ = text.AppendFormat(CultureInfo.InvariantCulture,
                "    <ProjectReference Include=\"{0}\" />\n", part);
        }

        _ = text.Append("  </ItemGroup>\n\n");
        _ = text.Append("  <ItemGroup>\n");
        foreach (string package in enginePackages)
        {
            _ = text.AppendFormat(CultureInfo.InvariantCulture,
                "    <TrimmerRootAssembly Include=\"{0}\" />\n", package);
        }

        foreach (string part in gameParts)
        {
            _ = text.AppendFormat(CultureInfo.InvariantCulture,
                "    <TrimmerRootAssembly Include=\"{0}\" />\n", AssemblyOf(part));
        }

        _ = text.Append("  </ItemGroup>\n\n");
        _ = text.Append(RootProjectReferencesTarget);
    }

    /// Roots each assembly a project reference resolved to, the parts' own references included,
    /// once references are resolved and before the trimmer or the AOT compiler reads the roots. An
    /// engine project is not among them: built from a checkout, the engine's packages are project
    /// references under DiligentRoot, and the engine trims as it does from packages.
    public const string RootProjectReferencesTarget =
        "  <Target Name=\"RootProjectReferences\" AfterTargets=\"ResolveReferences\">\n"
        + "    <ItemGroup>\n"
        + "      <_GameProjectReference Include=\"@(ReferencePath)\" "
        + "Condition=\"'%(ReferencePath.ReferenceSourceTarget)' == 'ProjectReference'\" />\n"
        + "      <_GameProjectReference Remove=\"@(_GameProjectReference)\" "
        + "Condition=\"'$(DiligentRoot)' != '' and $([System.IO.Path]::GetFullPath('%(_GameProjectReference.MSBuildSourceProjectFile)').StartsWith($([System.IO.Path]::GetFullPath('$(DiligentRoot)/Code/'))))\" />\n"
        + "      <TrimmerRootAssembly Include=\"@(_GameProjectReference->'%(Filename)')\" />\n"
        + "    </ItemGroup>\n"
        + "  </Target>\n\n";

    /// The player's Main, in the global namespace, where a game's own classes are: a namespace
    /// named after the game would collide with a class of that name. `loadPartsAlways` for a
    /// runtime that never runs a module's initializer before its assembly loads (the web's Mono);
    /// else the parts load by name only under the JIT. `nativeEntry` for a player that is a native
    /// library (Android's): its entry is DiligentMain, which the native code calls, and which hands
    /// its arguments to Main through the Android startup.
    public static string ProgramText(string startupCall, IReadOnlyList<string> parts,
        IReadOnlyList<PlayerBehaviorClass> classes, bool loadPartsAlways = false,
        bool nativeEntry = false)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(classes);
        StringBuilder text = new StringBuilder();
        _ = text.Append("internal static class GeneratedPlayer\n{\n");
        if (nativeEntry)
        {
            _ = text.Append("    [System.Runtime.InteropServices.UnmanagedCallersOnly(EntryPoint = \"DiligentMain\")]\n");
            _ = text.Append("    private static unsafe int NativeMain(int argc, byte** argv) =>\n");
            _ = text.Append("        Diligent.Player.Android.AndroidPlayerMain.Enter(argc, argv, &Main);\n\n");
        }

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
                "        Diligent.Behavior.BehaviorRegistry.Shared.Register<global::{0}>(\"{0}\");\n",
                behavior.FullName.Replace('+', '.'));
        }

        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "        return {0}(args);\n    }}\n}}\n", startupCall);
        return text.ToString();
    }

    /// A part's assembly: its project's name, or a package id as it is.
    private static string AssemblyOf(string part) =>
        part.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
            ? IoPath.GetFileNameWithoutExtension(part)
            : part;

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
