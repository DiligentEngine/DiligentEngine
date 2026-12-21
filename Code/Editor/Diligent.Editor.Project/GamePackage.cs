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

/// The game's package as it stands: its id, its name (the folder's and its parts' prefix), its path
/// in the project, and the parts its manifest lists, in load order.
public sealed class GamePackageInfo
{
    public string Id = string.Empty;

    public string Name = string.Empty;

    /// Relative to the project: under Code/, Code/&lt;Game&gt; for a new one.
    public string Path = string.Empty;

    public List<PluginPartKind> Parts { get; } = [];
}

/// The game's native code, scaffolded: its plugin package under Code/&lt;Game&gt;, with its
/// Plugin.xml and the parts asked for (each a part's project and a source whose Load is the one
/// registration point, finding the service its host hands that kind), and the project's entry for
/// it.
///
/// WHAT IT SCAFFOLDS IS C# NOW, which is the whole of this file's divergence: a part's folder holds
/// a `.csproj` and a `.cs` where the Beef's held a `BeefProj.toml` and a `.bf`. Three things follow
/// from the language rather than from a choice made here:
///
/// THE MANIFEST IS AN EMBEDDED RESOURCE. The Beef read `../Plugin.xml` at COMPTIME
/// (`Compiler.ReadText`) into a constant. C# has no comptime read, so the generated project embeds
/// the package's Plugin.xml and the part reads it out once on first use, as the player does with
/// the engine's logo. `PluginPart.ManifestXml`'s own comment says this is the shape expected.
///
/// THE REGISTRATION IS A MODULE INITIALIZER. A Beef `static this()` with `[AlwaysInclude]` ran as
/// the program started; a C# static constructor runs when its type is first touched, which for a
/// part nothing names is never. `[ModuleInitializer]` runs as the assembly loads, which is what the
/// Beef's did, and is what `PluginRegistry`'s own comment prescribes.
///
/// THE PARTS ARE STILL LINKED, not loaded from disk. A player is NativeAOT and cannot load an
/// assembly at all, so a game's own code is compiled into its player exactly as the Beef compiled
/// it in; what the editor does about reloading one is open question 3 and no business of the
/// scaffold's.
public static class GamePackage
{
    /// The package's name and folder for a project: the project's name with only its letters and
    /// digits ("Sky Hopper" gives SkyHopper), "Game" in front of one that would not start with a
    /// letter, so it is a valid assembly and namespace name.
    public static string NameFor(string projectName)
    {
        ArgumentNullException.ThrowIfNull(projectName);
        StringBuilder name = new StringBuilder(projectName.Length);
        foreach (char c in projectName)
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                _ = name.Append(c);
            }
        }

        if ((name.Length == 0) || !char.IsAsciiLetter(name[0]))
        {
            _ = name.Insert(0, "Game");
        }

        return name.ToString();
    }

    /// The game's package of `project` into `outInfo`: its id, name and path always, and its parts
    /// when its Plugin.xml is there. False when it is not. The game's package is the project's
    /// package under Code/ (Code/&lt;Game&gt; as the game template lays it out), whatever its id: a
    /// project renamed since keeps it, and Plugins/ holds the project's local plugins, never the
    /// game. With none, its id, name and path are where a new one goes.
    public static bool Find(EditorProject project, GamePackageInfo outInfo)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(outInfo);
        outInfo.Name = NameFor(project.Settings.Name);
        outInfo.Id = ProjectLayout.PluginIdFromName(outInfo.Name);
        outInfo.Path = $"{ProjectLayout.CodeDir}/{outInfo.Name}";
        foreach (EnabledPlugin entry in project.Settings.Plugins)
        {
            string path = entry.Path.Replace('\\', '/').Trim('/');
            int slash = path.LastIndexOf('/');
            if ((slash > 0) && path.StartsWith(ProjectLayout.CodeDir + "/", StringComparison.Ordinal))
            {
                outInfo.Id = entry.Id;
                outInfo.Path = path;
                outInfo.Name = path[(slash + 1)..];
                break;
            }
        }

        outInfo.Parts.Clear();
        PluginManifest manifest = new PluginManifest();
        if (PluginManifest.Load(IoPath.Join(project.Directory, outInfo.Path), manifest).IsError
            || (manifest.Id != outInfo.Id))
        {
            return false;
        }

        for (int i = 0; i < PluginPartKinds.Count; i++)
        {
            if (manifest.HasPart((PluginPartKind)i))
            {
                outInfo.Parts.Add((PluginPartKind)i);
            }
        }

        return true;
    }

    /// Add Native Code: writes the game's package into `project` with `parts`, or adds to the
    /// package there the parts it lacks; its Plugin.xml lists them in load order, and the project
    /// enables it and saves. Refused with AlreadyExists when every part asked for is there, or the
    /// folder or the project's entry is not this package's, so it never overwrites the game's code.
    public static Result Scaffold(EditorProject project, ReadOnlySpan<PluginPartKind> parts)
    {
        ArgumentNullException.ThrowIfNull(project);
        GamePackageInfo info = new GamePackageInfo();
        bool exists = Find(project, info);
        string packageDirectory = IoPath.Join(project.Directory, info.Path);
        PluginManifest manifest = new PluginManifest();
        if (exists)
        {
            if (PluginManifest.Load(packageDirectory, manifest).IsError)
            {
                return Result.Fail(ErrorCode.Internal);
            }
        }
        else
        {
            if (FileSystem.DirectoryExists(packageDirectory)
                || (project.Settings.FindPlugin(info.Id) != null))
            {
                return Result.Fail(ErrorCode.AlreadyExists);
            }

            manifest.Id = info.Id;
            manifest.Name = project.Settings.Name;
            manifest.Version = "0.1.0";
            manifest.EngineVersion = $"{EngineVersion.Major}.{EngineVersion.Minor}";
            foreach (ExportPlatform platform in ExportPlatform.All)
            {
                manifest.Platforms.Add(new PluginPlatform { Platform = platform.Tag });
            }
        }

        bool added = false;
        foreach (PluginPartKind kind in parts)
        {
            if (manifest.HasPart(kind))
            {
                continue;
            }

            Result written = WritePart(packageDirectory, info.Name, info.Id, kind);
            if (written.IsError)
            {
                return written;
            }

            manifest.Parts.Add(new PluginManifestPart { Kind = kind.ToString() });
            added = true;
        }

        if (!added)
        {
            return Result.Fail(ErrorCode.AlreadyExists);
        }

        InLoadOrder(manifest.Parts);

        Result<string> manifestXml = manifest.Write();
        if (!manifestXml.TryGetValue(out string? xml)
            || !WriteText(IoPath.Join(packageDirectory, PluginManifest.FileName), xml ?? string.Empty))
        {
            return Result.Fail(ErrorCode.Internal);
        }

        if (project.Settings.FindPlugin(info.Id) == null)
        {
            project.Settings.EnablePlugin(info.Id).Path = info.Path;
        }

        return project.SaveSettings();
    }

    /// A part's project: a library over the runtime and the library of the service its host hands
    /// its kind, named &lt;Game&gt;.&lt;Kind&gt; as the project's build expects a part's project to be, with
    /// the package's Plugin.xml embedded so the part carries it.
    public static string PartProject(string name, PluginPartKind kind)
    {
        StringBuilder text = new StringBuilder();
        _ = text.Append("<Project Sdk=\"Microsoft.NET.Sdk\">\n\n");
        _ = text.Append("  <PropertyGroup>\n");
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "    <RootNamespace>{0}</RootNamespace>\n", name);
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "    <AssemblyName>{0}.{1}</AssemblyName>\n", name, kind);
        _ = text.Append("  </PropertyGroup>\n\n");
        _ = text.Append("  <ItemGroup>\n");
        _ = text.Append(
            "    <!-- The package's manifest, carried in the binary: the part reads it out. -->\n");
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "    <EmbeddedResource Include=\"..\\Plugin.xml\" LogicalName=\"{0}.{1}.Plugin.xml\" />\n",
            name, kind);
        _ = text.Append("  </ItemGroup>\n\n");
        _ = text.Append("  <ItemGroup>\n");
        _ = text.Append(
            "    <PackageReference Include=\"Diligent.Core\" Version=\"0.1.0\" />\n");
        _ = text.Append(
            "    <PackageReference Include=\"Diligent.Runtime\" Version=\"0.1.0\" />\n");
        switch (kind)
        {
            case PluginPartKind.Pipeline:
                _ = text.Append(
                    "    <PackageReference Include=\"Diligent.Pipeline.Importer\" Version=\"0.1.0\" />\n");
                break;

            case PluginPartKind.Tooling:
                _ = text.Append(
                    "    <PackageReference Include=\"Diligent.Editor.Mcp\" Version=\"0.1.0\" />\n");
                break;

            case PluginPartKind.Editor:
                _ = text.Append(
                    "    <PackageReference Include=\"Diligent.Editor.Core\" Version=\"0.1.0\" />\n");
                break;

            default:
                break;
        }

        _ = text.Append("  </ItemGroup>\n\n");
        _ = text.Append("</Project>\n");
        return text.ToString();
    }

    /// A part's source: its entry registers itself as the assembly loads, and its Load is where the
    /// game registers what it adds, through the service its host hands the kind (Engine parts
    /// through the context).
    public static string PartSource(string name, string id, PluginPartKind kind)
    {
        string hosts = "every host";
        string usings = string.Empty;
        string load = "        GlobalLogger.Log(LogLevel.Information, $\"@T@ loaded\");\n";
        if (kind == PluginPartKind.Pipeline)
        {
            hosts = "the editor and the CLI tools";
            usings = "using Diligent.Pipeline.Importer;\n";
            load = """
                        // The host's pipeline registries: AddBuilder, AddImporter and AddCreator, each
                        // reversed when the plugin unloads.
                        PipelinePluginServices? pipeline = context.Find<PipelinePluginServices>();
                        if (pipeline == null)
                        {
                            return;
                        }

                        GlobalLogger.Log(LogLevel.Information, $"@T@ pipeline loaded");

                """;
        }
        else if (kind == PluginPartKind.Tooling)
        {
            hosts = "the editor, the exporter and the MCP host";
            usings = "using Diligent.Editor.Mcp;\n";
            load = """
                        // MCP tools every MCP host serves while the plugin is loaded (AddTools).
                        McpPluginServices? tools = context.Find<McpPluginServices>();
                        if (tools == null)
                        {
                            return;
                        }

                        GlobalLogger.Log(LogLevel.Information, $"@T@ tooling loaded");

                """;
        }
        else if (kind == PluginPartKind.Editor)
        {
            hosts = "the editor alone";
            usings = "using Diligent.Editor.Core;\n";
            load = """
                        // The editor's context: its actions, pages and inspector additions.
                        EditorContext? editor = context.Find<EditorContext>();
                        if (editor == null)
                        {
                            return;
                        }

                        GlobalLogger.Log(LogLevel.Information, $"@T@ editor loaded");

                """;
        }

        string text = """
            using System;
            using System.IO;
            using System.Reflection;
            using System.Runtime.CompilerServices;
            using Diligent.Core.Logging;
            using Diligent.Runtime;
            @U@
            namespace @T@;

            /// @T@.@K@: this game's native code, the @K@ part of its plugin package, loaded by @H@.
            ///
            /// Load is the one registration point: what the context and the host's services record is
            /// reversed when the plugin unloads (the project closing). Unload removes what the recording
            /// cannot, such as a subsystem Load added. The part registers itself as the assembly loads,
            /// so linking the project is all it takes; the project's entry enables it.
            public sealed class @T@@K@Part : PluginPart
            {
                private static readonly Lazy<string> Manifest = new Lazy<string>(ReadManifest);

                [ModuleInitializer]
                internal static void Register() => PluginRegistry.Register(new @T@@K@Part());

                public override string PluginId => "@ID@";

                public override PluginPartKind Kind => PluginPartKind.@K@;

                public override string ManifestXml => Manifest.Value;

                public override void Load(PluginContext context)
                {
            @L@    }

                public override void Unload(PluginContext context)
                {
                }

                /// The package's Plugin.xml out of this assembly's resources, which its project embeds.
                private static string ReadManifest()
                {
                    using Stream? stream = typeof(@T@@K@Part).Assembly
                        .GetManifestResourceStream("@T@.@K@.Plugin.xml");
                    if (stream == null)
                    {
                        return string.Empty;
                    }

                    using StreamReader reader = new StreamReader(stream);
                    return reader.ReadToEnd();
                }
            }

            """;
        return text.Replace("@U@", usings, StringComparison.Ordinal)
            .Replace("@L@", load, StringComparison.Ordinal)
            .Replace("@H@", hosts, StringComparison.Ordinal)
            .Replace("@T@", name, StringComparison.Ordinal)
            .Replace("@K@", kind.ToString(), StringComparison.Ordinal)
            .Replace("@ID@", id, StringComparison.Ordinal);
    }

    /// The manifest's parts in load order (the kinds' order), any it does not know last.
    private static void InLoadOrder(List<PluginManifestPart> parts)
    {
        List<PluginManifestPart> ordered = [];
        for (int i = 0; i < PluginPartKinds.Count; i++)
        {
            string name = ((PluginPartKind)i).ToString();
            foreach (PluginManifestPart part in parts)
            {
                if (part.Kind == name)
                {
                    ordered.Add(part);
                }
            }
        }

        foreach (PluginManifestPart part in parts)
        {
            if (!ordered.Contains(part))
            {
                ordered.Add(part);
            }
        }

        parts.Clear();
        parts.AddRange(ordered);
    }

    /// One part's folder, &lt;Game&gt;.&lt;Kind&gt;, with its project and its source. Refused with
    /// AlreadyExists when the folder is there.
    private static Result WritePart(string packageDirectory, string name, string id,
        PluginPartKind kind)
    {
        string partDirectory = IoPath.Join(packageDirectory, $"{name}.{kind}");
        if (FileSystem.DirectoryExists(partDirectory))
        {
            return Result.Fail(ErrorCode.AlreadyExists);
        }

        if (!WriteText(IoPath.Join(partDirectory, $"{name}.{kind}.csproj"),
                PartProject(name, kind))
            || !WriteText(IoPath.Join(partDirectory, $"{name}{kind}Part.cs"),
                PartSource(name, id, kind)))
        {
            return Result.Fail(ErrorCode.Internal);
        }

        return Result.Ok;
    }

    private static bool WriteText(string path, string text)
    {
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
