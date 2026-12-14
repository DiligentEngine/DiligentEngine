using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Engine.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.VFS;

namespace Diligent.Editor.Mcp;

/// asset_uses: the REVERSE dependency query, "what uses this asset". Required reading before any
/// destructive change: the agent sees every direct user and the kind of each edge before it breaks
/// one.
///
/// Edges come from the SAME sources the engine uses, computed LIVE, never a cached graph: a
/// buildable asset's builder ScanDependencies, exactly what the cook hashes, as `reads` (content
/// consumed at cook time) and `references` (the product's runtime refs); a scene's or prefab's
/// component Refs and prefab instances through the full manager scan; and the manifest's own guid
/// fields. Direct users only: re-run on a user to walk the chain.
public static class AssetUsesTool
{
    [RequiresUnreferencedCode("The use scan walks scenes and settings by reflection.")]
    public static void Register(McpServer server, ProjectSession session, BuilderRegistry builders)
    {
        ArgumentNullException.ThrowIfNull(server);
        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Str("guid", "the asset guid (canonical 8-4-4-4-12 form)", true);
        server.RegisterTool("asset_uses",
            "REVERSE dependency query: every DIRECT user of an asset, with the edge kind - 'reads' (an asset's cook consumes its content), 'references' (an asset's cooked product refers to it at runtime), 'scene-resource' (a scene/prefab component references it), 'prefab-instance' (a scene/prefab instantiates it), plus any project-settings fields pointing at it (default scene, startup behaviour, ...). Computed live from the source database. Call this BEFORE deleting, renaming, or moving an asset; an empty result means nothing in the source database or project settings points at it. Direct users only - re-run on a user to walk the chain.",
            schema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Uses(session, builders, arguments, outResult, out outError)));
    }

    /// What uses `id`, as asset_uses reports it: each direct user's "group/name" and each manifest
    /// field naming it. What asset_delete refuses over.
    [RequiresUnreferencedCode("The use scan walks scenes and settings by reflection.")]
    public static void DirectUsers(ProjectSession session, BuilderRegistry builders, Guid id,
        List<string> outUsers, List<string> outSettings)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(outUsers);
        ArgumentNullException.ThrowIfNull(outSettings);
        ContentDatabase db = session.Project!.SourceDb;
        NativeFileSystem sourcesMount = new NativeFileSystem(session.Project.SourcesRoot());
        session.Project.LinkSourceFolders(sourcesMount);
        List<Use> uses = [];
        Collect(db.RootGroup, string.Empty, id, db, builders, sourcesMount, uses);
        foreach (Use use in uses)
        {
            outUsers.Add((use.Group.Length == 0)
                ? use.User.Name
                : $"{use.Group}/{use.User.Name}");
        }

        SettingsUsesOf(session, id, outSettings);
    }

    /// The settings naming `id`: the project's, each by the setting's name as project_info and
    /// project_settings_set know it, then those of the plugins the session loaded, each as
    /// `&lt;plugin&gt;.&lt;setting&gt;` (plugin_list's id and the name plugin_settings_set takes).
    /// A list setting is named once.
    [RequiresUnreferencedCode("Walks settings by reflection.")]
    public static void SettingsUsesOf(ProjectSession session, Guid id, List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(outNames);
        void Name(string name)
        {
            if ((outNames.Count == 0) || (outNames[^1] != name))
            {
                outNames.Add(name);
            }
        }

        SettingFields.ForEachAsset(session.Project!.Settings, (key, settingId) =>
        {
            if (settingId == id)
            {
                Name(key);
            }
        });
        SettingFields.ForEachPluginAsset(session.Plugins, (plugin, key, settingId) =>
        {
            if (settingId == id)
            {
                Name($"{plugin}.{key}");
            }
        });
    }

    [RequiresUnreferencedCode("The use scan walks scenes and settings by reflection.")]
    private static bool Uses(ProjectSession session, BuilderRegistry builders, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return false;
        }

        string guidText = McpTools.ArgString(arguments, "guid");
        StringBuilder error = new StringBuilder();
        if (!McpTools.ParseGuid(guidText, error, out Guid id))
        {
            outError = error.ToString();
            return false;
        }

        ContentDatabase db = session.Project!.SourceDb;
        Instance? target = db.GetInstance(id);
        if (target == null)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"no asset with guid '{guidText}' in the source database (asset_uses answers over source assets; use asset_list to find the right guid)");
            return false;
        }

        NativeFileSystem sourcesMount = new NativeFileSystem(session.Project.SourcesRoot());
        session.Project.LinkSourceFolders(sourcesMount);
        List<Use> uses = [];
        Collect(db.RootGroup, string.Empty, id, db, builders, sourcesMount, uses);

        JsonValue usedBy = JsonValue.MakeArray();
        foreach (Use use in uses)
        {
            JsonValue entry = McpTools.InstanceToJson(use.User);
            if (use.Group.Length > 0)
            {
                entry.Set("group", JsonValue.MakeString(use.Group));
            }

            JsonValue edges = JsonValue.MakeArray();
            foreach (string kind in use.Edges)
            {
                edges.Add(JsonValue.MakeString(kind));
            }

            entry.Set("edges", edges);
            usedBy.Add(entry);
        }

        // The manifest's own references (a scene can be in use by the project itself), then the
        // loaded plugins' settings, each as `<plugin>.<setting>`.
        JsonValue settingsUses = JsonValue.MakeArray();
        List<string> named = [];
        SettingsUsesOf(session, id, named);
        foreach (string name in named)
        {
            settingsUses.Add(JsonValue.MakeString(name));
        }

        outResult.Set("guid", McpTools.GuidToJson(target.Id));
        outResult.Set("name", JsonValue.MakeString(target.Name));
        outResult.Set("type", JsonValue.MakeString(target.TypeName));
        outResult.Set("useCount", JsonValue.MakeNumber(uses.Count));
        outResult.Set("usedBy", usedBy);
        outResult.Set("projectSettingsUses", settingsUses);
        return true;
    }

    /// Every source instance under `group`, depth first, with an edge to `target`.
    [RequiresUnreferencedCode("The use scan walks scenes by reflection.")]
    private static void Collect(Group group, string path, Guid target, ContentDatabase db,
        BuilderRegistry builders, IFileSystem sourcesMount, List<Use> outUses)
    {
        foreach (Instance instance in group.Instances)
        {
            if (instance.Id == target)
            {
                continue;
            }

            List<string> edges = [];
            if (McpTools.IsSceneDocument(instance) || McpTools.IsPrefabDocument(instance))
            {
                List<Guid> resources = [];
                List<Guid> prefabs = [];
                _ = SceneReferences.Collect(instance, db, resources, prefabs);
                if (SceneReferences.Contains(resources, target))
                {
                    edges.Add("scene-resource");
                }

                if (SceneReferences.Contains(prefabs, target))
                {
                    edges.Add("prefab-instance");
                }
            }
            else
            {
                IAssetBuilder? builder = builders.FindByTypeName(instance.TypeName);
                Asset? asset = (builder != null) ? McpTools.AsAsset(instance.ReadObject()) : null;
                if (asset != null)
                {
                    AssetBuildContext scanContext = new AssetBuildContext
                    {
                        Sources = sourcesMount,
                        Database = db,
                    };
                    AssetDependencies deps = new AssetDependencies();
                    builder!.ScanDependencies(asset, scanContext, deps);
                    if (SceneReferences.Contains(deps.Reads, target))
                    {
                        edges.Add("reads");
                    }

                    if (SceneReferences.Contains(deps.References, target))
                    {
                        edges.Add("references");
                    }
                }
            }

            if (edges.Count > 0)
            {
                outUses.Add(new Use(instance, path, edges));
            }
        }

        foreach (Group child in group.Groups)
        {
            Collect(child, (path.Length > 0) ? $"{path}/{child.Name}" : child.Name, target, db,
                builders, sourcesMount, outUses);
        }
    }

    /// One direct user: the instance, its group path, and every edge kind it holds.
    private sealed class Use
    {
        public Use(Instance user, string group, List<string> edges)
        {
            User = user;
            Group = group;
            Edges = edges;
        }

        public Instance User { get; }

        public string Group { get; }

        public List<string> Edges { get; }
    }
}
