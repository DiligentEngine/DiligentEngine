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

    /// A behaviour value as JSON.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A vector value's fields are walked by reflection; the editor is not trimmed.")]
    public static JsonValue BehaviorJson(BehaviorValue value, Diligent.Scenes.Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        switch (value.Kind)
        {
            case BehaviorValueKind.Bool:
                return JsonValue.MakeBool(value.AsBool());

            case BehaviorValueKind.Int:
                return JsonValue.MakeNumber(value.AsInt());

            case BehaviorValueKind.Float:
                return JsonValue.MakeNumber(value.AsFloat());

            case BehaviorValueKind.Text:
                return JsonValue.MakeString(value.AsText());

            case BehaviorValueKind.Asset:
                return FieldJson.GuidJson(value.AsAsset());

            case BehaviorValueKind.Float3:
                return FieldJson.ValueJson(typeof(Float3), value.AsFloat3());

            case BehaviorValueKind.Float4:
                return FieldJson.ValueJson(typeof(Float4), value.AsFloat4());

            case BehaviorValueKind.Entity:
            {
                // Either form: a LIVE value read off a running instance carries the handle, an
                // AUTHORED override carries the guid. One the scene no longer has is none.
                EntityHandle entity = value.AsEntity();
                if (scene.IsValid(entity))
                {
                    return FieldJson.GuidJson(scene.GetEntityId(entity));
                }

                Guid authored = value.AsAsset();
                return (authored != Guid.Empty)
                    ? FieldJson.GuidJson(authored)
                    : JsonValue.MakeNull();
            }

            case BehaviorValueKind.None:
                return JsonValue.MakeNull();

            default:
                return JsonValue.MakeString($"<{value.Kind}>");
        }
    }
}
