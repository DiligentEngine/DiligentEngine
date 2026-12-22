using System;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Json;

namespace Diligent.Editor.Mcp;

/// A behaviour value as the MCP tools speak it: a number, a bool, a string, [x, y, z] or
/// [x, y, z, w], an asset or entity guid, null for none. An entity is its authored guid here; a
/// scene that holds the entity names a live one (ComponentJson, in Editor.Scene).
public static class BehaviorValueJson
{
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A vector value's fields are walked by reflection; the editor is not trimmed.")]
    public static JsonValue Of(BehaviorValue value) => value.Kind switch
    {
        BehaviorValueKind.None => JsonValue.MakeNull(),
        BehaviorValueKind.Bool => JsonValue.MakeBool(value.AsBool()),
        BehaviorValueKind.Int => JsonValue.MakeNumber(value.AsInt()),
        BehaviorValueKind.Float => JsonValue.MakeNumber(value.AsFloat()),
        BehaviorValueKind.Text => JsonValue.MakeString(value.AsText()),
        BehaviorValueKind.Asset => FieldJson.GuidJson(value.AsAsset()),
        BehaviorValueKind.Float3 => FieldJson.ValueJson(typeof(Float3), value.AsFloat3()),
        BehaviorValueKind.Float4 => FieldJson.ValueJson(typeof(Float4), value.AsFloat4()),
        BehaviorValueKind.Entity => (value.AsAsset() != Guid.Empty)
            ? FieldJson.GuidJson(value.AsAsset())
            : JsonValue.MakeNull(),
        _ => JsonValue.MakeString($"<{value.Kind}>"),
    };
}
