using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Engine.Project;
using Diligent.Pipeline.Cook;
using Diligent.Pipeline.Core;
using Diligent.Runtime;
using Diligent.Shaders.Resource;
using Diligent.VFS;
using Diligent.VFS.Pak;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

/// The export: a project into a shippable dist. Cook everything, or the reachable closure of the
/// entry points when the preset prunes; stage the scenes as binary products; pack the cooked
/// content, one pak on the desktop and the BC and ASTC siblings on the web; write the dist
/// manifest; cook the shader pack into the dist's Data; stage the resolved template's player and
/// sidecars and the preset's extra files. The project's plugins choose the player
/// (ExportPlugins.ChoosePlayer): its own build's when a package of its own is enabled, refused
/// until Build Project made it for the preset's config, else the template's when it carries every
/// plugin enabled there, else none, and the export is refused saying why. The plugins' deploy files
/// ship beside the player, and their export hooks run over the staged dist. The ONE entry point the
/// editor's Export menu, the CLI and the MCP host share, so a preset produces the same dist
/// whichever surface triggers it.
///
/// ONE CHECK IS GONE WITH THE SCRIPTING: the Beef also ran `ExportPlugins.CheckScriptsOn` here,
/// which re-checked every script asset against the platform's plugins. There is no script surface
/// in this engine, and ExportPlugins says why.
public static class ExportDriver
{
    /// The scene and prefab TEXT sources under the group, pre-transcoded to the binary wire by the
    /// stager (the editor's SceneStreamStager: main thread only) and keyed by instance for the
    /// export's packer. An instance the stager declines (not a scene, or a failure) is left out;
    /// the exporter then stages its source verbatim.
    public static void CollectSceneStreams(Group group,
        Func<Instance, List<byte>, bool> stager, Dictionary<Guid, List<byte>> outStreams)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(stager);
        ArgumentNullException.ThrowIfNull(outStreams);
        foreach (Instance instance in group.Instances)
        {
            List<byte> bytes = [];
            if (stager(instance, bytes))
            {
                outStreams[instance.Id] = bytes;
            }
        }

