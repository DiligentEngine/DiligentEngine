namespace Diligent.Tools.Export;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Content;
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

/// The command line exporter: a project into a shippable dist through the ONE entry point the
/// editor's Export menu and the MCP host share.
///
/// Usage:
///   Diligent.Tools.Export &lt;projectDir&gt; [--out &lt;dir&gt;] [--preset &lt;name&gt; | --all] [--rebuild] [--data-root &lt;dir&gt;]
///   Diligent.Tools.Export &lt;projectDir&gt; --content-only --platform &lt;name&gt; [--out &lt;dir&gt;] [--preset &lt;name&gt;] [--rebuild]
///
/// An export publishes its player with the game compiled in (an Android app's on a Linux host, with
/// the NDK). The engine data root, whose Shaders the export cooks, is found by the
/// Data/.dataroot walk from this tool, or --data-root. --content-only stages what the game reads
/// and no player (the content pak, player.xml and the shader pack) for a platform named with
/// --platform, Android64 for an Android app's assets.
public static class Program
{
    public static int Main(string[] args) => Diligent.CrashReport.CrashSender.Run(args, Start);

    // The entry point's body cannot carry [RequiresUnreferencedCode], which is what the export's own
    // surface asks of its callers, so the suppression is here: this tool is never trimmed (see
    // open question 6).
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches Program.Export, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    private static int Start(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        // The plugins this host links, before anything reads the registry.
        LinkedPlugins.Link();

        GlobalLogger.Init(new ConsoleLogger(LogLevel.Information, "Export"));
        try
        {
            return (args.Length < 1) ? Usage() : Export(args);
        }
        finally
        {
            GlobalLogger.Shutdown();
        }
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ToolPlugins.ToolPlugins, which reflects; see open question 6.")]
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

        // Every type the project's files are read as is registered now.
        project.PlaceAllFiles();

        // The scene streams pre-transcoded over the FULL manager set, and the scanner the pruning
        // walks with; both from the engine's scene surface.
        Dictionary<Guid, List<byte>> sceneStreams = [];
        SceneExportSupport.CollectSceneStreams(project.SourceDb.RootGroup, sceneStreams);
        static void Scanner(Instance instance, ContentDatabase db,
            SceneReferences outReferences) =>
            _ = SceneExportSupport.ScanSceneReferences(instance, db, outReferences.Resources,
                outReferences.Prefabs);

        // Each step as it starts, so a long one is seen as that step rather than as silence.
        static void Step(string step, float fraction) =>
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"export: {step} ({fraction * 100:0}%)"));

        ExportPresetSet presets = new ExportPresetSet();
        if (!ExportPresetsFile.Load(new NativeFileSystem(project.Directory), presets).IsOk)
        {
            ExportPresetsFile.Defaults(presets);
        }

        string outRoot = (outArg.Length != 0)
            ? outArg
            : CorePath.Join(project.Directory, ProjectLayout.DistDir);

        if (all)
        {
            if (!ExportDriver.ExportAll(project, presets.Presets, builders, outRoot,
                dataRoot, rebuild, Step, true, sceneStreams, Scanner, null, plugins.ExportHooks,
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
        if (!ExportDriver.ExportOne(project, preset, builders, outRoot, dataRoot,
            rebuild, result, Step, true, sceneStreams, Scanner, null, plugins.ExportHooks,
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
            """);
        return 1;
    }
}
