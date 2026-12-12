using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;

namespace Diligent.Editor.Mcp;

/// asset_creators / asset_create: every asset kind the editor's File &gt; New makes, made by an agent.
/// The creators are the pipeline's (PipelineRegistration.RegisterAllCreators) and the host's
/// registry outlives the server; the work runs through the host's IProjectOperations, so the
/// editor's creation also requests the cook and sets a first scene as the default.
///
/// THE BEEF CARRIED A `Context` OBJECT per tool, owned by the first registration, because its
/// handler was a plain function pointer with a user data slot; a C# lambda closes over the session,
/// the registry and the operations, so the type is gone from every tool in this row.
public static class AssetCreateTools
{
    public static void Register(McpServer server, ProjectSession session,
        AssetCreatorRegistry creators, IProjectOperations operations)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(creators);
        server.RegisterTool("asset_creators",
            "Every kind of asset asset_create can make (what the editor's File > New offers): each creator's `label`, its menu `category`, the `type` it creates, and the `defaultGroup` its assets land in when no group is given. Imported kinds (textures, models, audio clips, fonts) come from asset_import instead.",
            new SchemaBuilder().Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                JsonValue items = JsonValue.MakeArray();
                foreach (AssetCreator creator in creators)
                {
                    JsonValue item = JsonValue.MakeObject();
                    item.Set("label", JsonValue.MakeString(creator.Label));
                    item.Set("category", JsonValue.MakeString(creator.Category));
                    item.Set("type", JsonValue.MakeString(creator.TypeName));
                    item.Set("defaultGroup", JsonValue.MakeString(creator.DefaultGroup));
                    items.Add(item);
                }

                outResult.Set("count", JsonValue.MakeNumber(creators.Count));
                outResult.Set("creators", items);
                return ToolOutcome.Answered;
            });

        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Str("creator",
            "the creator's label (asset_creators lists them), case-insensitive");
        _ = schema.Str("type", "or the asset type's full name, when one creator makes it");
        _ = schema.Str("name",
            "the asset's name, exact: a name already taken in the group is refused (default: the creator's own, made unique)");
        _ = schema.Str("group",
            "source-DB group path, slash joined, created when missing (default: the creator's defaultGroup)");
        server.RegisterTool("asset_create",
            "Create a new asset the way the editor's File > New does: a fresh instance seeded with its defaults (an input map with the default sets, a PBR material from the preset, a scene with a sun, a behaviour class from its starter). Name the creator by `creator` label or by `type`. Returns {guid, name, type, path}; read the asset with asset_info, edit it with the scene tools or its page, and call asset_cook before a runtime needs it (the editor host requests the cook itself).",
            schema.Build(), ToolAnnotations.Creates,
            (ToolCall call, JsonValue arguments, JsonValue outResult, out string outError) =>
                Create(session, creators, operations, call, arguments, outResult, out outError));
    }

    private static ToolOutcome Create(ProjectSession session, AssetCreatorRegistry creators,
        IProjectOperations operations, ToolCall call, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return ToolOutcome.Failed;
        }

        string label = McpTools.ArgString(arguments, "creator");
        string type = McpTools.ArgString(arguments, "type");
        AssetCreator? creator;
        if (label.Length > 0)
        {
            creator = creators.FindByLabel(label);
            if (creator == null)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"no creator labelled '{label}'; asset_creators lists them");
                return ToolOutcome.Failed;
            }
        }
        else if (type.Length > 0)
        {
            creator = creators.FindByType(type);
            if (creator == null)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"no single creator makes '{type}' (none, or several: pass `creator` by label); asset_creators lists them");
                return ToolOutcome.Failed;
            }
        }
        else
        {
            outError = "pass `creator` (a label) or `type`";
            return ToolOutcome.Failed;
        }

        CreateRequest request = new CreateRequest
        {
            Creator = creator,
            GroupPath = McpTools.ArgString(arguments, "group"),
            Name = McpTools.ArgString(arguments, "name"),
        };
        CreateOutcome done = new CreateOutcome();
        StringBuilder error = new StringBuilder();
        switch (operations.Create(call, request, done, error))
        {
            case OperationStep.Failed:
                outError = error.ToString();
                return ToolOutcome.Failed;

            // The host holds creation while a cook reads the databases.
            case OperationStep.NotYet:
                return ToolOutcome.NotFinished;
            default:
                break;
        }

        outResult.Set("guid", McpTools.GuidToJson(done.Id));
        outResult.Set("name", JsonValue.MakeString(done.Name));
        outResult.Set("type", JsonValue.MakeString(done.Type));
        outResult.Set("path", JsonValue.MakeString(done.Path));
        outResult.Set("creator", JsonValue.MakeString(creator.Label));
        return ToolOutcome.Answered;
    }
}

