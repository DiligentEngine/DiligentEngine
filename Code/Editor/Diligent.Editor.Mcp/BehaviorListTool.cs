using System;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Json;
using Diligent.Mcp;

namespace Diligent.Editor.Mcp;

/// behavior_list: the behaviour classes the game's code declares, by the full type name a scene, a
/// prefab or the project names them by, each with its kind and its tunable properties.
///
/// The classes are what the registry holds, described from a fresh instance of each (the catalog),
/// so the list is the game as built: a class added in code appears after the game is rebuilt and
/// its code loaded again.
public static class BehaviorListTool
{
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches BehaviorListTool.List, which reflects; see open question 6.")]
    public static void Register(McpServer server, BehaviorClassCatalog classes)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(classes);
        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Str("kind",
            "only classes of this kind: Entity (an entity's behaviour), Scene (a scene's Level) or Run (the project's run behaviour)");
        server.RegisterTool("behavior_list",
            "LIST the behaviour classes the game's code declares. Each class has `name`, its full type name (\"Holdout.Enemies.Turret\"), which is what a scene's Behavior component, a scene's Level and the project's run behaviour name it by; `kind`, from the base it derives from: Entity (EntityBehavior, on an entity), Scene (SceneBehavior, a scene's Level) or Run (RunBehavior, the game's own object); and `properties`, its tunables with their value kinds and defaults, which a scene may override. Pass `kind` for one kind only. A class added in code appears here once the game is rebuilt and its code loaded again.",
            schema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(List(classes, arguments, outResult, out outError)));
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches BehaviorListTool.ClassJson, which reflects; see open question 6.")]
    private static bool List(BehaviorClassCatalog classes, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        outError = string.Empty;
        string kindText = McpTools.ArgString(arguments, "kind");
        BehaviorKind only = BehaviorKind.None;
        if ((kindText.Length != 0)
            && (!Enum.TryParse(kindText, true, out only) || (only == BehaviorKind.None)))
        {
            outError = $"`kind` is Entity, Scene or Run, not '{kindText}'";
            return false;
        }

        JsonValue list = JsonValue.MakeArray();
        foreach (string name in classes.Registry.Names)
        {
            BehaviorClass? found = classes.Find(name);
            if ((found == null) || ((only != BehaviorKind.None) && (found.Kind != only)))
            {
                continue;
            }

            list.Add(ClassJson(found));
        }

        outResult.Set("count", JsonValue.MakeNumber(list.Count));
        outResult.Set("classes", list);
        return true;
    }

    /// {name, kind, properties: [{name, kind, default, description?, assetType?}]}.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches BehaviorValueJson.Of, which reflects; see open question 6.")]
    private static JsonValue ClassJson(BehaviorClass found)
    {
        JsonValue json = JsonValue.MakeObject();
        json.Set("name", JsonValue.MakeString(found.ClassName));
        json.Set("kind", JsonValue.MakeString(found.Kind.ToString()));
        JsonValue properties = JsonValue.MakeArray();
        foreach (BehaviorPropertyDescriptor property in found.Properties)
        {
            JsonValue entry = JsonValue.MakeObject();
            entry.Set("name", JsonValue.MakeString(property.Name));
            entry.Set("kind", JsonValue.MakeString(property.Kind.ToString()));
            entry.Set("default", BehaviorValueJson.Of(property.Default));
            if (property.Description.Length != 0)
            {
                entry.Set("description", JsonValue.MakeString(property.Description));
            }

            if (property.AssetType.Length != 0)
            {
                entry.Set("assetType", JsonValue.MakeString(property.AssetType));
            }

            properties.Add(entry);
        }

        json.Set("properties", properties);
        return json;
    }
}
