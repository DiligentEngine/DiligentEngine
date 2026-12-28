using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.GUI;
using Diligent.GUI.Pipeline;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Shaders;
using Diligent.Shaders.Pipeline;

namespace Diligent.Editor.Mcp;

/// gui_validate: checks the engine GUI's markup (a `.xml` document) or a sheet (`.css`) WITHOUT
/// saving it, through the check its cook runs (the markup loader's or the CSS parser's diagnostics:
/// what was dropped a warning, markup that does not build an error), so an agent writing a game's
/// screens loops on it as on shader_validate. Returns each diagnostic with its line, and the asset
/// guids the text names (`{guid}`), each a dependency of its cook. Project independent.
public static class GuiValidateTool
{
    public static void Register(McpServer server)
    {
        ArgumentNullException.ThrowIfNull(server);
        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Str("source", "the full text", true);
        _ = schema.Enum("kind", ["document", "sheet"], "document (.xml) or sheet (.css)", true);
        server.RegisterTool("gui_validate",
            "CHECK the engine GUI's text without saving: a `document` (.xml markup) or a `sheet` (.css), the exact check its cook runs. Returns `valid` (false only when markup does not build; a sheet always reads), each diagnostic {level: error | warning, line (from 1, 0 when not known), message} (what the loader or the parser dropped, a property name nothing takes), and `references`, the asset guids the text names ({guid}: images, fonts, sheets, documents). Use as the loop while writing a game's screens, then edit the asset's linked source file and cook; the editor's page for it previews it live.",
            schema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                return ToolOutcomes.From(Validate(arguments, outResult));
            });
    }

    private static bool Validate(JsonValue arguments, JsonValue outResult)
    {
        string source = McpTools.ArgString(arguments, "source");
        bool document = McpTools.ArgString(arguments, "kind") == "document";
        List<GuiDiagnostic> found = [];
        bool valid = true;
        if (document)
        {
            valid = GuiPipeline.ValidateDocument(source, found);
        }
        else
        {
            GuiPipeline.ValidateStyleSheet(source, found);
        }

        JsonValue diagnostics = JsonValue.MakeArray();
        foreach (GuiDiagnostic d in found)
        {
            JsonValue entry = JsonValue.MakeObject();
            entry.Set("level",
                JsonValue.MakeString((d.Level == GuiDiagnostic.Severity.Error) ? "error" : "warning"));
            entry.Set("line", JsonValue.MakeNumber(d.Line));
            entry.Set("message", JsonValue.MakeString(d.Message));
            diagnostics.Add(entry);
        }

        JsonValue references = JsonValue.MakeArray();
        List<Guid> ids = [];
        GuiPipeline.FindGuidReferences(source, ids);
        foreach (Guid id in ids)
        {
            references.Add(JsonValue.MakeString(id.ToString("D", CultureInfo.InvariantCulture)));
        }

        outResult.Set("valid", JsonValue.MakeBool(valid));
        outResult.Set("diagnostics", diagnostics);
        outResult.Set("references", references);
        return true;
    }
}

