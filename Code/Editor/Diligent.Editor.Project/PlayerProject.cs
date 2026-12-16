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
/// A Release publish is NativeAOT, a Debug one framework-dependent and quick. The project says so
/// itself: given on the command line, the property would reach every project the publish builds,
/// the engine's source generator among them, and fail there. The parts' assemblies are trimming
/// roots, so their initializers are kept.
public static class PlayerProject
{
    /// Where the generated players go, under the project.
    public const string ExportDir = ".cache/export";

    /// The startup a desktop player's Main calls, and its project relative to the checkout's Code/.
    public const string DesktopStartupCall = "Diligent.Player.DesktopMain.DesktopPlayerMain.Run";

    public const string DesktopStartupProject =
        "Player/Diligent.Player.DesktopMain/Diligent.Player.DesktopMain.csproj";

    /// The generated player's folder for `platform`.
    public static string Directory(string projectDirectory, string platform) =>
        IoPath.Join(projectDirectory, ExportDir, platform);

    /// The .NET runtime a platform's player is published for; empty for a platform this does not
    /// publish yet (the web and Android, whose players are built differently).
    public static string RuntimeIdentifier(string platform) => platform switch
    {
        "Linux64" => "linux-x64",
        "Win64" => "win-x64",
        _ => string.Empty,
    };

    /// Whether an export for `platform` publishes its player here: a desktop platform's, on that
    /// platform, since NativeAOT compiles for the operating system it runs on.
    public static bool Publishes(string platform) =>
        (RuntimeIdentifier(platform).Length != 0) && (platform == PluginHost.HostPlatform);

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

        string code = IoPath.Join(checkout, "Code");
        string startup = IoPath.Join(code, DesktopStartupProject);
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
        ProjectBuild.EnginePluginParts(checkout, settings, parts, platform);
        ProjectPackages.PartProjects(packages, HostRole.Player, parts);

        string folder = IoPath.Join(Directory(projectDirectory, platform), assemblyName);
        projectFile = IoPath.Join(folder, $"{assemblyName}.csproj");
        if (!ProjectBuild.WriteIfChanged(projectFile, ProjectText(assemblyName, startup, parts))
            || !ProjectBuild.WriteIfChanged(IoPath.Join(folder, "Program.cs"),
                ProgramText(DesktopStartupCall, parts, classes)))
        {
            error = $"could not write the player in '{folder}'";
            return Result.Fail(ErrorCode.Internal);
        }

        return Result.Ok;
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
        _ = text.Append("</Project>\n");
        return text.ToString();
    }

    /// The player's Main, in the global namespace, where a game's own classes are: a namespace
    /// named after the game would collide with a class of that name.
    public static string ProgramText(string startupCall, IReadOnlyList<string> parts,
        IReadOnlyList<PlayerBehaviorClass> classes)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(classes);
        StringBuilder text = new StringBuilder();
        _ = text.Append("internal static class GeneratedPlayer\n{\n");
        _ = text.Append("    private static int Main(string[] args)\n    {\n");
        if (parts.Count > 0)
        {
            _ = text.Append("        // Under NativeAOT every compiled module's initializer runs at startup; under the\n");
            _ = text.Append("        // JIT a part's runs only when its assembly loads, so there they load by name.\n");
            _ = text.Append("        if (System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported)\n");
            _ = text.Append("        {\n");
            foreach (string part in parts)
            {
                _ = text.AppendFormat(CultureInfo.InvariantCulture,
                    "            System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(System.Reflection.Assembly.Load(\"{0}\").ManifestModule.ModuleHandle);\n",
                    AssemblyOf(part));
            }

            _ = text.Append("        }\n\n");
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
}
