using System;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Project;
using Diligent.Json;
using Diligent.Mcp;

namespace Diligent.Editor.Mcp;

/// asset_data_read / asset_data_write: any asset's stored object as the text its envelope holds, for
/// the data assets no other tool edits (an input map's actions and bindings, a material's
/// parameters, a physics material, a sound cue, a bus layout). The write reads the agent's text the
/// way a load reads the stored envelope, so what it accepts is exactly what the engine can load;
/// then it stores the object and announces the write, as scene_write does.
public static class AssetDataTools
{
    public static void Register(McpServer server, ProjectSession session)
    {
        ArgumentNullException.ThrowIfNull(server);
        SchemaBuilder readSchema = new SchemaBuilder();
        _ = readSchema.Str("guid", "the asset's guid (asset_list)", true);
        server.RegisterTool("asset_data_read",
            "An asset's stored object as its envelope's XML: its guid, its typeName, its source (the file an imported asset was made from; the object's own field is what counts), the dataVersions and the `payload` holding every field. Edit the payload and hand the whole text to asset_data_write. Enum fields are stored as numbers: type_info on the field's type names the cases. A scene's or prefab's content is not here (scene_read and prefab_read have it), nor is an imported asset's bulk data.",
            readSchema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                Instance? instance = Resolve(session, arguments, out outError);
                if (instance == null)
                {
                    return ToolOutcome.Failed;
                }

                IStream? stream = instance.OpenEnvelope();
                if (stream == null)
                {
                    outError = string.Create(CultureInfo.InvariantCulture,
                        $"'{instance.Name}' has no stored envelope");
                    return ToolOutcome.Failed;
                }

                try
                {
                    if (!McpTools.ReadAllText(stream, out string text))
                    {
                        outError = string.Create(CultureInfo.InvariantCulture,
                            $"could not read '{instance.Name}''s envelope");
                        return ToolOutcome.Failed;
                    }

                    Identity(instance, outResult);
                    outResult.Set("xml", JsonValue.MakeString(text));
                    return ToolOutcome.Answered;
                }
                finally
                {
                    (stream as IDisposable)?.Dispose();
                }
            });

        SchemaBuilder writeSchema = new SchemaBuilder();
        _ = writeSchema.Str("guid", "the asset's guid", true);
        _ = writeSchema.Str("xml",
            "the whole envelope, as asset_data_read gave it, with the payload edited", true);
        server.RegisterTool("asset_data_write",
            "Replace an asset's stored object with an edited envelope from asset_data_read. The text must name the same guid and typeName and carry this build's dataVersions, and its payload must read as that type the way a load reads it; anything else is refused and nothing changes. The object is stored normalized (every field, in its order), the editor told of the change (an open page reloads when clean), and a cook picks it up. asset_cook before a runtime needs it.",
            writeSchema.Build(), ToolAnnotations.Overwrites,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                Instance? instance = Resolve(session, arguments, out outError);
                if (instance == null)
                {
                    return ToolOutcome.Failed;
                }

                string xml = McpTools.ArgString(arguments, "xml");
                MemoryStream stream = new MemoryStream();
                _ = stream.Write(Encoding.UTF8.GetBytes(xml));
                _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
                StringBuilder reason = new StringBuilder();
                ISerializable? value = instance.ReadObjectFrom(stream, reason);
                if (value == null)
                {
                    outError = string.Create(CultureInfo.InvariantCulture,
                        $"refused - the text does not load as '{instance.Name}': {reason}. Nothing was written.");
                    return ToolOutcome.Failed;
                }

                Result written = instance.WriteObject(value);
                if (written.IsError)
                {
                    if (written.Error == ErrorCode.ReadOnly)
                    {
                        StringBuilder refused = new StringBuilder();
                        EditorProject.ReadOnlyContent(instance, refused);
                        outError = refused.ToString();
                    }
                    else
                    {
                        outError = string.Create(CultureInfo.InvariantCulture,
                            $"could not write '{instance.Name}'");
                    }

                    return ToolOutcome.Failed;
                }

                session.OnAssetWritten?.Invoke(instance.Id);
                Identity(instance, outResult);
                outResult.Set("written", JsonValue.MakeBool(true));
                return ToolOutcome.Answered;
            });
    }

    private static Instance? Resolve(ProjectSession session, JsonValue arguments,
        out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return null;
        }

        StringBuilder error = new StringBuilder();
        if (!McpTools.ParseGuid(McpTools.ArgString(arguments, "guid"), error, out Guid id))
        {
            outError = error.ToString();
            return null;
        }

        Instance? instance = session.Project!.SourceDb.GetInstance(id);
        if (instance == null)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"no asset with guid {id} in the open project");
        }

        return instance;
    }

    private static void Identity(Instance instance, JsonValue outResult)
    {
        outResult.Set("guid", McpTools.GuidToJson(instance.Id));
        outResult.Set("name", JsonValue.MakeString(instance.Name));
        outResult.Set("type", JsonValue.MakeString(instance.TypeName));
    }
}

/// asset_rename: the Assets browser's Rename for an agent. The asset keeps its guid, so everything
/// that references it still does; its cooked product and the default scene's path mirror follow
/// (EditorProject.RenameAsset). The host runs it through IProjectOperations.Rename (the editor waits
/// out a cook).
public static class AssetRenameTool
{
    public static void Register(McpServer server, ProjectSession session,
        IProjectOperations operations)
    {
        ArgumentNullException.ThrowIfNull(server);
        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Str("guid", "the source asset to rename", true);
        _ = schema.Str("name", "its new name, within the same group", true);
        server.RegisterTool("asset_rename",
            "Rename a source asset within its group, as the editor's Assets browser does. It keeps its guid, so whatever references it still does; its cooked product and the project's default scene path follow. Refused for a name a file cannot take (empty, any of /\\:*?\"<>|, a space at an end, a dot at its end) or one another asset in the group has. In the editor a running cook is waited out. Returns {guid, name, path}.",
            schema.Build(), ToolAnnotations.Adjusts,
            (ToolCall call, JsonValue arguments, JsonValue outResult, out string outError) =>
                Rename(session, operations, call, arguments, outResult, out outError));
    }

    private static ToolOutcome Rename(ProjectSession session, IProjectOperations operations,
        ToolCall call, JsonValue arguments, JsonValue outResult, out string outError)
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

        string name = McpTools.ArgString(arguments, "name");
        switch (operations.Rename(call, id, name, error))
        {
            case OperationStep.Failed:
                outError = error.ToString();
                return ToolOutcome.Failed;

            // Held while a cook reads the databases.
            case OperationStep.NotYet:
                return ToolOutcome.NotFinished;
            default:
                break;
        }

        Instance? instance = session.Project!.SourceDb.GetInstance(id);
        outResult.Set("guid", McpTools.GuidToJson(id));
        outResult.Set("name", JsonValue.MakeString((instance != null) ? instance.Name : name));
        outResult.Set("path",
            JsonValue.MakeString((instance != null) ? instance.GetPath() : string.Empty));
        return ToolOutcome.Answered;
    }
}
