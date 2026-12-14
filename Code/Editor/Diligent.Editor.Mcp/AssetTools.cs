using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Content;
using Diligent.Json;
using Diligent.Mcp;

// `Resource` names a namespace of the engine's too (Diligent.Resource), so the MCP type is spelled
// out where it is used as one.
using McpResource = Diligent.Mcp.Resource;

namespace Diligent.Editor.Mcp;

/// The open project's scene and prefab XML sources as a DYNAMIC resource set, listed live from the
/// source database: project://scene/&lt;guid&gt; and project://prefab/&lt;guid&gt;, read only, the text byte
/// identical to scene_read. Mutation stays with scene_write.
public static class ProjectResources
{
    public const string ScenePrefix = "project://scene/";

    public const string PrefabPrefix = "project://prefab/";

    public static void Register(McpServer server, ProjectSession session)
    {
        ArgumentNullException.ThrowIfNull(server);
        server.RegisterResourceProvider(new ResourceProvider(
            outResources => List(session, outResources),
            (string uri, out string outText, out string outError) =>
                Read(session, uri, out outText, out outError)));
    }

    private static void List(ProjectSession session, List<McpResource> outResources)
    {
        // No project open: the set is empty, not an error.
        if (!session.IsOpen)
        {
            return;
        }

        ListGroup(session.Project!.SourceDb.RootGroup, string.Empty, outResources);
    }

    private static void ListGroup(Group group, string path, List<McpResource> outResources)
    {
        foreach (Instance instance in group.Instances)
        {
            bool isScene = McpTools.IsSceneDocument(instance);
            if (!isScene && !McpTools.IsPrefabDocument(instance))
            {
                continue;
            }

            string uri = (isScene ? ScenePrefix : PrefabPrefix)
                + instance.Id.ToString("D", CultureInfo.InvariantCulture);
            string name = (path.Length > 0) ? $"{path}/{instance.Name}" : instance.Name;
            string description = string.Create(CultureInfo.InvariantCulture,
                $"{(isScene ? "scene" : "prefab")} source XML (read-only; author changes via {(isScene ? "scene_write" : "prefab_write")})");
            outResources.Add(new McpResource(uri, name, "application/xml", description));
        }

        foreach (Group child in group.Groups)
        {
            ListGroup(child, (path.Length > 0) ? $"{path}/{child.Name}" : child.Name, outResources);
        }
    }

    private static ResourceReadOutcome Read(ProjectSession session, string uri,
        out string outText, out string outError)
    {
        outText = string.Empty;
        outError = string.Empty;
        string guidText;
        if (uri.StartsWith(ScenePrefix, StringComparison.Ordinal))
        {
            guidText = uri[ScenePrefix.Length..];
        }
        else if (uri.StartsWith(PrefabPrefix, StringComparison.Ordinal))
        {
            guidText = uri[PrefabPrefix.Length..];
        }
        else
        {
            return ResourceReadOutcome.NotMine;
        }

        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return ResourceReadOutcome.Failed;
        }

        if (!Guid.TryParse(guidText, out Guid id))
        {
            outError = string.Create(CultureInfo.InvariantCulture, $"invalid guid in uri '{uri}'");
            return ResourceReadOutcome.Failed;
        }

        Instance? instance = session.Project!.SourceDb.GetInstance(id);
        if (instance == null)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"no scene/prefab with guid '{guidText}' (see resources/list)");
            return ResourceReadOutcome.Failed;
        }

        if (!McpTools.ReadSceneStream(instance, out outText))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"'{instance.Name}' has no stored scene stream");
            return ResourceReadOutcome.Failed;
        }

        return ResourceReadOutcome.Ok;
    }
}

/// asset_list / asset_info: the open project's content databases, read.
public static class AssetTools
{
    private static readonly string[] Databases = ["source", "cooked"];

    public static void Register(McpServer server, ProjectSession session)
    {
        ArgumentNullException.ThrowIfNull(server);
        SchemaBuilder listSchema = new SchemaBuilder();
        _ = listSchema.Enum("database", Databases, "which content database (default: source)");
        server.RegisterTool("asset_list",
            "List the assets in the open project's content database (guid, name, type, group; a plugin's content, under Plugins/<id>, adds plugin and readOnly).",
            listSchema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(List(session, arguments, outResult, out outError)));

        SchemaBuilder infoSchema = new SchemaBuilder();
        _ = infoSchema.Str("guid", "the asset guid (canonical 8-4-4-4-12 form)", true);
        _ = infoSchema.Enum("database", Databases, "which content database (default: source)");
        server.RegisterTool("asset_info",
            "Details about one asset in the open project, by guid (a plugin's adds plugin and readOnly).",
            infoSchema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Info(session, arguments, outResult, out outError)));
    }

    private static ContentDatabase PickDb(ProjectSession session, JsonValue arguments)
    {
        string which = McpTools.ArgString(arguments, "database");
        return (which == "cooked") ? session.Project!.CookedDb : session.Project!.SourceDb;
    }

    private static bool List(ProjectSession session, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return false;
        }

        JsonValue assets = JsonValue.MakeArray();
        Collect(PickDb(session, arguments).RootGroup, string.Empty, assets);
        outResult.Set("count", JsonValue.MakeNumber(assets.Count));
        outResult.Set("assets", assets);
        return true;
    }

    /// Every instance under `group`, depth first, as {guid, name, type, group?}.
    private static void Collect(Group group, string path, JsonValue outAssets)
    {
        foreach (Instance instance in group.Instances)
        {
            JsonValue entry = McpTools.InstanceToJson(instance);
            if (path.Length > 0)
            {
                entry.Set("group", JsonValue.MakeString(path));
            }

            McpTools.SetContentPlugin(instance, entry);
            outAssets.Add(entry);
        }

        foreach (Group child in group.Groups)
        {
            Collect(child, (path.Length > 0) ? $"{path}/{child.Name}" : child.Name, outAssets);
        }
    }

    private static bool Info(ProjectSession session, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return false;
        }

        string guidText = McpTools.ArgString(arguments, "guid");
        System.Text.StringBuilder error = new System.Text.StringBuilder();
        if (!McpTools.ParseGuid(guidText, error, out Guid id))
        {
            outError = error.ToString();
            return false;
        }

        Instance? instance = PickDb(session, arguments).GetInstance(id);
        if (instance == null)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"no asset with guid '{guidText}'");
            return false;
        }

        outResult.Set("guid", McpTools.GuidToJson(instance.Id));
        outResult.Set("name", JsonValue.MakeString(instance.Name));
        outResult.Set("type", JsonValue.MakeString(instance.TypeName));
        outResult.Set("group", JsonValue.MakeString(McpTools.GroupPath(instance.OwningGroup)));
        McpTools.SetContentPlugin(instance, outResult);
        return true;
    }
}
