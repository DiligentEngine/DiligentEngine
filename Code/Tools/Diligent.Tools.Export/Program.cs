using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Editor.Project;
using Diligent.Engine.Composition;
using Diligent.Engine.Project;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Pipeline.Registration;
using Diligent.Runtime;
using Diligent.VFS;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Tools.Export;

/// The command line exporter: a project into a shippable dist through the ONE entry point the
/// editor's Export menu and the MCP host share, and the template subcommands.
///
/// Usage:
///   Diligent.Tools.Export &lt;projectDir&gt; [--out &lt;dir&gt;] [--preset &lt;name&gt; | --all] [--rebuild] [--data-root &lt;dir&gt;]
///   Diligent.Tools.Export &lt;projectDir&gt; --content-only --platform &lt;name&gt; [--out &lt;dir&gt;] [--preset &lt;name&gt;] [--rebuild]
///   Diligent.Tools.Export --template list
///   Diligent.Tools.Export --template import &lt;templateDir&gt;
///   Diligent.Tools.Export --template create &lt;playerDir&gt; [--install | --out &lt;folder&gt;]
///                                           [--id &lt;id&gt;] [--name &lt;name&gt;] [--notes &lt;text&gt;] [--plugins-root &lt;dir&gt;]
///                                           [--icon &lt;desktop|windows|linux|handheld|web|phone | file.svg&gt;]
///
/// The host template is the player built beside this tool; the templates root is the environment's
/// templates directory, else the user data one. The engine data root, whose Shaders the export
/// cooks, is found by the Data/.dataroot walk from this tool, or --data-root. A created template
/// carries an icon: the one --icon names (a built-in one, `handheld` for a handheld build, or an
/// .svg), else its platform's. --content-only stages what the game reads and no player (the
/// content pak, player.xml and the shader pack) for a platform named with --platform, Android64
/// for an Android app's assets, and needs no template.
public static class Program
{
    // An entry point cannot carry [RequiresUnreferencedCode], which is what the export's own
    // surface asks of its callers, so the suppression is here: this tool is never trimmed (see
    // open question 6).
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "An export cooks and reads assets by reflection; the tool is not trimmed.")]
    public static int Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        // The plugins this host links, before anything reads the registry.
        LinkedPlugins.Link();

        GlobalLogger.Init(new ConsoleLogger(LogLevel.Information, "Export"));
        try
        {
            if ((args.Length >= 1) && (args[0] == "--template"))
            {
                if (args.Length < 2)
                {
                    return Usage();
                }

                switch (args[1])
                {
                    case "list":
                        return TemplateList();

                    case "import":
                        return (args.Length < 3) ? Usage() : TemplateImport(args[2]);

                    case "create":
                        return TemplateCreate(args);

                    default:
                        return Usage();
                }
            }

            return (args.Length < 1) ? Usage() : Export(args);
        }
        finally
        {
            GlobalLogger.Shutdown();
        }
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "An export cooks and reads assets through the serializable registry.")]
    private static int Export(string[] args)
    {
        string projectDirectory = args[0];
        string outArg = string.Empty;
        string presetName = string.Empty;
        bool all = false;
        bool rebuild = false;
        bool contentOnly = false;
        string platformArg = string.Empty;
        for (int i = 1; i < args.Length; i++)
        {
            if ((args[i] == "--out") && (i + 1 < args.Length))
            {
                outArg = args[++i];
            }
            else if ((args[i] == "--preset") && (i + 1 < args.Length))
            {
                presetName = args[++i];
            }
            else if (args[i] == "--all")
            {
                all = true;
            }
            else if (args[i] == "--rebuild")
            {
                rebuild = true;
            }
            else if (args[i] == "--content-only")
            {
                contentOnly = true;
            }
            else if ((args[i] == "--platform") && (i + 1 < args.Length))
            {
                platformArg = args[++i];
            }
            else if (args[i].StartsWith("--data-root", StringComparison.Ordinal))
            {
                if ((args[i] == "--data-root") && (i + 1 < args.Length))
                {
                    i++;
                }
            }
            else
            {
                Console.Error.WriteLine($"unknown option: {args[i]}");
                return Usage();
            }
        }

        if (all && (presetName.Length != 0))
        {
            Console.Error.WriteLine("--all and --preset are mutually exclusive");
            return 1;
        }

        if (contentOnly && (all || (platformArg.Length == 0)))
        {
            Console.Error.WriteLine(
                "--content-only takes --platform <name> and one preset, not --all");
            return 1;
        }

        using EditorProject? project = EditorProject.Open(projectDirectory);
        if (project == null)
        {
            Console.Error.WriteLine(
                $"Diligent.Tools.Export: failed to open project '{projectDirectory}'");
            return 1;
        }

        // The engine data root: the Shaders the export cooks, and a custom shader's includes.
        string dataRoot = DataRoot.ResolveDataRoot(args);
        if (dataRoot.Length == 0)
        {
            Console.Error.WriteLine(
                "Diligent.Tools.Export: no data root (put Data/ with its .dataroot marker beside "
                + "the tool, or pass --data-root <dir>)");
            return 1;
        }

        // The pipeline's composition root, and the builders it fills.
        PipelineRegistration.RegisterPipelineTypes();

        BuilderRegistry builders = new BuilderRegistry();
        PipelineRegistration.RegisterAllBuilders(builders, dataRoot);

        // The plugins the project enables that this tool links, their Engine, Pipeline and
        // Tooling parts (their builders join the export's cook).
        using ToolPlugins plugins = new ToolPlugins(HostRole.Export, project,
            new PipelineRegistries(builders, null, null));
        foreach (PluginRefusal refusal in plugins.Report.Refused)
        {
            Console.Error.WriteLine($"Diligent.Tools.Export: {refusal.Reason}");
        }

        // The scene streams pre-transcoded over the FULL manager set, and the scanner the pruning
        // walks with; both from the engine's scene surface.
        Dictionary<Guid, List<byte>> sceneStreams = [];
        SceneExportSupport.CollectSceneStreams(project.SourceDb.RootGroup, sceneStreams);
        static void Scanner(Instance instance, ContentDatabase db,
            SceneReferences outReferences) =>
            _ = SceneExportSupport.ScanSceneReferences(instance, db, outReferences.Resources,
                outReferences.Prefabs);

        ExportPresetSet presets = new ExportPresetSet();
        if (!ExportPresetsFile.Load(new NativeFileSystem(project.Directory), presets).IsOk)
        {
            ExportPresetsFile.Defaults(presets);
        }

        TemplateRegistry registry = new TemplateRegistry();
        BuildRegistry(registry);

        string outRoot = (outArg.Length != 0)
            ? outArg
            : CorePath.Join(project.Directory, ProjectLayout.DistDir);

        if (all)
        {
            if (!ExportDriver.ExportAll(project, presets.Presets, registry, builders, outRoot,
                dataRoot, rebuild, null, true, sceneStreams, Scanner, null, plugins.ExportHooks,
                plugins.Host, publisher: new PublishedPlayer()).IsOk)
            {
                Console.Error.WriteLine(
                    "Diligent.Tools.Export: one or more presets failed (see log)");
                return 1;
            }

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"export done: {presets.Presets.Count} preset(s) -> {outRoot}"));
            return 0;
        }

        ExportPreset? preset = (presetName.Length == 0)
            ? ((presets.Presets.Count == 0) ? null : presets.Presets[0])
            : presets.Find(presetName);
        if (preset == null)
        {
            Console.Error.WriteLine("Diligent.Tools.Export: no preset"
                + ((presetName.Length == 0) ? " defined" : $" named {presetName}"));
            return 1;
        }

        // --platform names the platform the content is for, over the chosen preset's own (this run
        // alone: the presets file is not saved).
        if (platformArg.Length != 0)
        {
            preset.Platform = platformArg;
        }

        ExportResult result = new ExportResult();
        if (!ExportDriver.ExportOne(project, preset, registry, builders, outRoot, dataRoot,
            rebuild, result, null, true, sceneStreams, Scanner, null, plugins.ExportHooks,
            plugins.Host, contentOnly, publisher: new PublishedPlayer()).IsOk)
        {
            if (result.Refusal.Length != 0)
            {
                Console.Error.WriteLine(
                    $"Diligent.Tools.Export: export refused: {result.Refusal}");
            }

            Console.Error.WriteLine("Diligent.Tools.Export: export failed (see log)");
            return 1;
        }

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"exported '{preset.Name}' -> {result.OutputDirectory}\n  cook: "
            + $"{result.Content.Cooked} cooked, {result.Content.ScenesStaged} scene(s), "
            + $"{result.Content.FilesPacked} packed | staged {result.FilesStaged} file(s)"));
        Console.WriteLine($"  player: {result.PlayerReason}");
        if (result.EngineVersionWarning.Length != 0)
        {
            Console.WriteLine($"  warning: {result.EngineVersionWarning}");
        }

        if (result.Pruning.Pruned)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  pruned: {result.Pruning.KeptCount} kept, {result.Pruning.Dropped.Count} "
                + $"dropped -> {result.OutputDirectory}/export-report.txt"));

            StringBuilder report = new StringBuilder();
            result.Pruning.Format(report);
            Console.Write(report.ToString());
        }

        return 0;
    }

    private static int Usage()
    {
        Console.Error.WriteLine("""
            usage:
              Diligent.Tools.Export <projectDir> [--out <dir>] [--preset <name> | --all] [--rebuild] [--data-root <dir>]
              Diligent.Tools.Export <projectDir> --content-only --platform <name> [--out <dir>] [--preset <name>] [--rebuild]
              Diligent.Tools.Export --template list
              Diligent.Tools.Export --template import <templateDir>
              Diligent.Tools.Export --template create <playerDir> [--install | --out <folder>]
                                                       [--id <id>] [--name <name>] [--notes <text>] [--plugins-root <dir>]
                                                       [--icon <desktop|windows|linux|handheld|web|phone | file.svg>]
            """);
        return 1;
    }

    private static string TemplatesRoot() => ExportTemplates.ResolveRoot(string.Empty);

    /// The bundles under the templates root plus the host player beside this tool.
    private static void BuildRegistry(TemplateRegistry registry) =>
        registry.Refresh(TemplatesRoot(),
            BuildLayout.PlayerDirectoryBeside(FileSystem.ExecutableDirectory));

    private static int TemplateList()
    {
        TemplateRegistry registry = new TemplateRegistry();
        BuildRegistry(registry);
        Console.WriteLine($"export templates (root: {TemplatesRoot()}):");
        for (int i = 0; i < registry.Count; i++)
        {
            ExportTemplate template = registry.At(i);
            string host = template.IsHost ? "  [host]" : string.Empty;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  {template.Id,-32} {template.Platform,-8} {template.Name}{host}"));
        }

        return 0;
    }

    private static int TemplateImport(string sourceDirectory)
    {
        string root = TemplatesRoot();
        if (!ExportTemplates.Import(sourceDirectory, root, out string importedId).IsOk)
        {
            Console.Error.WriteLine($"Diligent.Tools.Export: failed to import "
                + $"'{sourceDirectory}' (no valid {ExportTemplates.ManifestFile}?)");
            return 1;
        }

        Console.WriteLine(
            $"imported template '{importedId}' -> {CorePath.Join(root, importedId)}");
        return 0;
    }

    private static int TemplateCreate(string[] args)
    {
        if (args.Length < 3)
        {
            return Usage();
        }

        string playerDirectory = args[2];
        bool install = true;
        string outFolder = string.Empty;

        // A second bundle for one platform (a handheld build beside the desktop one) takes an
        // identity of its own, so it sits beside the first instead of replacing it.
        string id = string.Empty;
        string name = string.Empty;
        string notes = string.Empty;
        string icon = string.Empty;
        string pluginsRoot = string.Empty;
        for (int i = 3; i < args.Length; i++)
        {
            if (args[i] == "--install")
            {
                install = true;
            }
            else if ((args[i] == "--out") && (i + 1 < args.Length))
            {
                install = false;
                outFolder = args[++i];
            }
            else if ((args[i] == "--id") && (i + 1 < args.Length))
            {
                id = args[++i];
            }
            else if ((args[i] == "--name") && (i + 1 < args.Length))
            {
                name = args[++i];
            }
            else if ((args[i] == "--notes") && (i + 1 < args.Length))
            {
                notes = args[++i];
            }
            else if ((args[i] == "--plugins-root") && (i + 1 < args.Length))
            {
                pluginsRoot = args[++i];
            }
            else if ((args[i] == "--icon") && (i + 1 < args.Length))
            {
                icon = args[++i];
                if (!icon.EndsWith(".svg", StringComparison.Ordinal)
                    && (TemplateIcons.BuiltInSvg(icon).Length == 0))
                {
                    Console.Error.WriteLine($"unknown icon: {icon} (desktop, windows, linux, "
                        + "handheld, web, phone, or an .svg file)");
                    return Usage();
                }
            }
            else
            {
                Console.Error.WriteLine($"unknown option: {args[i]}");
                return Usage();
            }
        }

        // The linked plugins' packages, for their files: --plugins-root, else the checkout this
        // tool's data root is in (a container's build carries the host checkout's plugins).
        if ((pluginsRoot.Length == 0)
            && ProjectBuild.FindCheckout(DataRoot.FindDataRoot(), out string checkout))
        {
            pluginsRoot = CorePath.Join(checkout, "Code/Plugins");
        }

        TemplateIdentity identity = new TemplateIdentity(id, name, notes, icon, pluginsRoot);
        string destinationRoot = install ? TemplatesRoot() : outFolder;
        if (!ExportTemplates.Create(playerDirectory, destinationRoot,
            install ? TemplateOutput.Install : TemplateOutput.ExportFolder, out string createdId,
            out string createdDirectory, identity).IsOk)
        {
            Console.Error.WriteLine($"Diligent.Tools.Export: failed to create a template from "
                + $"'{playerDirectory}' (no player binary there?)");
            return 1;
        }

        Console.WriteLine($"created template '{createdId}' -> {createdDirectory}");
        return 0;
    }
}