        foreach (Group child in group.Groups)
        {
            CollectSceneStreams(child, stager, outStreams);
        }
    }

    /// The seeds: the manifest's guid fields, the assets named by the settings of the plugins
    /// `plugins` loaded that the project enables on `platform` (none without a host), the Always
    /// Export instances and the members of the Always Export groups, deduplicated by guid.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Reads the plugins' settings types' fields by reflection.")]
    public static void CollectExportRoots(EditorProject project, PluginHost? plugins,
        string platform, List<ExportRoot> outRoots)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(platform);
        ArgumentNullException.ThrowIfNull(outRoots);
        HashSet<Guid> seen = [];
        void Add(Guid id, ExportRootReason reason)
        {
            if ((id == Guid.Empty) || !seen.Add(id))
            {
                return;
            }

            Instance? instance = project.SourceDb.GetInstance(id);
            outRoots.Add(new ExportRoot
            {
                Id = id,
                Reason = reason,
                Name = instance?.GetPath() ?? string.Empty,
            });
        }

        ProjectSettings settings = project.Settings;
        Add(settings.DefaultSceneId, ExportRootReason.DefaultScene);
        Add(settings.RunBehaviorId, ExportRootReason.StartupScript);
        Add(settings.DefaultInputMapId, ExportRootReason.ManifestDefault);
        Add(settings.DefaultUiFontId, ExportRootReason.ManifestDefault);
        foreach (Guid id in settings.UiFontIds)
        {
            Add(id, ExportRootReason.ManifestDefault);
        }

        foreach (Guid id in settings.GuiStyleSheetIds)
        {
            Add(id, ExportRootReason.ManifestDefault);
        }

        Add(settings.GuiLoadingDocumentId, ExportRootReason.ManifestDefault);

        // The quality levels: the project names them, no scene does, so a pruned export keeps them
        // only as seeds.
        foreach (Guid id in settings.QualityLevelIds)
        {
            Add(id, ExportRootReason.ManifestDefault);
        }

        Add(settings.DefaultQualityId, ExportRootReason.ManifestDefault);

        // A plugin's settings live in its entry in the manifest, and the plugin binds what they
        // name at startup just the same (the audio's bus layout, the dialogue's cast). A plugin the
        // project does not enable on the platform is not in the game there, so its assets are not
        // either.
        SettingFields.ForEachPluginAsset(plugins, (plugin, key, id) =>
        {
            EnabledPlugin? entry = settings.FindPlugin(plugin);
            PluginManifest? manifest = plugins!.Manifest(plugin);
            if ((entry != null) && (manifest != null)
                && (entry.EnablementOn(manifest, platform) == PluginEnablement.Enabled))
            {
                Add(id, ExportRootReason.ManifestDefault);
            }
        });

        foreach (Guid id in project.ExportRoots.Instances)
        {
            Add(id, ExportRootReason.Flag);
        }

        foreach (string groupPath in project.ExportRoots.Groups)
        {
            List<Guid> members = [];
            ExportRootsFile.CollectGroupInstances(project.SourceDb, groupPath, members);
            foreach (Guid id in members)
            {
                Add(id, ExportRootReason.Group);
            }
        }
    }

    /// The roots of an export that does not prune, in a project with plugin content: every record
    /// of the project's own (Own), then the export roots, so all of the project's content ships and
    /// a plugin's only where something reaches it.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Reads the plugins' settings types' fields by reflection.")]
    public static void ContentRoots(EditorProject project, PluginHost? plugins, string platform,
        List<ExportRoot> outRoots)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(outRoots);
        HashSet<Guid> seen = [];
        List<Instance> records = [];
        ExportStaging.CollectAllInstances(project.SourceDb.RootGroup, records);
        foreach (Instance record in records)
        {
            string path = record.GetPath();
            if (SourcePath.AfterFolder(path, ProjectLayout.PluginContentGroup, out _))
            {
                continue; // a plugin's: only when reached
            }

            _ = seen.Add(record.Id);
            outRoots.Add(new ExportRoot
            {
                Id = record.Id,
                Name = path,
                Reason = ExportRootReason.Own,
            });
        }

        List<ExportRoot> exportRoots = [];
        CollectExportRoots(project, plugins, platform, exportRoots);
        foreach (ExportRoot root in exportRoots)
        {
            if (seen.Add(root.Id))
            {
                outRoots.Add(root);
            }
        }
    }

    /// The seeds and everything a scene or prefab among them references, transitively.
    public static void ExpandReachableRoots(EditorProject project, List<ExportRoot> seeds,
        SceneReferenceScanner? scanner, List<Guid> outRoots)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(seeds);
        ArgumentNullException.ThrowIfNull(outRoots);
        HashSet<Guid> seen = [];
        List<Guid> queue = [];
        void Push(Guid id)
        {
            if ((id == Guid.Empty) || !seen.Add(id))
            {
                return;
            }

            outRoots.Add(id);
            queue.Add(id);
        }

        foreach (ExportRoot root in seeds)
        {
            Push(root.Id);
        }

        int head = 0;
        while (head < queue.Count)
        {
            Guid id = queue[head++];
            Instance? instance = project.SourceDb.GetInstance(id);
            if ((instance == null) || !ExportStaging.IsSceneLike(instance) || (scanner == null))
            {
                continue;
            }

            SceneReferences references = new SceneReferences();
            scanner(instance, project.SourceDb, references);
            foreach (Guid reference in references.Resources)
            {
                Push(reference);
            }

            foreach (Guid prefab in references.Prefabs)
            {
                Push(prefab);
            }
        }
    }

    /// Plans the closure of `planRoots` and, when `cook`, cooks it; `outReachable` is the plan's
    /// reachable set either way.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "An export cooks through the serializable registry; see open question 6.")]
    public static Result CookReachable(EditorProject project, BuilderRegistry builders,
        ReadOnlySpan<Guid> planRoots, bool cook, bool rebuild, ExportStats stats,
        List<Guid> outReachable, ExportProgress? onProgress = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(stats);
        ArgumentNullException.ThrowIfNull(outReachable);
        NativeFileSystem sourcesMount = new NativeFileSystem(project.SourcesRoot());
        project.LinkSourceFolders(sourcesMount);
        NativeFileSystem cacheMount = new NativeFileSystem(project.CacheRoot());
        using JobSystem jobs = new JobSystem();
        CookDriver driver = new CookDriver(project.SourceDb, project.CookedDb, builders,
            sourcesMount, cacheMount, jobs);
        CookPlan plan = new CookPlan();
        driver.PlanFor(planRoots, plan, rebuild);
        outReachable.AddRange(plan.Reachable);

        // Whether it cooks or only plans (the editor's job, after its own cook): an asset the game
        // uses that does not read would ship missing.
        if (plan.Unreadable > 0)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Export: aborting - {plan.Unreadable} asset(s) the game uses did not read, so they cannot cook (the Cook lines above name them)");
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        if (cook)
        {
            CookProgress progress = new CookProgress
            {
                OnItem = (done, total, path, ok) => ReportCookStep(onProgress, done, total, path),
            };
            CookStats cookStats = new CookStats();
            driver.Execute(plan, cookStats, progress);
            stats.Cooked = cookStats.Cooked;
            stats.CookFailed = cookStats.Failed;
            if (cookStats.Failed > 0)
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Export: aborting - the cook has {cookStats.Failed} failure(s)");
                return Result.Fail(ErrorCode.Internal);
            }
        }

        return Result.Ok;
    }

    /// The desktop's single pak from the host database; a web build's BC and ASTC siblings and an
    /// Android build's one ASTC pak from their own per target databases.
    public static void VariantsForPlatform(EditorProject project, string platform,
        List<ContentVariant> outVariants)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(outVariants);
        if (ExportStaging.IsWebPlatform(platform))
        {
            foreach (string key in (string[])["bc", "astc"])
            {
                outVariants.Add(new ContentVariant
                {
                    Key = key,
                    PakName = $"Content-{key}.pak",
                    CookedDir = $"{project.Directory}/Cooked-web-{key}",
                    TargetId = $"web-{key}",
                });
            }
        }
        else if (ExportAndroid.IsAndroidPlatform(platform))
        {
            // One pak, its textures ASTC (Android's GPUs do not read BC), cooked into a sibling of
            // the host Cooked/ as the cook tool's --target android does.
            outVariants.Add(new ContentVariant
            {
                Key = "android",
                PakName = ProjectLayout.DistContentPak,
                CookedDir = $"{project.Directory}/Cooked-android",
                TargetId = "android",
            });
        }
        else
        {
            outVariants.Add(new ContentVariant
            {
                PakName = ProjectLayout.DistContentPak,
                CookedDir = IoPath.Join(project.Directory, ProjectLayout.CookedDir),
            });
        }
    }

    /// Cooks every keyed variant's target database beside the host's, the invariant products
    /// carried forward; the desktop's host database already IS its variant.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "An export cooks through the serializable registry; see open question 6.")]
    public static Result CookVariantTargets(EditorProject project, BuilderRegistry builders,
        List<ContentVariant> variants, bool rebuild, ExportProgress? onProgress = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(variants);
        NativeFileSystem cacheMount = new NativeFileSystem(project.CacheRoot());
        CookDb hostRecords = new CookDb();
        hostRecords.Load(cacheMount);
        NativeFileSystem sourcesMount = new NativeFileSystem(project.SourcesRoot());
        project.LinkSourceFolders(sourcesMount);
        using JobSystem jobs = new JobSystem();
        int failed = 0;
        foreach (ContentVariant variant in variants)
        {
            if (variant.Key.Length == 0)
            {
                continue;
            }

            onProgress?.Invoke($"Cooking variant {variant.Key}", 0.6f);

            // The variant's cook target resolves to its capability profile (ASTC or BC).
            string targetId = variant.TargetId;
            string cacheDir = IoPath.Join(project.CacheRoot(), targetId);
            _ = FileSystem.CreateDirectory(variant.CookedDir);
            _ = FileSystem.CreateDirectory(cacheDir);
            NativeFileSystem targetCookedMount = new NativeFileSystem(variant.CookedDir);
            NativeFileSystem targetCacheMount = new NativeFileSystem(cacheDir);
            SerializerFactory binary = (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase targetDb = new ContentDatabase(targetCookedMount, binary,
                ProjectLayout.CookedAssetExtension);
            CookStats stats = new CookStats();
            CookDriver.CookForTarget(project.SourceDb, targetDb, project.CookedDb, hostRecords,
                builders, sourcesMount, targetCacheMount, CookTarget.For(targetId), stats, jobs,
                rebuild);
            failed += stats.Failed;
            GlobalLogger.Log(LogLevel.Information,
                $"Export: variant '{variant.Key}' cooked {stats.Cooked}, copied forward {stats.CopiedForward}, failed {stats.Failed}");
        }

        return (failed == 0) ? Result.Ok : Result.Fail(ErrorCode.Internal);
    }

    /// Stages the scenes, packs each variant's cooked tree with them, writes the dist manifest, and
    /// with a reachable set prunes and reports. `sceneStreams` pre-transcoded scene bytes by guid,
    /// null for verbatim. The project's custom shaders are recorded in `stats` for the shader pack
    /// step and staged without their HLSL unless `includeShaderSource`.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "An export reads and writes assets through the serializable registry; see open question 6.")]
    public static Result ExportContent(EditorProject project, string outDirectory,
        ExportStats stats, ExportProgress? onProgress, Dictionary<Guid, List<byte>>? sceneStreams,
        HashSet<Guid>? reachable, List<ExportRoot>? roots, PruningReport? outReport,
        List<ContentVariant> variants, bool includeShaderSource = false)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(stats);
        ArgumentNullException.ThrowIfNull(variants);
        onProgress?.Invoke("Staging scenes...", 0.65f);
        if (!FileSystem.CreateDirectory(outDirectory))
        {
            return Result.Fail(ErrorCode.NotSupported);
        }

        // The staging folder is this export's alone: what an export that failed left in it (a crash,
        // say) would be packed with these scenes, so it starts empty, and it goes on every way out.
        string stagingDirectory = IoPath.Join(outDirectory, ".stage-scenes");
        _ = FileSystem.RemoveDirectoryRecursive(stagingDirectory);
        _ = FileSystem.CreateDirectory(stagingDirectory);
        try
        {
            return ExportContentStaged(project, outDirectory, stagingDirectory, stats, onProgress,
                sceneStreams, reachable, roots, outReport, variants, includeShaderSource);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(stagingDirectory);
        }
    }

    /// The whole project cooked, the variants cooked, and the content exported.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "An export cooks through the serializable registry; see open question 6.")]
    public static Result ExportProject(EditorProject project, string outDirectory,
        BuilderRegistry builders, bool rebuild, ExportStats? outStats = null,
        ExportProgress? onProgress = null, Dictionary<Guid, List<byte>>? sceneStreams = null,
        List<ContentVariant>? variants = null, bool includeShaderSource = false)
    {
        ArgumentNullException.ThrowIfNull(project);
        ExportStats stats = new ExportStats();
        try
        {
            onProgress?.Invoke("Cooking content...", 0.05f);
            {
                NativeFileSystem sourcesMount = new NativeFileSystem(project.SourcesRoot());
                project.LinkSourceFolders(sourcesMount);
                NativeFileSystem cacheMount = new NativeFileSystem(project.CacheRoot());
                using JobSystem jobs = new JobSystem();
                CookDriver driver = new CookDriver(project.SourceDb, project.CookedDb, builders,
                    sourcesMount, cacheMount, jobs);
                CookPlan plan = new CookPlan();
                driver.Plan(plan, rebuild);
                CookProgress progress = new CookProgress
                {
                    OnItem = (done, total, path, ok) =>
                        ReportCookStep(onProgress, done, total, path),
                };
                CookStats cookStats = new CookStats();
                driver.Execute(plan, cookStats, progress);
                stats.Cooked = cookStats.Cooked;
                stats.CookFailed = cookStats.Failed;
                if (cookStats.Failed > 0)
                {
                    GlobalLogger.Log(LogLevel.Error,
                        $"Export: aborting - the cook has {cookStats.Failed} failure(s)");
                    return Result.Fail(ErrorCode.Internal);
                }
            }

            List<ContentVariant> effective = [];
            if (variants != null)
            {
                effective.AddRange(variants);
            }

            if ((effective.Count > 0)
                && CookVariantTargets(project, builders, effective, rebuild, onProgress).IsError)
            {
                GlobalLogger.Log(LogLevel.Error, $"Export: aborting - a variant cook failed");
                return Result.Fail(ErrorCode.Internal);
            }

            return ExportContent(project, outDirectory, stats, onProgress, sceneStreams, null, null,
                null, effective, includeShaderSource);
        }
        finally
        {
            if (outStats != null)
            {
                stats.CopyTo(outStats);
            }
        }
    }

    /// Why a preset may not export with the project's quality levels (its level is not one of
    /// them), in `refusal`; empty when it may.
    public static void PresetQualityRefusal(ProjectSettings settings, ExportPreset preset,
        out string refusal)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(preset);
        if ((preset.QualityLevelId == Guid.Empty) || settings.IsQualityLevel(preset.QualityLevelId))
        {
            refusal = string.Empty;
            return;
        }

        refusal = string.Format(CultureInfo.InvariantCulture,
            "preset '{0}' starts at a quality level the project does not list ({1}): add it to the project's quality levels, or pick one of them",
            preset.Name, preset.QualityLevelId);
    }

    /// A preset's own render resolution, window, orientation or quality level, over what the
    /// project's dist manifest says: the platform's values ship in its player.xml, the preset's
    /// level as the dist's default. Nothing to do when it overrides none; InvalidArgument when its
    /// level is not one of the project's.
    public static Result ApplyPresetOverrides(string outDirectory, ExportPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        if (!preset.OverridesRender && !preset.OverridesWindow && !preset.OverridesOrientation
            && (preset.QualityLevelId == Guid.Empty))
        {
            return Result.Ok;
        }

        NativeFileSystem mount = new NativeFileSystem(outDirectory);
        ProjectSettings dist = new ProjectSettings();
        Result read = ProjectManifest.Load(mount, dist, ProjectLayout.DistManifestFile);
        if (read.IsError)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Export: the dist manifest did not read back for the preset's overrides");
            return read;
        }

        if (preset.OverridesRender)
        {
            dist.RenderWidth = preset.RenderWidth;
            dist.RenderHeight = preset.RenderHeight;
            dist.RenderFit = preset.RenderFit;
        }

        if (preset.OverridesWindow)
        {
            dist.WindowWidth = preset.WindowWidth;
            dist.WindowHeight = preset.WindowHeight;
            dist.WindowMode = preset.WindowMode;
            dist.WindowResizable = preset.WindowResizable;
            dist.PresentMode = preset.PresentMode;
        }

        if (preset.OverridesOrientation)
        {
            dist.Orientation = preset.Orientation;
        }

        if (preset.QualityLevelId != Guid.Empty)
        {
            PresetQualityRefusal(dist, preset, out string refusal);
            if (refusal.Length > 0)
            {
                GlobalLogger.Log(LogLevel.Error, $"Export: {refusal}");
                return Result.Fail(ErrorCode.InvalidArgument);
            }

            dist.DefaultQualityId = preset.QualityLevelId;
        }

        Result saved = ProjectManifest.Save(mount, dist, ProjectLayout.DistManifestFile);
        if (saved.IsError)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Export: failed to write the preset's overrides into the dist manifest");
        }

        return saved;
    }

    /// Exports one preset into &lt;outRoot&gt;/&lt;subdir&gt;: the template resolved, the content cooked and
    /// packed, whole or pruned to the closure when the preset asks and a scanner or a precomputed
    /// root set is at hand, the shader pack cooked from `dataRoot`, the player, the sidecars, the
    /// symbols when opted in, and the extra files staged. `contentOnly` stages what the game reads
    /// and no player: the content pak(s), player.xml and the shader pack, with no template needed
    /// (an Android app's assets, which its own build packs beside the player library).
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "An export cooks through the serializable registry; see open question 6.")]
    public static Result ExportOne(EditorProject project, ExportPreset preset,
        TemplateRegistry templates, BuilderRegistry builders, string outRoot, string dataRoot,
        bool rebuild, ExportResult? outResult = null, ExportProgress? onProgress = null,
        bool cook = true, Dictionary<Guid, List<byte>>? sceneStreams = null,
        SceneReferenceScanner? scanner = null, List<Guid>? precomputedReachableRoots = null,
        ExportPluginServices? hooks = null, PluginHost? plugins = null, bool contentOnly = false,
        List<Guid>? contentReach = null, IPlayerPublisher? publisher = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(preset);
        ArgumentNullException.ThrowIfNull(templates);
        ExportResult result = new ExportResult();
        try
        {
            return ExportOneInto(project, preset, templates, builders, outRoot, dataRoot, rebuild,
                result, onProgress, cook, sceneStreams, scanner, precomputedReachableRoots, hooks,
                plugins, contentOnly, contentReach, publisher);
        }
        finally
        {
            if (outResult != null)
            {
                result.CopyTo(outResult);
            }
        }
    }

    /// Every preset in turn; Ok only when all succeeded.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "An export cooks through the serializable registry; see open question 6.")]
    public static Result ExportAll(EditorProject project, List<ExportPreset> presets,
        TemplateRegistry templates, BuilderRegistry builders, string outRoot, string dataRoot,
        bool rebuild, ExportProgress? onProgress = null, bool cook = true,
        Dictionary<Guid, List<byte>>? sceneStreams = null, SceneReferenceScanner? scanner = null,
        List<Guid>? precomputedReachableRoots = null, ExportPluginServices? hooks = null,
        PluginHost? plugins = null, List<Guid>? contentReach = null,
        IPlayerPublisher? publisher = null)
    {
        ArgumentNullException.ThrowIfNull(presets);
        int ok = 0;
        int n = presets.Count;
        for (int i = 0; i < n; i++)
        {
            ExportPreset preset = presets[i];
            int index = i;
            void Scoped(string step, float fraction) =>
                onProgress?.Invoke($"{preset.Name}: {step}", (index + fraction) / n);

            ExportResult result = new ExportResult();
            if (ExportOne(project, preset, templates, builders, outRoot, dataRoot, rebuild, result,
                Scoped, cook, sceneStreams, scanner, precomputedReachableRoots, hooks, plugins,
                false, contentReach, publisher).IsOk)
            {
                ok++;
                GlobalLogger.Log(LogLevel.Information,
                    $"Export: exported '{preset.Name}' -> {result.OutputDirectory} ({result.FilesStaged} files staged)");
            }
            else
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Export: preset '{preset.Name}' failed{((result.Refusal.Length == 0) ? string.Empty : $": {result.Refusal}")}");
            }
        }

        return (ok == n) ? Result.Ok : Result.Fail(ErrorCode.Internal);
    }

    /// The cook occupies 0.05..0.60 of the export.
    private static void ReportCookStep(ExportProgress? onProgress, int done, int total, string path)
    {
        if (onProgress == null)
        {
            return;
        }

        float fraction = (total > 0) ? (0.05f + (done / (float)total * 0.55f)) : 0.6f;
        onProgress($"Cooking {path}", fraction);
    }

    /// ExportContent's body, with the staging folder made and removed by its caller.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "An export reads and writes assets through the serializable registry; see open question 6.")]
    private static Result ExportContentStaged(EditorProject project, string outDirectory,
        string stagingDirectory, ExportStats stats, ExportProgress? onProgress,
        Dictionary<Guid, List<byte>>? sceneStreams, HashSet<Guid>? reachable,
        List<ExportRoot>? roots, PruningReport? outReport, List<ContentVariant> variants,
        bool includeShaderSource)
    {
        NativeFileSystem stagingMount = new NativeFileSystem(stagingDirectory);
        List<string> droppedScenes = [];

        // Cooked products whose files are not packed: a shader replaced by a staged, stripped copy,
        // and a product whose source is gone (a plugin turned off, before a cook swept it), which
        // does not ship though a reference to it is kept as written.
        HashSet<string> leftOut = [];
        {
            SerializerFactory binary = (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase staging = new ContentDatabase(stagingMount, binary,
                ProjectLayout.CookedAssetExtension);
            List<Instance> scenes = [];
            ExportStaging.CollectScenes(project.SourceDb.RootGroup, scenes);
            int staged = 0;
            foreach (Instance scene in scenes)
            {
                if ((reachable != null) && !reachable.Contains(scene.Id))
                {
                    droppedScenes.Add(scene.GetPath());
                    continue;
                }

                if (!ExportStaging.StageScene(scene, staging, sceneStreams))
                {
                    GlobalLogger.Log(LogLevel.Error,
                        $"Export: failed to stage scene '{scene.GetPath()}'");
                    return Result.Fail(ErrorCode.Internal);
                }

                staged++;
            }

            stats.ScenesStaged = staged;

            // The project's custom shaders the dist ships: recorded for the shader pack step, which
            // cooks them to bytecode; staged without their HLSL unless the preset keeps it (the
            // project's own Cooked/ keeps its source for the editor, so a copy is staged).
            string shaderType = typeof(ShaderSource).FullName!;
            List<Instance> products = [];
            ExportStaging.CollectAllInstances(project.CookedDb.RootGroup, products);
            foreach (Instance product in products)
            {
                if (project.SourceDb.GetInstance(product.Id) == null)
                {
                    _ = leftOut.Add(product.GetPath());
                    continue;
                }

                if ((product.TypeName != shaderType)
                    || ((reachable != null) && !reachable.Contains(product.Id)))
                {
                    continue;
                }

                stats.Shaders.Add(product.Id);
                if (includeShaderSource)
                {
                    continue;
                }

                if (!ExportStaging.StageStrippedShader(product, staging))
                {
                    GlobalLogger.Log(LogLevel.Error,
                        $"Export: failed to stage shader '{product.GetPath()}'");
                    return Result.Fail(ErrorCode.Internal);
                }

                _ = leftOut.Add(product.GetPath());
            }
        }

        HashSet<string>? reachablePaths = null;
        int keptProducts = 0;
        List<string> droppedProducts = [];
        if (reachable != null)
        {
            reachablePaths = [];
            List<Instance> cooked = [];
            ExportStaging.CollectAllInstances(project.CookedDb.RootGroup, cooked);
            foreach (Instance product in cooked)
            {
                if (reachable.Contains(product.Id)
                    && (project.SourceDb.GetInstance(product.Id) != null))
                {
                    _ = reachablePaths.Add(product.GetPath());
                    keptProducts++;
                }
            }

            List<Instance> sources = [];
            ExportStaging.CollectAllInstances(project.SourceDb.RootGroup, sources);
            foreach (Instance source in sources)
            {
                if (!ExportStaging.IsSceneLike(source) && !reachable.Contains(source.Id))
                {
                    droppedProducts.Add(source.GetPath());
                }
            }
        }

        onProgress?.Invoke("Packing content...", 0.78f);
        List<ContentVariant> effective = [];
        if (variants.Count == 0)
        {
            VariantsForPlatform(project, BuildLayout.HostPlatformName, effective);
        }
        else
        {
            effective.AddRange(variants);
        }

        foreach (ContentVariant variant in effective)
        {
            PakBuilder pak = new PakBuilder();
            NativeFileSystem cookedMount = new NativeFileSystem(variant.CookedDir);
            int packed = stats.FilesPacked;
            if (!ExportStaging.PackTree(cookedMount, string.Empty, pak, ref packed, reachablePaths,
                    leftOut)
                || !ExportStaging.PackTree(stagingMount, string.Empty, pak, ref packed, null))
            {
                stats.FilesPacked = packed;
                GlobalLogger.Log(LogLevel.Error,
                    $"Export: packing failed for variant '{variant.PakName}'");
                return Result.Fail(ErrorCode.Internal);
            }

            stats.FilesPacked = packed;
            if (pak.Write(IoPath.Join(outDirectory, variant.PakName)).IsError)
            {
                GlobalLogger.Log(LogLevel.Error, $"Export: failed to write '{variant.PakName}'");
                return Result.Fail(ErrorCode.Internal);
            }
        }

        onProgress?.Invoke("Writing manifest...", 0.9f);
        {
            NativeFileSystem outMount = new NativeFileSystem(outDirectory);

            // Every setting, through the settings' own serialization: a hand-kept copy missed the
            // loading screen and the MSAA once already. A preset overriding the display or the
            // quality level rewrites it after (ApplyPresetOverrides).
            ProjectSettings dist = new ProjectSettings();
            if (ProjectManifest.Copy(project.Settings, dist).IsError)
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Export: failed to copy the project settings into the dist manifest");
                return Result.Fail(ErrorCode.Internal);
            }

            // The authoring machine's folders: nothing a player reads.
            dist.McpFolders.Clear();
            if (ProjectManifest.Save(outMount, dist, ProjectLayout.DistManifestFile).IsError)
            {
                GlobalLogger.Log(LogLevel.Error, $"Export: failed to write the dist manifest");
                return Result.Fail(ErrorCode.Internal);
            }
        }

        if (reachable != null)
        {
            PruningReport report = new PruningReport
            {
                Pruned = true,
                KeptCount = stats.ScenesStaged + keptProducts,
            };
            if (roots != null)
            {
                foreach (ExportRoot root in roots)
                {
                    report.Roots.Add(root.Clone());
                }
            }

            report.Dropped.AddRange(droppedScenes);
            report.Dropped.AddRange(droppedProducts);
            StringBuilder text = new StringBuilder();
            report.Format(text);
            GlobalLogger.Log(LogLevel.Information,
                $"Export: pruned dist: {report.KeptCount} kept, {report.Dropped.Count} dropped ({report.Roots.Count} root(s))");
            _ = FileSystem.WriteFile(IoPath.Join(outDirectory, "export-report.txt"),
                Encoding.UTF8.GetBytes(text.ToString()));
            report.CopyTo(outReport ?? new PruningReport());
        }

        return Result.Ok;
    }

    /// ExportOne's body, filling `result` the caller copies out.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "An export cooks through the serializable registry; see open question 6.")]
    private static Result ExportOneInto(EditorProject project, ExportPreset preset,
        TemplateRegistry templates, BuilderRegistry builders, string outRoot, string dataRoot,
        bool rebuild, ExportResult result, ExportProgress? onProgress, bool cook,
        Dictionary<Guid, List<byte>>? sceneStreams, SceneReferenceScanner? scanner,
        List<Guid>? precomputedReachableRoots, ExportPluginServices? hooks, PluginHost? plugins,
        bool contentOnly, List<Guid>? contentReach, IPlayerPublisher? publisher)
    {
        // A PUBLISHED PLAYER compiles the game in, whatever the preset's kind or template: it is the
        // player this platform's export ships when the caller publishes one. The host's template
        // stands in only for what the export reads of its plugins' packages, which are the same
        // files whichever platform the player is for.
        bool publish = (publisher != null) && !contentOnly
            && PlayerProject.Publishes(preset.Platform);
        bool web = ExportStaging.IsWebPlatform(preset.Platform);
        ExportTemplate? template = contentOnly
            ? null
            : (publish ? templates.Host(BuildLayout.HostPlatformName) : null)
                ?? templates.Resolve(preset);
        if ((template == null) && !contentOnly)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Export: no export template for preset '{preset.Name}' (platform '{preset.Platform}') - import one");
            return Result.Fail(ErrorCode.NotFound);
        }

        if ((template != null) && (template.EngineVersion.Length > 0)
            && (template.EngineVersion != EngineVersion.Version))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Export: template '{template.Id}' was built against engine {template.EngineVersion} but this build is {EngineVersion.Version} - exporting anyway");
            result.EngineVersionWarning = string.Format(CultureInfo.InvariantCulture,
                "Template '{0}' targets engine {1} (this build is {2}).", template.Id,
                template.EngineVersion, EngineVersion.Version);
        }

        // A preset starts at one of the project's quality levels, or the export would ship a level
        // the game's options menu does not know: refused before any cook.
        PresetQualityRefusal(project.Settings, preset, out string qualityRefusal);
        if (qualityRefusal.Length > 0)
        {
            result.Refusal = qualityRefusal;
            GlobalLogger.Log(LogLevel.Error, $"Export: {result.Refusal}");
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        // The player this dist runs, and whether the project's plugins let the export go ahead.
        PlayerChoice choice = new PlayerChoice();
        if (template != null)
        {
            ExportPlugins.ChoosePlayer(project, template, preset.Platform, choice, publish);
        }

        // The preset says which kind of export it is: a template export ships the template's player,
        // so a project that needs its own is refused and told so; a native export always ships the
        // game's own, which is built for the host's platform alone.
        if (!publish && (choice.Refusal.Length == 0) && (preset.Kind == ExportKind.Template)
            && choice.OwnPlayer)
        {
            choice.Refusal = string.Format(CultureInfo.InvariantCulture,
                "{0}, so the game needs its own player: make '{1}' a native export", choice.Reason,
                preset.Name);
        }

        if (!publish && (choice.Refusal.Length == 0) && (preset.Kind == ExportKind.Native)
            && !contentOnly)
        {
            if (preset.Platform != BuildLayout.HostPlatformName)
            {
                choice.Refusal = string.Format(CultureInfo.InvariantCulture,
                    "a native export ships the game's own player, which is built for {0} alone",
                    BuildLayout.HostPlatformName);
            }
            else if (!choice.OwnPlayer)
            {
                choice.OwnPlayer = true;
                choice.Reason = "the preset is a native export";
            }
        }

        if (choice.Refusal.Length > 0)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Export: preset '{preset.Name}': {choice.Refusal}");
            result.Refusal = choice.Refusal;
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        // An Android app: what its preset gives the app and what its build needs, before any cook.
        bool android = ExportAndroid.IsAndroidPlatform(preset.Platform) && !contentOnly;
        if (android)
        {
            if (ExportAndroid.CheckExport(project, preset, template, out string androidWhy)
                && choice.OwnPlayer)
            {
                androidWhy =
                    "a game with its own native packages does not export to Android yet: the project's player is not built for it";
            }

            if (androidWhy.Length > 0)
            {
                result.Refusal = androidWhy;
                GlobalLogger.Log(LogLevel.Error,
                    $"Export: preset '{preset.Name}': {result.Refusal}");
                return Result.Fail(ErrorCode.InvalidArgument);
            }
        }

        // A package of the project's is compiled into the project's own player, so that player
        // ships, built for the preset's config and newer than every file of the packages; the
        // template still gives the sidecars.
        string ownPlayer = string.Empty;
        if (choice.OwnPlayer && !publish)
        {
            string config = ProjectBuild.BuildConfigFor(preset.Config);
            Result fresh = ProjectBuild.FreshPlayer(project.Directory, project.Settings, config,
                out ownPlayer);
            if (fresh.IsError)
            {
                result.Refusal = string.Format(CultureInfo.InvariantCulture,
                    "the project's own player for {0} is {1}: Build Project first", config,
                    (fresh.Error == ErrorCode.NotFound)
                        ? "not built"
                        : "older than the project's packages");
                GlobalLogger.Log(LogLevel.Error,
                    $"Export: preset '{preset.Name}': {result.Refusal}");
                return fresh;
            }
        }

        if (publish)
        {
            result.PlayerReason = "the game is compiled into a player published for this export";
            GlobalLogger.Log(LogLevel.Information,
                $"Export: preset '{preset.Name}': a published player ({result.PlayerReason})");
        }
        else if (template != null)
        {
            result.PlayerReason = choice.Reason;
            GlobalLogger.Log(LogLevel.Information,
                $"Export: preset '{preset.Name}': {(choice.OwnPlayer ? "the project's own" : "the template's")} player ({choice.Reason})");
        }

        string subdir = (preset.OutputSubdir.Length == 0)
            ? ExportStaging.SanitizeName(preset.Name)
            : preset.OutputSubdir;
        result.OutputDirectory = IoPath.Join(outRoot, subdir);

        // THE PLAYER IS PUBLISHED BEFORE THE COOK, so a game that does not compile refuses the
        // export at once rather than after it; the publish goes to the export's own folder, emptied
        // so nothing of an earlier publish ships.
        string outName = (template != null)
            ? ExportStaging.PlayerOutputName(preset.Platform, preset.PlayerName, template.PlayerBinary)
            : string.Empty;

        // A published web player is a site whose page is index.html, which a server gives for the
        // folder; the name here is only its assembly's, as a desktop export would name it.
        if (publish && web)
        {
            outName = ExportStaging.PlayerOutputName(BuildLayout.HostPlatformName,
                preset.PlayerName, template!.PlayerBinary);
        }
        string publishDirectory = string.Empty;
        if (publish)
        {
            onProgress?.Invoke("Publishing the player...", 0.02f);
            publishDirectory = IoPath.Join(PlayerProject.Directory(project.Directory,
                preset.Platform), "publish");
            if (FileSystem.DirectoryExists(publishDirectory))
            {
                _ = FileSystem.RemoveDirectoryRecursive(publishDirectory);
            }

            string playerName = outName.EndsWith(".exe", StringComparison.Ordinal)
                ? outName[..^4]
                : outName;
            if (!publisher!.Publish(project, preset, dataRoot, playerName, publishDirectory,
                out string publishRefusal))
            {
                result.Refusal = publishRefusal;
                GlobalLogger.Log(LogLevel.Error,
                    $"Export: preset '{preset.Name}': {result.Refusal}");
                return Result.Fail(ErrorCode.Internal);
            }
        }

        _ = FileSystem.CreateDirectory(result.OutputDirectory);

        // An Android app carries the game inside it, so its content is exported into the app's work
        // folder (fresh each time) and the dist gets the app.
        string workDirectory = string.Empty;
        string contentDirectory = result.OutputDirectory;
        if (android)
        {
            workDirectory = ExportAndroid.WorkDirectory(project, preset);
            contentDirectory = IoPath.Join(workDirectory, "content");
            if (FileSystem.DirectoryExists(contentDirectory))
            {
                _ = FileSystem.RemoveDirectoryRecursive(contentDirectory);
            }

            if (!FileSystem.CreateDirectory(contentDirectory))
            {
                return Result.Fail(ErrorCode.Internal);
            }
        }

        bool prune = preset.PruneToReachable;
        if (prune && (scanner == null) && (precomputedReachableRoots == null))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Export: preset '{preset.Name}' requests pruning but no scene-reference scanner or precomputed root set was supplied - exporting everything");
            prune = false;
        }

        // A project with plugin content ships, when it does not prune, all of its own content and a
        // plugin's only where something reaches it (or it is flagged): the same reach, from every
        // record of its own. Without the scenes' references (no scanner, nothing found for it)
        // nothing is dropped, and that is said.
        bool reachPlugins = !prune && (project.PluginLinks.Count != 0);
        if (reachPlugins && (scanner == null) && (contentReach == null))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Export: preset '{preset.Name}': the plugins' content ships whole - no scene-reference scanner or reach was supplied to leave out what the game does not use");
            reachPlugins = false;
        }

        List<ContentVariant> variants = [];
        VariantsForPlatform(project, preset.Platform, variants);

        Result contentStatus = Result.Ok;
        if (prune || reachPlugins)
        {
            List<ExportRoot> seeds = [];
            if (prune)
            {
                CollectExportRoots(project, plugins, preset.Platform, seeds);
            }
            else
            {
                ContentRoots(project, plugins, preset.Platform, seeds);
            }

            List<Guid>? precomputed = prune ? precomputedReachableRoots : contentReach;
            List<Guid> planRoots = [];
            if (precomputed != null)
            {
                planRoots.AddRange(precomputed);
            }
            else
            {
                ExpandReachableRoots(project, seeds, scanner, planRoots);
            }

            List<Guid> reachableList = [];
            contentStatus = CookReachable(project, builders, planRoots.ToArray(), cook, rebuild,
                result.Content, reachableList, onProgress);
            if (contentStatus.IsOk)
            {
                contentStatus = CookVariantTargets(project, builders, variants, rebuild,
                    onProgress);
            }

            if (contentStatus.IsOk)
            {
                HashSet<Guid> reachable = [.. reachableList];
                contentStatus = ExportContent(project, contentDirectory, result.Content, onProgress,
                    sceneStreams, reachable, prune ? seeds : null, prune ? result.Pruning : null,
                    variants, preset.IncludeShaderSource);
            }
        }
        else if (cook)
        {
            contentStatus = ExportProject(project, contentDirectory, builders, rebuild,
                result.Content, onProgress, sceneStreams, variants, preset.IncludeShaderSource);
        }
        else
        {
            contentStatus = CookVariantTargets(project, builders, variants, rebuild, onProgress);
            if (contentStatus.IsOk)
            {
                contentStatus = ExportContent(project, contentDirectory, result.Content, onProgress,
                    sceneStreams, null, null, null, variants, preset.IncludeShaderSource);
            }
        }

        if (contentStatus.IsError)
        {
            return Result.Fail(ErrorCode.Internal);
        }

        if (ApplyPresetOverrides(contentDirectory, preset).IsError)
        {
            return Result.Fail(ErrorCode.Internal);
        }

        // The shaders of the plugins the project enables on the platform cook into the pack.
        List<string> pluginShaders = [];
        ExportStaging.PluginShaderFolders(project, dataRoot, preset.Platform, pluginShaders);

        if (contentOnly)
        {
            // What the game reads and no player: the shader pack beside the content, and done.
            if (ExportStaging.StageShaderPack(result.OutputDirectory, dataRoot, preset.Platform,
                project.CookedDb, result.Content.Shaders.ToArray(), pluginShaders,
                out int contentVariants)
                .IsError)
            {
                return Result.Fail(ErrorCode.Internal);
            }

            // The pack and the marker.
            result.FilesStaged += 2;
            GlobalLogger.Log(LogLevel.Information,
                $"Export: preset '{preset.Name}': content only, at '{result.OutputDirectory}' ({contentVariants} shader variants)");
            return Result.Ok;
        }

        if (android)
        {
            onProgress?.Invoke("Cooking shaders...", 0.88f);
            if (ExportStaging.StageShaderPack(contentDirectory, dataRoot, preset.Platform,
                project.CookedDb, result.Content.Shaders.ToArray(), pluginShaders,
                out int appVariants).IsError)
            {
                return Result.Fail(ErrorCode.Internal);
            }

            GlobalLogger.Log(LogLevel.Information,
                $"Export: the app's shader pack has {appVariants} variants");
            onProgress?.Invoke("Staging the Android app...", 0.9f);
            Result staged = ExportAndroid.StageApp(project, preset, template!, contentDirectory,
                dataRoot, workDirectory);
            if (staged.IsError)
            {
                return staged;
            }

            onProgress?.Invoke("Building the Android app with Gradle (this can take a while)...",
                0.92f);
            Result built = ExportAndroid.BuildApp(project, preset, template!, workDirectory,
                result.OutputDirectory, result);
            if (built.IsError)
            {
                return built;
            }

            // The pruning report beside the app, where a desktop dist has it.
            if (FileSystem.FileExists(IoPath.Join(contentDirectory, "export-report.txt")))
            {
                _ = ExportTemplates.CopyFile(contentDirectory, "export-report.txt",
                    result.OutputDirectory, "export-report.txt");
            }

            return Finish(project, preset, hooks, result, onProgress);
        }

        onProgress?.Invoke("Staging player...", 0.93f);
        if (publish)
        {
            string site = web
                ? IoPath.Join(publishDirectory, PlayerProject.WebSiteFolder)
                : publishDirectory;
            if (!StagePublished(site, result.OutputDirectory, preset.StageSymbols, result))
            {
                return Result.Fail(ErrorCode.Internal);
            }
        }
        else if (ownPlayer.Length > 0)
        {
            string? parent = IoPath.GetDirectoryName(ownPlayer);
            if (!ExportTemplates.CopyFile(parent ?? string.Empty, IoPath.GetFileName(ownPlayer),
                result.OutputDirectory, outName))
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Export: failed to stage the project's own player '{ownPlayer}'");
                return Result.Fail(ErrorCode.Internal);
            }
        }
        else if (!ExportTemplates.CopyFile(template!.Directory, template.PlayerBinary,
            result.OutputDirectory, outName))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Export: failed to stage player '{template.PlayerBinary}' from {template.Id}");
            return Result.Fail(ErrorCode.Internal);
        }

        if (!publish)
        {
            result.FilesStaged++;
        }

        onProgress?.Invoke("Cooking shaders...", 0.95f);
        {
            if (ExportStaging.StageShaderPack(result.OutputDirectory, dataRoot, preset.Platform,
                project.CookedDb, result.Content.Shaders.ToArray(), pluginShaders,
                out int shaderVariants)
                .IsError)
            {
                return Result.Fail(ErrorCode.Internal);
            }

            result.FilesStaged += 2;
            GlobalLogger.Log(LogLevel.Information,
                $"Export: staged Data/{Diligent.Shaders.ShaderSystemHost.ShaderPackPath} ({shaderVariants} variants)");
        }

        // A published player brought its own libraries and symbols; a copied one takes the
        // template's.
        List<string> sidecars = publish ? [] : template!.Sidecars;
        if (sidecars.Count > 0)
        {
            onProgress?.Invoke("Staging runtime libs...", 0.96f);
        }

        foreach (string sidecar in sidecars)
        {
            if (ExportStaging.IsDxcRuntimeLib(sidecar))
            {
                GlobalLogger.Log(LogLevel.Information,
                    $"Export: omitting DXC sidecar '{sidecar}' (dist renders from the cooked shader pack)");
                continue;
            }

            if (ExportTemplates.CopyFile(template!.Directory, sidecar, result.OutputDirectory,
                sidecar))
            {
                result.FilesStaged++;
            }
            else
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Export: sidecar '{sidecar}' not found in template '{template.Id}'");
            }
        }

        if (preset.StageSymbols && !publish)
        {
            foreach (string symbol in template!.Symbols)
            {
                if (ExportTemplates.CopyFile(template.Directory, symbol, result.OutputDirectory,
                    symbol))
                {
                    result.FilesStaged++;
                }
                else
                {
                    GlobalLogger.Log(LogLevel.Warning,
                        $"Export: symbol file '{symbol}' not found in template '{template.Id}'");
                }
            }
        }

        // The deploy files of the plugins the project enables on this platform, beside the player.
        int filesStaged = result.FilesStaged;
        bool deployed = ExportPlugins.StageDeployFiles(project, template!, choice, preset.Platform,
            result.OutputDirectory, ref filesStaged);
        result.FilesStaged = filesStaged;
        if (!deployed)
        {
            result.Refusal = "a plugin's deploy file is missing (see the log)";
            return Result.Fail(ErrorCode.NotFound);
        }

        return Finish(project, preset, hooks, result, onProgress);
    }

    /// The published player beside the content: every file the publish made, but the DXC compiler
    /// (the dist renders from the cooked shader pack) and the symbols unless the preset asks for
    /// them.
    private static bool StagePublished(string publishDirectory, string outDirectory,
        bool symbols, ExportResult result)
    {
        bool ok = true;
        CopyTree(publishDirectory, outDirectory, string.Empty, symbols, result, ref ok);
        return ok;
    }

    private static void CopyTree(string from, string to, string relative, bool symbols,
        ExportResult result, ref bool ok)
    {
        List<(string Name, bool Folder)> entries = [];
        _ = FileSystem.ListDirectory(IoPath.Join(from, relative), (name, isDirectory) =>
        {
            string entry = name.ToString();
            if ((entry != ".") && (entry != ".."))
            {
                entries.Add((entry, isDirectory));
            }
        });

        foreach ((string name, bool folder) in entries)
        {
            string path = (relative.Length == 0) ? name : IoPath.Join(relative, name);
            if (folder)
            {
                _ = FileSystem.CreateDirectory(IoPath.Join(to, path));
                CopyTree(from, to, path, symbols, result, ref ok);
                continue;
            }

            if (ExportStaging.IsDxcRuntimeLib(name)
                || (!symbols && (name.EndsWith(".pdb", StringComparison.Ordinal)
                    || name.EndsWith(".dbg", StringComparison.Ordinal))))
            {
                continue;
            }

            if (ExportTemplates.CopyFile(from, path, to, path))
            {
                result.FilesStaged++;
            }
            else
            {
                GlobalLogger.Log(LogLevel.Error, $"Export: failed to stage '{path}' of the player");
                ok = false;
            }
        }
    }

    /// The dist's last steps, whichever player it runs: the preset's extra files, then the project's
    /// plugins' export hooks.
    private static Result Finish(EditorProject project, ExportPreset preset,
        ExportPluginServices? hooks, ExportResult result, ExportProgress? onProgress)
    {
        foreach (string extra in preset.AdditionalFiles)
        {
            if (ExportTemplates.CopyFile(project.Directory, extra, result.OutputDirectory,
                IoPath.GetFileName(extra)))
            {
                result.FilesStaged++;
            }
            else
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Export: additional file '{extra}' not found");
            }
        }

        // The project's plugins' export hooks, over the staged dist.
        if ((hooks != null) && (hooks.Count > 0))
        {
            onProgress?.Invoke("Running the plugins' export hooks...", 0.99f);
            ExportHookContext context = new ExportHookContext(project, preset,
                result.OutputDirectory);
            if (!hooks.Run(context, out string failure))
            {
                result.Refusal = $"export hook {failure}";
                GlobalLogger.Log(LogLevel.Error,
                    $"Export: preset '{preset.Name}': {result.Refusal}");
                return Result.Fail(ErrorCode.Internal);
            }
        }

        onProgress?.Invoke("Done", 1.0f);
        return Result.Ok;
    }
}