/// asset_delete: the Assets browser's Delete for an agent. Refused while anything still uses the
/// asset, by the same scan asset_uses runs, unless `force` says the breakage is meant; the host does
/// the rest (the editor closes the asset's page and waits out a cook). `deleteSource` also removes
/// its file under Sources/ when no other asset names that file, so an asset made again (a behaviour,
/// a project file) takes its old file name rather than "Name.2".
public static class AssetDeleteTool
{
    [RequiresUnreferencedCode("The use scan walks scenes and settings by reflection.")]
    public static void Register(McpServer server, ProjectSession session, BuilderRegistry builders,
        IProjectOperations operations)
    {
        ArgumentNullException.ThrowIfNull(server);
        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Str("guid", "the source asset to delete", true);
        _ = schema.Boolean("force",
            "delete even though something still uses it, leaving those references dangling (default false)");
        _ = schema.Boolean("deleteSource",
            "also remove its file under Sources/ when no other asset names it (default false)");
        server.RegisterTool("asset_delete",
            "Delete a source asset, as the editor's Assets browser does: its stored object and data files go, and the next cook sweeps its cooked product. The original file an import copied under Sources/ is NOT removed - it is an ordinary file - unless `deleteSource`, which removes it when no other asset names that file (a model's meshes share theirs). Refused while other assets or the project settings use it (the refusal names them, as asset_uses would); `force` deletes anyway. In the editor its open page closes first, and a running cook is waited out. Returns the deleted asset's identity.",
            schema.Build(), ToolAnnotations.Deletes,
            (ToolCall call, JsonValue arguments, JsonValue outResult, out string outError) =>
                Delete(session, builders, operations, call, arguments, outResult, out outError));
    }

    [RequiresUnreferencedCode("The use scan walks scenes and settings by reflection.")]
    private static ToolOutcome Delete(ProjectSession session, BuilderRegistry builders,
        IProjectOperations operations, ToolCall call, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return ToolOutcome.Failed;
        }

        StringBuilder error = new StringBuilder();
        if (!McpTools.ParseGuid(McpTools.ArgString(arguments, "guid"), error, out Guid id))
        {
            outError = error.ToString();
            return ToolOutcome.Failed;
        }

        Instance? instance = session.Project!.SourceDb.GetInstance(id);
        if (instance == null)
        {
            // A re-entered call whose delete already landed finds nothing: that is its success.
            if (call.State != null)
            {
                return ToolOutcome.Answered;
            }

            outError = string.Create(CultureInfo.InvariantCulture,
                $"no asset with guid {id} in the open project");
            return ToolOutcome.Failed;
        }

        // Checked once, on the first entry; a call waiting out a cook does not rescan.
        if ((call.State == null) && !McpTools.ArgBool(arguments, "force"))
        {
            List<string> users = [];
            List<string> settings = [];
            AssetUsesTool.DirectUsers(session, builders, id, users, settings);
            if ((users.Count > 0) || (settings.Count > 0))
            {
                StringBuilder refusal = new StringBuilder();
                _ = refusal.Append(CultureInfo.InvariantCulture,
                    $"refused - '{instance.Name}' is still used");
                if (users.Count > 0)
                {
                    _ = refusal.Append(" by ");
                    for (int i = 0; i < users.Count; i++)
                    {
                        _ = refusal.Append(CultureInfo.InvariantCulture,
                            $"{((i > 0) ? ", " : string.Empty)}'{users[i]}'");
                    }
                }

                if (settings.Count > 0)
                {
                    _ = refusal.Append((users.Count == 0)
                        ? " by the project settings: "
                        : "; and by the project settings: ");
                    for (int i = 0; i < settings.Count; i++)
                    {
                        _ = refusal.Append(CultureInfo.InvariantCulture,
                            $"{((i > 0) ? ", " : string.Empty)}{settings[i]}");
                    }
                }

                _ = refusal.Append(
                    ". Change those first, or pass force to delete anyway. Nothing was deleted.");
                outError = refusal.ToString();
                return ToolOutcome.Failed;
            }
        }

        outResult.Set("guid", McpTools.GuidToJson(instance.Id));
        outResult.Set("name", JsonValue.MakeString(instance.Name));
        outResult.Set("type", JsonValue.MakeString(instance.TypeName));

        // The source file, read before the asset goes: kept when another asset names it.
        string sourceName = instance.SourceName;
        bool deleteSource = McpTools.ArgBool(arguments, "deleteSource") && (sourceName.Length > 0);
        bool sourceShared = deleteSource
            && ImportPaths.SourcesCopyUsedByOther(instance.OwningGroup, sourceName, instance);
        switch (operations.Delete(call, id, error))
        {
            case OperationStep.Failed:
                outError = error.ToString();
                return ToolOutcome.Failed;
            case OperationStep.NotYet:
                return ToolOutcome.NotFinished;
            default:
                break;
        }

        outResult.Set("deleted", JsonValue.MakeBool(true));
        if (deleteSource)
        {
            string path = session.Project.SourceFile(sourceName);
            if (sourceShared)
            {
                outResult.Set("sourceKept", JsonValue.MakeString(string.Create(
                    CultureInfo.InvariantCulture, $"{sourceName} (another asset names it)")));
            }
            else if (FileSystem.FileExists(path) && !FileSystem.DeleteFile(path))
            {
                outResult.Set("sourceKept", JsonValue.MakeString(string.Create(
                    CultureInfo.InvariantCulture, $"{sourceName} (could not be removed)")));
            }
            else
            {
                outResult.Set("sourceDeleted", JsonValue.MakeString(sourceName));
            }
        }

        return ToolOutcome.Answered;
    }
}
