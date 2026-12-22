using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Behavior.Resource;
using Diligent.Content;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Cook;
using Diligent.Pipeline.Core;
using Diligent.Runtime;
using Diligent.VFS;

namespace Diligent.Editor.Mcp;

/// project_health: one call = "is this project sound". Sweeps the whole source database with the
/// SAME live machinery the other tools trust: dangling references (every forward edge whose target
/// no longer exists in the source database), broken sources (a buildable asset whose envelope no
/// longer deserializes, a scene whose stream no longer loads), and the cook state (the plan's dirty
/// split, orphaned products, sources with no builder, and records whose last cook FAILED). `sound`
/// is true only when nothing is broken: dirty is normal workflow state and never unsounds a project.
public static class ProjectHealthTool
{
    /// How many tools Register registers (part of EngineTools.EngineToolCount).
    public const int ToolCount = 1;

    [RequiresUnreferencedCode(
        "The sweep scans scene references, which walks every manager's components.")]
    public static void Register(McpServer server, ProjectSession session, BuilderRegistry builders,
        BehaviorClassCatalog classes)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(classes);
        server.RegisterTool("project_health",
            "Full project soundness sweep: dangling references (any asset/scene/settings edge whose target is missing from the source database), sources that no longer deserialize, scenes/prefabs that no longer load, plus the cook state (dirty vs up-to-date, orphaned products, sources with no builder, last-cook failures), and behaviour classes a scene, prefab or the project's run behaviour names that the game's code does not register, or of the wrong kind (behaviorClasses; behaviorClassesChecked is false when no game code is loaded in this host). Also lists warnings (without flipping sound): what an asset's builder flags as a likely mistake though it cooks, such as a sound cue with no clip. Returns sound=true only when nothing is broken; a dirty count alone is normal - run asset_cook to clear it. A plugin's content (Plugins/<id>) adds pluginIdClashes, a guid its record shares with another (answering: the one a reference reaches), and pluginReferences, its asset referring to one outside its plugin and those it depends on. Call after destructive changes (delete/rename) or before an export to catch breakage early; fix dangling refs by re-pointing or restoring the missing asset (asset_uses on the missing guid's users shows impact).",
            new SchemaBuilder().Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Health(session, builders, classes, outResult,
                    out outError)));
    }

    [RequiresUnreferencedCode(
        "The sweep scans scene references, which respawns prefab instances and walks every manager's components.")]
    private static bool Health(ProjectSession session, BuilderRegistry builders,
        BehaviorClassCatalog classes, JsonValue outResult, out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return false;
        }

        EditorProject project = session.Project!;
        ContentDatabase db = project.SourceDb;
        NativeFileSystem sourcesMount = new NativeFileSystem(project.SourcesRoot());
        project.LinkSourceFolders(sourcesMount);

        Sweep sweep = new Sweep();
        SweepGroup(db.RootGroup, db, builders, sourcesMount, sweep);

        // With no game code loaded every class would read as missing: unchecked, and said so.
        bool classesChecked = classes.Registry.Count != 0;
        List<BehaviorClassProblem> classProblems = [];
        if (classesChecked)
        {
            BehaviorClassCheck.Run(project, classes, classProblems);
        }

        // Settings edges: manifest fields pointing at instances that no longer exist, and a loaded
        // plugin's as `<plugin>.<setting>`.
        JsonValue settingsDangling = JsonValue.MakeArray();
        SettingFields.ForEachAsset(project.Settings, (key, id) =>
        {
            if ((id != Guid.Empty) && (db.GetInstance(id) == null))
            {
                settingsDangling.Add(JsonValue.MakeString(key));
            }
        });
        string lastDangling = string.Empty;
        SettingFields.ForEachPluginAsset(session.Plugins, (plugin, key, id) =>
        {
            string name = $"{plugin}.{key}";
            if ((db.GetInstance(id) == null) && (name != lastDangling))
            {
                settingsDangling.Add(JsonValue.MakeString(name));
                lastDangling = name;
            }
        });

        // Cook state: the plan only, no build, plus the persisted records' failure flags.
        NativeFileSystem cacheMount = new NativeFileSystem(project.CacheRoot());
        CookDriver driver = new CookDriver(db, project.CookedDb, builders, sourcesMount,
            cacheMount);
        CookPlan plan = new CookPlan();
        driver.Plan(plan);
        int failedCooks = 0;
        driver.Db.ForEach(record =>
        {
            if (record.Failed)
            {
                failedCooks++;
            }
        });

        JsonValue dangling = JsonValue.MakeArray();
        foreach (Dangling d in sweep.DanglingRefs)
        {
            JsonValue entry = JsonValue.MakeObject();
            entry.Set("from", McpTools.InstanceToJson(d.From!));
            entry.Set("to", McpTools.GuidToJson(d.To));
            entry.Set("edge", JsonValue.MakeString(d.Edge));
            dangling.Add(entry);
        }

        // The plugins' content: a guid a plugin's record shares with the project or another
        // plugin (the one that answers named first), and a plugin's asset referring to one neither
        // its own plugin nor one it depends on holds.
        JsonValue idClashes = JsonValue.MakeArray();
        foreach (ContentDatabase.DuplicateId duplicate in db.DuplicateIds)
        {
            if (!ContentPluginOf(duplicate.Answering, out _)
                && !ContentPluginOf(duplicate.Other, out _))
            {
                continue;
            }

            JsonValue entry = JsonValue.MakeObject();
            entry.Set("guid", McpTools.GuidToJson(duplicate.Id));
            entry.Set("answering", JsonValue.MakeString(duplicate.Answering));
            entry.Set("other", JsonValue.MakeString(duplicate.Other));
            idClashes.Add(entry);
        }

        JsonValue pluginReferences = JsonValue.MakeArray();
        foreach ((Instance from, Guid to) edge in sweep.PluginEdges)
        {
            Instance? target = db.GetInstance(edge.to);
            if (target == null)
            {
                continue; // dangling, said above
            }

            _ = ContentPluginOf(edge.from.GetPath(), out string from);
            string toPlugin = ContentPluginOf(target.GetPath(), out string to)
                ? to
                : string.Empty;
            if (PluginMayReach(session.Plugins, from, toPlugin))
            {
                continue;
            }

            JsonValue entry = JsonValue.MakeObject();
            entry.Set("from", McpTools.InstanceToJson(edge.from));
            entry.Set("to", McpTools.InstanceToJson(target));
            entry.Set("plugin", JsonValue.MakeString(from));
            string reason = (toPlugin.Length == 0)
                ? $"plugin '{from}' refers to the project's own asset"
                : $"plugin '{from}' refers to plugin '{toPlugin}', which it does not depend on";
            entry.Set("reason", JsonValue.MakeString(reason));
            pluginReferences.Add(entry);
        }

        bool sound = (sweep.DanglingRefs.Count == 0) && (sweep.Undeserializable.Count == 0)
            && (sweep.UnreadableScenes.Count == 0) && (settingsDangling.Count == 0)
            && (plan.Orphans.Count == 0) && (failedCooks == 0) && (idClashes.Count == 0)
            && (pluginReferences.Count == 0) && (classProblems.Count == 0);

        outResult.Set("sound", JsonValue.MakeBool(sound));
        outResult.Set("danglingRefs", dangling);
        outResult.Set("projectSettingsDangling", settingsDangling);
        outResult.Set("undeserializable", Instances(sweep.Undeserializable));
        outResult.Set("unreadableScenes", Instances(sweep.UnreadableScenes));
        JsonValue behaviorClasses = JsonValue.MakeArray();
        foreach (BehaviorClassProblem problem in classProblems)
        {
            JsonValue entry = (problem.Source != null)
                ? McpTools.InstanceToJson(problem.Source)
                : JsonValue.MakeObject();
            entry.Set("where", JsonValue.MakeString(problem.Where));
            entry.Set("class", JsonValue.MakeString(problem.ClassName));
            entry.Set("problem", JsonValue.MakeString(problem.Problem));
            behaviorClasses.Add(entry);
        }

        outResult.Set("behaviorClasses", behaviorClasses);
        outResult.Set("behaviorClassesChecked", JsonValue.MakeBool(classesChecked));
        JsonValue warnings = JsonValue.MakeArray();
        foreach (Warning warning in sweep.Warnings)
        {
            JsonValue entry = McpTools.InstanceToJson(warning.Asset!);
            entry.Set("message", JsonValue.MakeString(warning.Message));
            warnings.Add(entry);
        }

        outResult.Set("warnings", warnings); // likely mistakes that still cook
        outResult.Set("dirty", JsonValue.MakeNumber(plan.Dirty.Count));
        outResult.Set("upToDate", JsonValue.MakeNumber(plan.UpToDate));
        outResult.Set("orphans", JsonValue.MakeNumber(plan.Orphans.Count));
        outResult.Set("unbuildable", JsonValue.MakeNumber(sweep.Unbuildable));
        outResult.Set("failedCooks", JsonValue.MakeNumber(failedCooks));
        outResult.Set("pluginIdClashes", idClashes);
        outResult.Set("pluginReferences", pluginReferences);
        return true;
    }

    /// The plugin whose linked content holds the record at `path` (Plugins/&lt;id&gt;/...), into
    /// `outPlugin`; false for one of the project's own.
    private static bool ContentPluginOf(string path, out string outPlugin)
    {
        outPlugin = string.Empty;
        if (!SourcePath.AfterFolder(path, ProjectLayout.PluginContentGroup,
            out ReadOnlySpan<char> rest) || rest.IsEmpty)
        {
            return false;
        }

        int slash = rest.IndexOf('/');
        if (slash < 0)
        {
            return false;
        }

        outPlugin = rest[..slash].ToString();
        return true;
    }

    /// Whether plugin `from`'s assets may refer to plugin `to`'s (empty: the project's own): its
    /// own, and those of the plugins it depends on (by id, or as a provider of a slot it depends
    /// on).
    private static bool PluginMayReach(PluginHost? plugins, string from, string to)
    {
        if (from == to)
        {
            return true;
        }

        PluginManifest? manifest = plugins?.Manifest(from);
        PluginManifest? target = plugins?.Manifest(to);
        if ((manifest == null) || (to.Length == 0))
        {
            return false;
        }

        foreach (PluginDependency dependency in manifest.DependsOn)
        {
            if (!dependency.IsSlot && (dependency.Id == to))
            {
                return true;
            }

            if (dependency.IsSlot && (target != null))
            {
                foreach (string slot in target.Provides)
                {
                    if (slot == dependency.Slot)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static void AppendPluginEdges(Instance from, List<Guid> targets, Sweep sweep)
    {
        if (!ContentPluginOf(from.GetPath(), out _))
        {
            return;
        }

        foreach (Guid id in targets)
        {
            if (id != Guid.Empty)
            {
                sweep.PluginEdges.Add((from, id));
            }
        }
    }

    private static JsonValue Instances(List<Instance> instances)
    {
        JsonValue array = JsonValue.MakeArray();
        foreach (Instance instance in instances)
        {
            array.Add(McpTools.InstanceToJson(instance));
        }

        return array;
    }

    private static void AppendDangling(Instance from, List<Guid> targets, string edge,
        ContentDatabase db, Sweep sweep)
    {
        foreach (Guid id in targets)
        {
            if ((id != Guid.Empty) && (db.GetInstance(id) == null))
            {
                sweep.DanglingRefs.Add(new Dangling { From = from, To = id, Edge = edge });
            }
        }
    }

    /// Depth first over every source instance's forward edges and deserializability.
    [RequiresUnreferencedCode("SceneReferences.Collect walks every manager's components.")]
    private static void SweepGroup(Group group, ContentDatabase db, BuilderRegistry builders,
        IFileSystem sourcesMount, Sweep sweep)
    {
        foreach (Instance instance in group.Instances)
        {
            if (McpTools.IsSceneDocument(instance) || McpTools.IsPrefabDocument(instance))
            {
                List<Guid> resources = [];
                List<Guid> prefabs = [];
                if (!SceneReferences.Collect(instance, db, resources, prefabs))
                {
                    sweep.UnreadableScenes.Add(instance);
                    continue;
                }

                AppendDangling(instance, resources, "scene-resource", db, sweep);
                AppendDangling(instance, prefabs, "prefab-instance", db, sweep);
                AppendPluginEdges(instance, resources, sweep);
                AppendPluginEdges(instance, prefabs, sweep);
                continue;
            }

            IAssetBuilder? builder = builders.FindByTypeName(instance.TypeName);
            if (builder == null)
            {
                sweep.Unbuildable++;
                continue;
            }

            Asset? asset = McpTools.AsAsset(instance.ReadObject());
            if (asset == null)
            {
                sweep.Undeserializable.Add(instance);
                continue;
            }

            // What its builder flags (a warning, not a break: the asset cooks).
            List<string> flagged = [];
            builder.Warnings(asset, flagged);
            foreach (string message in flagged)
            {
                sweep.Warnings.Add(new Warning { Asset = instance, Message = message });
            }

            AssetBuildContext scanContext = new AssetBuildContext
            {
                Sources = sourcesMount,
                Database = db,
            };
            AssetDependencies deps = new AssetDependencies();
            builder.ScanDependencies(asset, scanContext, deps);
            AppendDangling(instance, deps.Reads, "reads", db, sweep);
            AppendDangling(instance, deps.References, "references", db, sweep);
            AppendPluginEdges(instance, deps.Reads, sweep);
            AppendPluginEdges(instance, deps.References, sweep);
        }

        foreach (Group child in group.Groups)
        {
            SweepGroup(child, db, builders, sourcesMount, sweep);
        }
    }

    /// One broken forward edge: `From` points at `To`, which is not in the source database.
    private sealed class Dangling
    {
        public Instance? From;
        public Guid To;
        public string Edge = string.Empty;
    }

    /// What a builder flags in an asset as a likely mistake though it cooks.
    private sealed class Warning
    {
        public Instance? Asset;
        public string Message = string.Empty;
    }

    private sealed class Sweep
    {
        public List<Dangling> DanglingRefs { get; } = [];

        /// Buildable, but ReadObject fails.
        public List<Instance> Undeserializable { get; } = [];

        /// Scene or prefab whose stream does not load.
        public List<Instance> UnreadableScenes { get; } = [];

        /// What a builder flags as a likely mistake though it cooks (IAssetBuilder.Warnings).
        public List<Warning> Warnings { get; } = [];

        /// No registered builder; scenes and prefabs excluded, they stage rather than cook.
        public int Unbuildable;

        /// Every edge from a plugin's asset (one under Plugins/&lt;id&gt;), for the check of what
        /// it may reach.
        public List<(Instance from, Guid to)> PluginEdges { get; } = [];
    }
}
