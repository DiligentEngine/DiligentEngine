using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Editor.Project;
using Diligent.Json;
using Diligent.Materials;
using Diligent.Materials.Pipeline;
using Diligent.Materials.Resource;
using Diligent.Mcp;
using Diligent.Shaders;
using Diligent.Shaders.Pipeline;
using Diligent.Shaders.Resource;

namespace Diligent.Editor.Mcp;

/// material_set_shader: puts a material on a shader, as the material page's Shader row does: on a
/// custom shader asset, laid out by its cooked property table with every value whose name, type and
/// size still fit kept; or back on a built-in (PBR or Unlit). Writing a material's shaderId alone
/// (asset_data_write) leaves it in its old layout, which the cook re-lays every time with a warning
/// for each property the shader lacks.
///
/// A material's effect groups follow the shader's vertex variants: laid on the effects' tables, read
/// from the engine's shader library (the `effect` blocks of its .hlsli files, as the cook reads
/// them), so a material moved onto a shader that declares WIND gains its Wind group (keeping the
/// values it had), and one moved onto a shader that does not loses it. The result lists the groups
/// with their values, addressed as `Effect.Property`.
public static class MaterialShaderTool
{
    /// `shaderLibrary`: the engine's Shaders folder, where the effects' tables are declared; empty,
    /// none read, so a material keeps the groups it carries.
    public static void Register(McpServer server, ProjectSession session, string shaderLibrary)
    {
        ArgumentNullException.ThrowIfNull(server);
        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Str("material", "the material asset's guid", true);
        _ = schema.Str("shader", "a shader asset's guid, or `pbr`, `unlit` or `phong`", true);
        server.RegisterTool("material_set_shader",
            "Put a material on a shader, as the material page's Shader row does: `shader` is a custom shader asset's guid (the material laid out by its cooked properties, every value whose name, type and size fit kept; the shader must have cooked: asset_cook first), or `pbr`, `unlit` or `phong` for a built-in. Saves the material; asset_cook to see it. Returns the material's properties after, and its effect groups (`effects`: each effect's name, its variant flag and its parameters with their values; Wind, with Strength, Speed and Height, on any shader whose vertex stage declares WIND, its values kept across the switch; Strength above zero sways). Use this, not asset_data_write of its shaderId, which leaves the material in its old layout.",
            schema.Build(), ToolAnnotations.Overwrites,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Set(session, shaderLibrary, arguments, outResult,
                    out outError)));
    }

    private static bool Set(ProjectSession session, string library, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return false;
        }

        string materialText = McpTools.ArgString(arguments, "material");
        string shaderText = McpTools.ArgString(arguments, "shader");
        StringBuilder error = new StringBuilder();
        if (!McpTools.ParseGuid(materialText, error, out Guid materialId))
        {
            outError = error.ToString();
            return false;
        }

        EditorProject project = session.Project!;
        Instance? instance = project.SourceDb.GetInstance(materialId);
        if ((instance == null) || instance.ReadObject() is not MaterialAsset material)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"no material asset with guid {materialText} in the open project");
            return false;
        }

        // The shader's vertex variants: which effects' groups the material carries on it.
        ShaderFlags vertexVariants = ShaderFlags.None;
        BuiltinShadingInfo? builtin = MaterialPresets.FindBuiltinShadingByShortName(shaderText);
        if (builtin.HasValue)
        {
            MaterialShaderLayout.SetBuiltInShader(material.Source, builtin.Value.Shading);
            vertexVariants = builtin.Value.VertexVariants;
        }
        else
        {
            if (!Guid.TryParse(shaderText, out Guid shaderId))
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"'{shaderText}' is neither a shader asset's guid nor pbr, unlit or phong");
                return false;
            }

            Instance? shaderAsset = project.SourceDb.GetInstance(shaderId);
            if (shaderAsset?.ReadObject() is not ShaderAsset)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"no shader asset with guid {shaderText} in the open project");
                return false;
            }

            if (project.CookedDb.GetInstance(shaderId)?.ReadObject() is not ShaderSource shader)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"the shader '{shaderAsset.Name}' has not cooked (or failed to): asset_cook, then try again");
                return false;
            }

            MaterialShaderLayout.SetShader(material.Source, shaderId, shader);
            vertexVariants = (ShaderFlags)shader.VertexVariantMask;
        }

        // A group the shader declares and the material lacks (every new material: the builders know
        // no effect's table) at the effect's defaults. A library that does not read leaves the
        // groups the switch kept.
        if (library.Length > 0)
        {
            ShaderEffectLibrary effects = new ShaderEffectLibrary();

            // The shader cook reports a malformed block.
            List<string> effectErrors = [];
            _ = ShaderPackCooker.CollectShaderLibraryEffects(library, effects, effectErrors);
            material.Source.AdoptDeclaredEffects(effects.All, vertexVariants);
        }

        if (instance.WriteObject(material).IsError)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"could not write '{instance.Name}'");
            return false;
        }

        JsonValue properties = JsonValue.MakeArray();
        foreach (string name in material.Source.PropertyNames)
        {
            properties.Add(JsonValue.MakeString(name));
        }

        outResult.Set("material", JsonValue.MakeString(instance.Name));
        outResult.Set("shaderName", JsonValue.MakeString(material.Source.ShaderName));
        outResult.Set("properties", properties);
        outResult.Set("effects", EffectsJson(material.Source));
        return true;
    }

    /// A material's effect groups as a result lists them: each `{name, flag, properties: [{name,
    /// type, value}]}`, the flag by its define's name (WIND), a float's value a number, a wider
    /// value's an array; in an override a parameter is `Name.Property`.
    ///
    /// THE VALUES ARE READ WITH `BinaryPrimitives` over the group's byte list, where the Beef cast
    /// its pointer; the bytes and their order are the same.
    private static JsonValue EffectsJson(MaterialSource source)
    {
        JsonValue effects = JsonValue.MakeArray();
        foreach (MaterialEffectGroupSource group in source.Effects)
        {
            JsonValue entry = JsonValue.MakeObject();
            entry.Set("name", JsonValue.MakeString(group.Name));
            string flag = string.Empty;
            foreach (ShaderFlagName named in ShaderFlagNames.Table)
            {
                if ((uint)named.Flag == group.Flag)
                {
                    flag = named.Define;
                }
            }

            entry.Set("flag", JsonValue.MakeString(flag));
            JsonValue properties = JsonValue.MakeArray();
            for (int i = 0; i < group.PropertyNames.Count; i++)
            {
                MaterialPropertyType type = (i < group.PropertyTypes.Count)
                    ? (MaterialPropertyType)group.PropertyTypes[i]
                    : MaterialPropertyType.Float;
                int offset = (i < group.PropertyOffsets.Count) ? (int)group.PropertyOffsets[i] : 0;
                int size = (i < group.PropertySizes.Count) ? (int)group.PropertySizes[i] : 0;
                JsonValue property = JsonValue.MakeObject();
                property.Set("name", JsonValue.MakeString(group.PropertyNames[i]));
                int count = System.Math.Min(size / 4, 4);
                if ((count > 0) && ((offset + (count * 4)) <= group.Values.Count))
                {
                    ReadOnlySpan<byte> bytes = System.Runtime.InteropServices.CollectionsMarshal
                        .AsSpan(group.Values)[offset..];
                    if (type == MaterialPropertyType.Int)
                    {
                        property.Set("type", JsonValue.MakeString("int"));
                        property.Set("value",
                            JsonValue.MakeNumber(BinaryPrimitives.ReadInt32LittleEndian(bytes)));
                    }
                    else
                    {
                        property.Set("type",
                            JsonValue.MakeString((count == 1) ? "float" : "floats"));
                        if (count == 1)
                        {
                            property.Set("value", JsonValue.MakeNumber(
                                BinaryPrimitives.ReadSingleLittleEndian(bytes)));
                        }
                        else
                        {
                            JsonValue parts = JsonValue.MakeArray();
                            for (int c = 0; c < count; c++)
                            {
                                parts.Add(JsonValue.MakeNumber(
                                    BinaryPrimitives.ReadSingleLittleEndian(bytes[(c * 4)..])));
                            }

                            property.Set("value", parts);
                        }
                    }
                }

                properties.Add(property);
            }

            entry.Set("properties", properties);
            effects.Add(entry);
        }

        return effects;
    }
}