/// shader_validate: checks a custom shader's source WITHOUT saving it, through ShaderCheck, the
/// check the shader cook runs (the properties block expanded, a surface shader assembled into its
/// programs, every flag tested declared, every program's every variant compiled with DXC against
/// the engine's shader library). Returns the errors with file, line and column, and the parsed
/// properties and each stage's variant flags, so the agent sees what a material on it will show.
/// Project independent.
public static class ShaderValidateTool
{
    /// `shaderLibrary`: the engine's Shaders/ folder, the include path; empty, includes resolve
    /// nowhere.
    public static void Register(McpServer server, string shaderLibrary)
    {
        ArgumentNullException.ThrowIfNull(server);
        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Str("source", "the full .hlsl source text", true);
        _ = schema.Str("name", "the file name errors carry (default 'shader.hlsl')");
        _ = schema.Str("vertexEntryPoint", "the vertex stage's function (default VSMain)");
        _ = schema.Str("fragmentEntryPoint", "the pixel stage's function (default PSMain)");
        server.RegisterTool("shader_validate",
            "CHECK a custom shader's .hlsl source without saving: the exact check the shader cook runs (its properties block expanded; a surface shader, `// surface: lit`, `unlit` or `distortion`, assembled into its forward, depth and pick programs; a low-level shader's #ifdef flags declared on its // variants(vertex): or // variants(fragment): lines; every program's every variant compiled against the engine's shader library). Returns errors with file, line and column (an error under one flag says so), the kind (lit, unlit, distortion or lowLevel) and whether it has a Vertex(), and on success the parsed properties (name, type, default, range) and the main program's variant flags. Use as the loop while writing a shader, BEFORE cooking it.",
            schema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                return ToolOutcomes.From(Validate(arguments, shaderLibrary, outResult));
            });
    }

    /// The keyword a properties block writes for a type (`Color`, `float2`).
    public static string Keyword(ShaderPropertyType type)
    {
        return type switch
        {
            ShaderPropertyType.Float => "float",
            ShaderPropertyType.Float2 => "float2",
            ShaderPropertyType.Float3 => "float3",
            ShaderPropertyType.Float4 => "float4",
            ShaderPropertyType.Int => "int",
            ShaderPropertyType.Color => "Color",
            ShaderPropertyType.ColorHdr => "ColorHdr",
            ShaderPropertyType.Texture => "Texture",
            ShaderPropertyType.TextureCube => "TextureCube",
            _ => "Sampler",
        };
    }

    private static bool Validate(JsonValue arguments, string library, JsonValue outResult)
    {
        string name = McpTools.ArgString(arguments, "name");
        if (name.Length == 0)
        {
            name = "shader.hlsl";
        }

        string vertexEntry = McpTools.ArgString(arguments, "vertexEntryPoint");
        if (vertexEntry.Length == 0)
        {
            vertexEntry = "VSMain";
        }

        string fragmentEntry = McpTools.ArgString(arguments, "fragmentEntryPoint");
        if (fragmentEntry.Length == 0)
        {
            fragmentEntry = "PSMain";
        }

        string source = McpTools.ArgString(arguments, "source");

        ShaderCheckOptions options = new ShaderCheckOptions
        {
            VertexEntryPoint = vertexEntry,
            FragmentEntryPoint = fragmentEntry,
            ShaderLibrary = library,
            Depth = ShaderCheckDepth.EveryVariant,
        };
        ShaderCheck check = new ShaderCheck();
        check.Run(source, name, options);

        JsonValue errors = JsonValue.MakeArray();
        foreach (ShaderDiagnostic diagnostic in check.Errors)
        {
            JsonValue entry = JsonValue.MakeObject();
            entry.Set("file", JsonValue.MakeString(diagnostic.File));
            entry.Set("line", JsonValue.MakeNumber(diagnostic.Line));
            entry.Set("column", JsonValue.MakeNumber(diagnostic.Column));
            entry.Set("message", JsonValue.MakeString(diagnostic.Message));
            errors.Add(entry);
        }

        outResult.Set("valid", JsonValue.MakeBool(check.IsOk));
        outResult.Set("errors", errors);

        JsonValue properties = JsonValue.MakeArray();
        foreach (ShaderProperty property in check.Block.Properties)
        {
            JsonValue entry = JsonValue.MakeObject();
            entry.Set("name", JsonValue.MakeString(property.Name));
            entry.Set("type", JsonValue.MakeString(Keyword(property.Type)));
            JsonValue value = JsonValue.MakeArray();
            value.Add(JsonValue.MakeNumber(property.Value.X));
            value.Add(JsonValue.MakeNumber(property.Value.Y));
            value.Add(JsonValue.MakeNumber(property.Value.Z));
            value.Add(JsonValue.MakeNumber(property.Value.W));
            entry.Set("default", value);
            if (property.HasRange)
            {
                JsonValue range = JsonValue.MakeArray();
                range.Add(JsonValue.MakeNumber(property.RangeMin));
                range.Add(JsonValue.MakeNumber(property.RangeMax));
                entry.Set("range", range);
            }

            properties.Add(entry);
        }

        outResult.Set("properties", properties);
        outResult.Set("kind", JsonValue.MakeString(check.Surface switch
        {
            SurfaceModel.Lit => "lit",
            SurfaceModel.Unlit => "unlit",
            SurfaceModel.Distortion => "distortion",
            _ => "lowLevel",
        }));
        outResult.Set("hasVertex", JsonValue.MakeBool(check.HasVertex));
        outResult.Set("vertexVariants", FlagNames(check.VertexMask));
        outResult.Set("fragmentVariants", FlagNames(check.FragmentMask));
        return true;
    }

    /// The flags a lattice declares, by their #define names.
    private static JsonValue FlagNames(ShaderFlags mask)
    {
        JsonValue names = JsonValue.MakeArray();
        foreach (ShaderFlagName entry in ShaderFlagNames.Table)
        {
            if (mask.HasFlag(entry.Flag))
            {
                names.Add(JsonValue.MakeString(entry.Define));
            }
        }

        return names;
    }
}
