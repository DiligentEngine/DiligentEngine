namespace Diligent.Tools.Cook;

using System;
using System.Globalization;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Editor.Project;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Cook;
using Diligent.Pipeline.Importer;
using Diligent.Pipeline.Registration;
using Diligent.Runtime;
using Diligent.VFS;
using CorePath = Diligent.Core.IO.Path;

/// The command line cooker. Headless: opens the project, registers every builder, plans and
/// executes the incremental cook.
///
/// Usage: Diligent.Tools.Cook &lt;projectDirectory&gt; [--rebuild] [--dry-run] [--target &lt;id&gt;]
///   --rebuild      force cooks every buildable asset, the big hammer for a forgotten
///                  version bump
///   --dry-run      prints the plan, the dirty set and the orphans, without cooking
///   --target &lt;id&gt;  cooks a per target database beside the host's instead of the host's
///                  alone: the host first, then the platform invariant products carried
///                  forward and only the variant ones, the textures, cooked again for the
///                  target. "web-astc" is the ASTC mobile web target and "android" the
///                  Android one (ASTC); everything else is BC desktop, and "host" is the
///                  default.
/// The exit code is 1 when any cook failed (the count is printed), 0 on success.
public static class Program
{
    public static int Main(string[] args) => Diligent.CrashReport.CrashSender.Run(args, Start);

