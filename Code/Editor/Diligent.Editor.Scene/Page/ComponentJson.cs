using System;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Editor.Mcp;
using Diligent.Json;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

/// The scene's half of the JSON the MCP tools speak (FieldJson, in Editor.Mcp, is the values'): an
/// entity found by what an agent names it with, and a behaviour value.
///
/// THE BEEF'S SCRIPT VALUES ARE GONE with its script runtime: a behaviour is compiled C# here and
/// its tunables carry a `BehaviorValue`, so this writes that. An entity value is the scene's own
/// (the Beef's could name another scene, which its script runtime needed and this does not).
public static class ComponentJson
{
    /// An entity by guid, slash path or name; invalid when none.
    public static EntityHandle FindEntity(Diligent.Scenes.Scene scene, string text)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(text);

        if (Guid.TryParse(text, out Guid id))
        {
            return scene.FindEntity(id);
        }

        return text.Contains('/', StringComparison.Ordinal)
            ? scene.FindEntityByPath(text)
            : scene.FindEntityByName(text);
    }

    /// A behaviour value as JSON; an entity the scene holds by its guid, whether the value is a live
    /// instance's handle or an authored override's guid.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches BehaviorValueJson.Of, which reflects; see open question 6.")]
    public static JsonValue BehaviorJson(BehaviorValue value, Diligent.Scenes.Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (value.Kind == BehaviorValueKind.Entity)
        {
            EntityHandle entity = value.AsEntity();
            if (scene.IsValid(entity))
            {
                return FieldJson.GuidJson(scene.GetEntityId(entity));
            }
        }

        return BehaviorValueJson.Of(value);
    }
}