/// behavior_list: the behaviour classes this host can make, by the name an asset calls them, and
/// the kinds a game's own code derives from.
///
/// THE BEEF'S TOOL WAS `native_behavior_list`, and it HARVESTED each class by reflection: every
/// type marked `[NativeBehavior]`, its `[BehaviorProperty]` fields and its `On&lt;Name&gt;` handlers,
/// read off the type table, with the cook's own refusal when a class would not cook. None of that
/// exists here: by decision 34 a behaviour is a C# class that SAYS what it offers (BehaviorRegistry
/// hands over a factory, BehaviorProperties a getter and a setter per tunable), because the player
/// is NativeAOT and a type named only by a string does not survive the trimmer. So the tool answers
/// what the registry knows -- the names a host offers -- and the kinds, which is what an agent needs
/// before it names a class in a scene or in the project's run behaviour.
public static class BehaviorListTool
{
    public static void Register(McpServer server, Behavior.BehaviorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(registry);
        server.RegisterTool("behavior_list",
            "LIST the behaviour classes this host can make: each `name` is what a scene's Behavior component or the project's run behaviour calls it (\"Holdout.Turret\"), as the game's own registration offers it. A behaviour derives from EntityBehavior (on an entity), SceneBehavior (one per scene) or RunBehavior (the game's own object); `kinds` names those three. A class the host does not offer cannot be attached: the game's assembly registers them at startup, so a class added in code appears here after the game is rebuilt and reloaded.",
            new SchemaBuilder().Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                JsonValue names = JsonValue.MakeArray();
                foreach (string name in registry.Names)
                {
                    names.Add(JsonValue.MakeString(name));
                }

                outResult.Set("count", JsonValue.MakeNumber(registry.Count));
                outResult.Set("classes", names);
                JsonValue kinds = JsonValue.MakeArray();
                foreach (Behavior.BehaviorKind kind in Enum.GetValues<Behavior.BehaviorKind>())
                {
                    if (kind != Behavior.BehaviorKind.None)
                    {
                        kinds.Add(JsonValue.MakeString(kind.ToString()));
                    }
                }

                outResult.Set("kinds", kinds);
                return ToolOutcome.Answered;
            });
    }
}