    // The entry point's body cannot carry [RequiresUnreferencedCode], which is what the cook's own
    // surface asks of its callers, so the attribute sits on the body it calls and the suppression
    // is here: this tool is never trimmed (see open question 6).
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches Program.Cook, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    private static int Start(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        // The plugins this host links, before anything reads the registry.
        LinkedPlugins.Link();

        if (args.Length < 1)
        {
            Console.Error.WriteLine(
                "usage: Diligent.Tools.Cook <projectDirectory> [--rebuild] [--dry-run] "
                + "[--target <id>] [--data-root <dir>]");
            return 1;
        }

        bool rebuild = false;
        bool dryRun = false;
        string targetId = "host";
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] == "--rebuild")
            {
                rebuild = true;
            }
            else if (args[i] == "--dry-run")
            {
                dryRun = true;
            }
            else if (args[i] == "--target")
            {
                if (i + 1 >= args.Length)
                {
                    Console.Error.WriteLine("--target needs an id (e.g. web-astc)");
                    return 1;
                }

                targetId = args[++i];
            }
            else if ((args[i] == "--data-root") && (i + 1 < args.Length))
            {
                // Read by ResolveDataRoot below.
                i++;
            }
            else
            {
                Console.Error.WriteLine($"unknown option: {args[i]}");
                return 1;
            }
        }

        GlobalLogger.Init(new ConsoleLogger(LogLevel.Information, "Cook"));
        try
        {
            return Cook(args, args[0], rebuild, dryRun, targetId);
        }
        finally
        {
            GlobalLogger.Shutdown();
        }
    }

    /// A cook reads and writes assets through the serializable registry, as the pipeline's own
    /// surface says; see open question 6.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ToolPlugins.ToolPlugins, which reflects; see open question 6.")]
    private static int Cook(string[] args, string projectDirectory, bool rebuild, bool dryRun,
        string targetId)
    {
        using EditorProject? project = EditorProject.Open(projectDirectory);
        if (project == null)
        {
            Console.Error.WriteLine(
                $"Diligent.Tools.Cook: failed to open project '{projectDirectory}'");
            return 1;
        }

        // The composition root: every type, backend and cook, then every builder.
        PipelineRegistration.RegisterPipelineTypes();

        BuilderRegistry builders = new BuilderRegistry();

        // The engine data root: a custom shader's cook compiles against its shader library.
        string dataRoot = DataRoot.ResolveDataRoot(args);
        if (dataRoot.Length == 0)
        {
            Console.Error.WriteLine(
                "Diligent.Tools.Cook: no data root (put Data/ with its .dataroot marker beside "
                + "the tool, or pass --data-root <dir>)");
            return 1;
        }

        PipelineRegistration.RegisterAllBuilders(builders, dataRoot);

        // The plugins the project enables that this tool links, their Engine and Pipeline parts
        // (their builders join this cook's).
        using ToolPlugins plugins = new ToolPlugins(HostRole.Cook, project,
            new PipelineRegistries(builders, null, null));
        foreach (PluginRefusal refusal in plugins.Report.Refused)
        {
            Console.Error.WriteLine($"Diligent.Tools.Cook: {refusal.Reason}");
        }

        // Every type the project's files are read as is registered now.
        project.PlaceAllFiles();

        NativeFileSystem sourcesMount = new NativeFileSystem(project.SourcesRoot());
        project.LinkSourceFolders(sourcesMount);

        NativeFileSystem cacheMount = new NativeFileSystem(project.CacheRoot());
        using JobSystem jobs = new JobSystem();

        CookProgress progress = new CookProgress
        {
            OnItem = (done, total, path, outcome) =>
            {
                string said = (outcome == CookItemOutcome.Built)
                    ? "ok  "
                    : ((outcome == CookItemOutcome.Skipped) ? "skip" : "FAIL");
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"[{done}/{total}] {said} {path}"));
            },
        };

        bool hostOnly = targetId == "host";

        // The host cook always runs: it is the editor's database AND the copy forward source for
        // any target.
        CookDriver host = new CookDriver(project.SourceDb, project.CookedDb, builders,
            sourcesMount, cacheMount, jobs);
        host.SetRecipeSalt(project.RecipeSalt());
        CookPlan hostPlan = new CookPlan();
        host.Plan(hostPlan, rebuild);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"cook plan (host): {hostPlan.Dirty.Count} dirty, {hostPlan.UpToDate} up to date, "
            + $"{hostPlan.Orphans.Count} orphan(s), {hostPlan.Staged} staged, {hostPlan.Unbuildable} without builders, "
            + $"{hostPlan.Unreadable} unreadable"));
        if (dryRun && hostOnly)
        {
            foreach (CookItem item in hostPlan.Dirty)
            {
                Console.WriteLine($"  dirty: {item.Path}");
            }

            return 0;
        }

        CookStats hostStats = new CookStats();
        host.Execute(hostPlan, hostStats, progress);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"host cooked {hostStats.Cooked}, failed {hostStats.Failed}, skipped "
            + $"{hostStats.Skipped}, swept {hostStats.OrphansSwept} orphan(s)"));

        // A source that did not read (named in the log above) cannot cook, and an export would
        // ship without it: a failure, not a success with a warning.
        int totalFailed = hostStats.Failed + hostPlan.Unreadable;

        if (!hostOnly)
        {
            // The per target database roots at a SIBLING Cooked-<id>/, not Cooked/<id>/: the
            // desktop pack walks Cooked/ recursively, so a nested target subtree would leak into
            // the desktop Content.pak. Its cook records live under .cache/<id>/.
            string cookedDir = project.Directory + "/Cooked-" + targetId;
            string cacheDir = CorePath.Join(project.CacheRoot(), targetId);
            _ = FileSystem.CreateDirectory(cookedDir);
            _ = FileSystem.CreateDirectory(cacheDir);

            NativeFileSystem targetCookedMount = new NativeFileSystem(cookedDir);
            NativeFileSystem targetCacheMount = new NativeFileSystem(cacheDir);
            SerializerFactory binary = (stream, mode) =>
                new BinarySerializerContext(stream, mode);
            ContentDatabase targetDb = new ContentDatabase(targetCookedMount, binary,
                project.CookedDb.Extension);

            CookStats targetStats = new CookStats();
            CookDriver.CookForTarget(project.SourceDb, targetDb, project.CookedDb, host.Db,
                builders, sourcesMount, targetCacheMount, CookTarget.For(targetId), targetStats,
                jobs, rebuild, progress, project.RecipeSalt());
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"target '{targetId}' cooked {targetStats.Cooked}, copied forward "
                + $"{targetStats.CopiedForward}, failed {targetStats.Failed}"));
            totalFailed += targetStats.Failed;
        }

        // A process's exit status keeps its low 8 bits, so the failure count itself would read 256
        // failures as success: any failure exits 1, and the count is printed above.
        return (totalFailed > 0) ? 1 : 0;
    }
}
