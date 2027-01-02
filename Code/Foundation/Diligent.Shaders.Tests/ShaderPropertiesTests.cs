namespace Diligent.Shaders.Tests;

using global::System;
using global::System.Collections.Generic;
using global::System.Text;
using Xunit;

/// The properties block a custom shader declares its material parameters in: HLSL's cbuffer
/// packing, the parse (every type, defaults, ranges, slots), every malformed line reported
/// with its line, and the expanded source compiling with the author's line numbers intact.
public class ShaderPropertiesTests
{
    private static bool Near(float a, float b) => Math.Abs(a - b) < 1e-5f;

    /// The line of the single error a source yields, and its message.
    private static uint OnlyErrorLine(string source, out string outMessage)
    {
        ShaderPropertiesBlock block = new ShaderPropertiesBlock();
        ShaderProperties.Parse(source, block);
        Assert.Single(block.Errors);
        outMessage = block.Errors[0].Message;
        return block.Errors[0].Line;
    }

    private static uint OnlyErrorLine(string source) => OnlyErrorLine(source, out string _);

    /// The single error an effect source yields: its line, and its message in outMessage.
    private static uint OnlyEffectErrorLine(string source, out string outMessage)
    {
        ShaderEffectBlock block = new ShaderEffectBlock();
        ShaderProperties.ParseEffect(source, 0, block);
        Assert.True(block.Present, $"an effect in: {source}");
        Assert.Single(block.Errors);
        outMessage = block.Errors[0].Message;
        return block.Errors[0].Line;
    }

    private static uint OnlyEffectErrorLine(string source) =>
        OnlyEffectErrorLine(source, out string _);

    [Fact]
    public void HlslPackingAlignsToSizeAndNeverCrossesARow()
    {
        uint cursor = 0;

        // A float3.
        Assert.Equal(0u, ShaderProperties.PackCbufferMember(ref cursor, 12));
        Assert.Equal(12u, ShaderProperties.PackCbufferMember(ref cursor, 4));

        // A float2.
        Assert.Equal(16u, ShaderProperties.PackCbufferMember(ref cursor, 8));
        Assert.Equal(24u, ShaderProperties.PackCbufferMember(ref cursor, 4));
        Assert.Equal(32u, ShaderProperties.PackCbufferMember(ref cursor, 8));
        Assert.Equal(48u, ShaderProperties.PackCbufferMember(ref cursor, 16));
        Assert.Equal(64u, ShaderProperties.CbufferSize(cursor));

        uint odd = 4;
        Assert.Equal(4u, ShaderProperties.PackCbufferMember(ref odd, 12));
    }

    [Fact]
    public void EveryTypeItsDefaultRangesAndItsSlot()
    {
        ShaderPropertiesBlock block = new ShaderPropertiesBlock();
        ShaderProperties.Parse("""
            // the toon
            properties
            {
                Color       BaseColor = (1, 0.5, 0.25);
                float       Bands     = 3 [1, 8];
                float3      Light     = (0, 1, 0);
                float       Rim;      // a comment
                float2      Scroll    = (0.5, -1e-1);
                ColorHdr    Glow;
                int         Steps     = 4 [0, 16];
                Texture     AlbedoMap;
                TextureCube Env;
                Sampler     MainSampler;
            }
            float4 PSMain() : SV_Target0 { return BaseColor; }
            """, block);
        Assert.True(block.Present && block.IsOk);
        Assert.Equal(2u, block.FirstLine);
        Assert.Equal(14u, block.LastLine);
        Assert.Equal(10, block.Properties.Count);

        ShaderProperty baseColor = block.Properties[0];
        Assert.Equal(ShaderPropertyType.Color, baseColor.Type);
        Assert.True(Near(baseColor.Value.Y, 0.5f));
        Assert.Equal(1.0f, baseColor.Value.W);
        Assert.Equal(0u, baseColor.Offset);
        Assert.Equal(16u, baseColor.Size);
        Assert.Equal(4u, baseColor.Line);

        ShaderProperty bands = block.Properties[1];
        Assert.Equal(3.0f, bands.Value.X);
        Assert.True(bands.HasRange);
        Assert.Equal(8.0f, bands.RangeMax);
        Assert.Equal(16u, bands.Offset);

        Assert.Equal(20u, block.Properties[2].Offset);
        Assert.Equal(32u, block.Properties[3].Offset);
        Assert.Equal(0.0f, block.Properties[3].Value.X);
        Assert.Equal(36u, block.Properties[4].Offset);
        Assert.True(Near(block.Properties[4].Value.Y, -0.1f));
        Assert.Equal(ShaderPropertyType.ColorHdr, block.Properties[5].Type);
        Assert.Equal(48u, block.Properties[5].Offset);
        Assert.Equal(1.0f, block.Properties[5].Value.W);

        // The int.
        Assert.Equal(64u, block.Properties[6].Offset);
        Assert.Equal(80u, block.UniformSize);

        // AlbedoMap at t0, Env at t1, MainSampler at s0.
        Assert.Equal(0u, block.Properties[7].Binding);
        Assert.Equal(1u, block.Properties[8].Binding);
        Assert.Equal(0u, block.Properties[9].Binding);
        Assert.Equal(0u, block.Properties[9].Size);
    }

    [Fact]
    public void ASourceWithoutABlockIsAShaderWithoutParameters()
    {
        ShaderPropertiesBlock block = new ShaderPropertiesBlock();
        ShaderProperties.Parse("// properties are not declared here\nfloat4 x;\n", block);
        Assert.False(block.Present);
        Assert.True(block.IsOk);

        StringBuilder expanded = new StringBuilder();
        ShaderProperties.Expand("float4 x;\n", "A.hlsl", expanded,
            new ShaderPropertiesBlock());
        Assert.Equal("float4 x;\n", expanded.ToString());
    }

    [Fact]
    public void EveryMalformedLineIsReportedWithItsLine()
    {
        Assert.Equal(2u, OnlyErrorLine("properties {\n  Colour Tint;\n}\n",
            out string message));
        Assert.Contains("unknown property type 'Colour'", message, StringComparison.Ordinal);

        // No name.
        Assert.Equal(2u, OnlyErrorLine("properties {\n  float;\n}\n"));

        // Declared twice.
        Assert.Equal(3u, OnlyErrorLine("properties {\n  float A;\n  float A;\n}\n"));

        // The wrong number of values.
        Assert.Equal(2u, OnlyErrorLine("properties {\n  float2 A = 1;\n}\n"));

        // A resource takes no default.
        Assert.Equal(2u, OnlyErrorLine("properties {\n  Texture A = 1;\n}\n"));

        // A range on the wrong type.
        Assert.Equal(2u, OnlyErrorLine("properties {\n  Color A [0, 1];\n}\n"));

        // A range the wrong way round.
        Assert.Equal(2u, OnlyErrorLine("properties {\n  float A [2, 1];\n}\n"));

        // No semicolon.
        Assert.Equal(2u, OnlyErrorLine("properties {\n  float A = 1\n}\n"));

        // Two declarations on one line.
        Assert.Equal(2u, OnlyErrorLine("properties {\n  float A; float B;\n}\n"));

        // An unclosed bracket.
        Assert.Equal(2u, OnlyErrorLine("properties {\n  float A = (1, 2;\n}\n"));

        // No closing brace.
        Assert.Equal(2u, OnlyErrorLine("\nproperties {\n  float A;\n"));

        // No opening brace.
        Assert.Equal(1u, OnlyErrorLine("properties\n"));
    }

    /// The expanded source is what the compiler sees: the block becomes the set-2
    /// declarations, and #line keeps every later line's number, so a mistake after the block
    /// is reported where its author sees it.
    /// Under MATERIAL_TABLE the constants are read from the rows and lanes their buffer would hold.
    [Fact]
    public void TheConstantsReadFromTheMaterialTableKeepTheirBuffersRowsAndLanes()
    {
        StringBuilder expanded = new StringBuilder();
        ShaderPropertiesBlock block = new ShaderPropertiesBlock();
        ShaderProperties.Expand(
            "properties\n"
            + "{\n"
            + "    Color   Tint;\n"
            + "    float   Strength = 2;\n"
            + "    float2  Scroll;\n"
            + "    int     Steps = 3;\n"
            + "    float3  Axis;\n"
            + "    float   Last;\n"
            + "    Texture Map;\n"
            + "}\n", "a.hlsl", expanded, block);
        Assert.True(block.IsOk);
        string text = expanded.ToString();
        foreach (string line in new[]
        {
            "Tint = MaterialRows[_materialRow + 0u].xyzw;",
            "Strength = MaterialRows[_materialRow + 1u].x;",
            "Scroll = MaterialRows[_materialRow + 1u].yz;",
            "Steps = asint(MaterialRows[_materialRow + 1u].w);",
            "Axis = MaterialRows[_materialRow + 2u].xyz;",
            "Last = MaterialRows[_materialRow + 2u].w;",

            // Without the variant.
            "cbuffer Material : register(b0, space2)",
            "Texture2D Map : register(t0, space2);",
        })
        {
            Assert.Contains(line, text, StringComparison.Ordinal);
        }

        // Textures alone: nothing to load, in either form.
        StringBuilder textures = new StringBuilder();
        ShaderProperties.Expand("properties\n{\n    Texture Map;\n}\n", "a.hlsl", textures,
            new ShaderPropertiesBlock());
        Assert.Contains("#define LOAD_MATERIAL(row)\n", textures.ToString(),
            StringComparison.Ordinal);
        Assert.DoesNotContain("MaterialRows", textures.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheExpandedSourceCompilesAndKeepsTheAuthorsLineNumbers()
    {
        using ShaderCompiler compiler = new ShaderCompiler();
        if (!compiler.Initialize().IsOk)
        {
            Assert.Skip("no DXC runtime");
        }

        bool Compile(string source, out string messages)
        {
            StringBuilder expanded = new StringBuilder();
            ShaderPropertiesBlock block = new ShaderPropertiesBlock();
            ShaderProperties.Expand(source, "Toon.hlsl", expanded, block);
            Assert.True(block.IsOk);
            CompileOptions options = new CompileOptions();
            options.SourceName = "Toon.hlsl";
            CompileResult result = compiler.Compile(
                Encoding.UTF8.GetBytes(expanded.ToString()), ShaderStage.Fragment, "PSMain",
                ShaderTarget.SPIRV, options);
            messages = result.Messages ?? string.Empty;
            return result.Success;
        }

        Assert.True(Compile("""
            properties
            {
                Color   Tint = (1, 0, 0);
                float   Strength = 2;
                Texture AlbedoMap;
                Sampler MainSampler;
            }
            float4 PSMain(float2 uv : TEXCOORD0) : SV_Target0 {
                return AlbedoMap.Sample(MainSampler, uv) * Tint * Strength;
            }
            """, out string messages), $"the expanded block compiles: {messages}");

        // The block is longer than what replaces it, so only #line keeps the later numbers.
        Assert.False(Compile("""
            properties
            {
                // how strong it is

                float Strength = 2;

            }
            float4 PSMain() : SV_Target0 {
                return float4(1, 1, 1, 1) * Strenght;
            }
            """, out messages));
        Assert.Contains("Toon.hlsl:9:", messages, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEffectsNameFlagTableOffsetsAndGate()
    {
        ShaderEffectBlock block = new ShaderEffectBlock();
        ShaderProperties.ParseEffect(
            "// wind\n"
            + "effect Wind : WIND\n"
            + "{\n"
            + "    float  Strength  = 0 [0, 2] (gate);\n"
            + "    float  Speed     = 1 [0, 20];\n"
            + "    float  Height    = 1 [0.01, 100]; // m\n"
            + "    float3 Direction = (1, 0, 0);\n"
            + "}\n"
            + "float Sway() { return Strength; }\n", 0, block);
        Assert.True(block.Present);
        Assert.True(block.IsOk);
        Assert.Equal(2u, block.FirstLine);
        Assert.Equal(8u, block.LastLine);

        ShaderEffect effect = block.Effect;
        Assert.Equal("Wind", effect.Name);
        Assert.Equal(ShaderFlags.Wind, effect.Flag);
        Assert.Equal(4, effect.Properties.Count);
        Assert.Equal(0u, effect.GateIndex);
        Assert.NotNull(effect.Gate);
        Assert.Equal("Strength", effect.Gate.Name);

        ShaderProperty strength = effect.Properties[0];
        Assert.Equal(0u, strength.Offset);
        Assert.Equal(4u, strength.Size);
        Assert.True(strength.HasRange && Near(strength.RangeMax, 2.0f));
        Assert.Equal(4u, strength.Line);
        Assert.Equal(4u, effect.Properties[1].Offset);
        Assert.True(Near(effect.Properties[1].Value.X, 1.0f));
        Assert.Equal(8u, effect.Properties[2].Offset);
        Assert.True(Near(effect.Properties[2].RangeMin, 0.01f));
        Assert.Equal(16u, effect.Properties[3].Offset);
        Assert.Equal(32u, effect.UniformSize);
        Assert.Same(effect.Properties[1], effect.FindProperty("Speed"));
        Assert.Null(effect.FindProperty("WindSpeed"));
    }

    [Fact]
    public void ASourceWithoutAnEffectHasNoneAndSeveralAreFoundInOrder()
    {
        ShaderEffectBlock none = new ShaderEffectBlock();
        ShaderProperties.ParseEffect("// an effect is described here\nfloat x;\n", 0, none);
        Assert.False(none.Present);
        Assert.False(ShaderProperties.HasEffect("float effects;\n  effective = 1;\n"));
        Assert.True(ShaderProperties.HasEffect("\n  effect A : WIND {\n}\n"));

        List<ShaderEffectBlock> blocks = [];
        ShaderProperties.ParseEffects(
            "effect Wind : WIND {\n"
            + "    float Strength = 0 (gate);\n"
            + "}\n"
            + "float x;\n"
            + "effect Fade : DITHER\n"
            + "{\n"
            + "    float Amount (gate);\n"
            + "    Color Tint;\n"
            + "}\n", blocks);
        Assert.Equal(2, blocks.Count);
        Assert.True(blocks[0].IsOk);
        Assert.Equal("Wind", blocks[0].Effect.Name);
        Assert.True(blocks[1].IsOk);
        Assert.Equal(5u, blocks[1].FirstLine);
        Assert.Equal(ShaderFlags.Dither, blocks[1].Effect.Flag);
        Assert.Equal(16u, blocks[1].Effect.Properties[1].Offset);
        Assert.True(Near(blocks[1].Effect.Properties[1].Value.W, 1.0f));
    }

    [Fact]
    public void EveryMalformedEffectHeaderAndBodyIsReportedWithItsLine()
    {
        // The header: a name, a colon, one of the engine's flags.
        Assert.Equal(1u,
            OnlyEffectErrorLine("effect Wind : WINDY {\n  float S = 0 (gate);\n}\n"));
        Assert.Equal(1u, OnlyEffectErrorLine(
            "effect Wind : WINDY {\n  float S (gate);\n}\n", out string message));
        Assert.Contains("unknown variant flag 'WINDY'", message, StringComparison.Ordinal);
        Assert.Contains("(SKINNED, ", message, StringComparison.Ordinal);

        // No colon.
        Assert.Equal(1u, OnlyEffectErrorLine(
            "effect Wind WIND {\n  float S (gate);\n}\n", out message));
        Assert.Contains("colon", message, StringComparison.Ordinal);

        // No name.
        Assert.Equal(1u, OnlyEffectErrorLine(
            "effect : WIND {\n  float S (gate);\n}\n", out message));
        Assert.Contains("needs a name", message, StringComparison.Ordinal);
        Assert.Equal(1u,
            OnlyEffectErrorLine("effect Wind : WIND extra {\n  float S (gate);\n}\n"));

        // Uniforms only: a texture, a cube or a sampler is an error at its line.
        Assert.Equal(3u, OnlyEffectErrorLine(
            "effect W : WIND {\n  float S (gate);\n  Texture T;\n}\n", out message));
        Assert.Contains("uniforms only", message, StringComparison.Ordinal);
        Assert.Equal(3u, OnlyEffectErrorLine(
            "effect W : WIND {\n  float S (gate);\n  Sampler T;\n}\n"));
        Assert.Equal(2u, OnlyEffectErrorLine(
            "effect W : WIND {\n  TextureCube T;\n  float S (gate);\n}\n"));

        // One gate, a float: none, two, or a gate of another type.
        Assert.Equal(1u,
            OnlyEffectErrorLine("effect W : WIND {\n  float S = 1;\n}\n", out message));
        Assert.Contains("(gate)", message, StringComparison.Ordinal);
        Assert.Equal(3u, OnlyEffectErrorLine(
            "effect W : WIND {\n  float A (gate);\n  float B = 1 [0, 1] (gate);\n}\n"));
        Assert.Equal(2u, OnlyEffectErrorLine("effect W : WIND {\n  int S = 1 (gate);\n}\n"));
        Assert.Equal(2u,
            OnlyEffectErrorLine("effect W : WIND {\n  float2 S (gate);\n}\n", out message));
        Assert.Contains("is a float", message, StringComparison.Ordinal);
        Assert.Equal(2u, OnlyEffectErrorLine("effect W : WIND {\n  float S (gat);\n}\n"));

        // The properties grammar's errors hold in an effect too.
        Assert.Equal(2u, OnlyEffectErrorLine(
            "effect W : WIND {\n  float S (gate)\n  float B;\n}\n"));

        // No opening brace.
        Assert.Equal(1u, OnlyEffectErrorLine("effect W : WIND\n"));
    }

    [Fact]
    public void APropertiesBlockKnowsNoGateAndKeepsItsErrorsAsTheyWere()
    {
        // "(gate)" belongs to an effect; in a properties block it is the missing ";" it
        // always was.
        Assert.Equal(2u, OnlyErrorLine("properties {\n  float A = 0 (gate);\n}\n",
            out string message));
        Assert.Contains("ends with ;", message, StringComparison.Ordinal);

        OnlyErrorLine("properties\n", out message);
        Assert.Contains("properties needs a {", message, StringComparison.Ordinal);

        OnlyErrorLine("\nproperties {\n  float A;\n", out message);
        Assert.Contains("the properties block has no closing }", message,
            StringComparison.Ordinal);

        // A properties block still takes its textures; an effect line is not a properties
        // line.
        ShaderPropertiesBlock block = new ShaderPropertiesBlock();
        ShaderProperties.Parse(
            "effect W : WIND {\n  float S (gate);\n}\nproperties {\n  Texture T;\n}\n", block);
        Assert.True(block.IsOk);
        Assert.Equal(4u, block.FirstLine);
        Assert.Single(block.Properties);
    }

    [Fact]
    public void TheEffectsConstantBufferBindsAtB1OfTheMaterialsSetReadAsEffectMember()
    {
        ShaderEffectBlock block = new ShaderEffectBlock();
        ShaderProperties.ParseEffect(
            "effect Wind : WIND\n"
            + "{\n"
            + "    float Strength = 0 [0, 2] (gate);\n"
            + "    float Speed = 1 [0, 20];\n"
            + "    float Height = 1 [0.01, 100];\n"
            + "}\n", 0, block);
        Assert.True(block.IsOk);

        StringBuilder declaration = new StringBuilder();
        ShaderProperties.GenerateEffectDeclaration(block.Effect, declaration);
        Assert.Equal(
            "struct WindEffect {\n"
            + "    float Strength; // offset 0\n"
            + "    float Speed; // offset 4\n"
            + "    float Height; // offset 8\n"
            + "};\n"
            + "#ifdef MATERIAL_TABLE\n"
            + "#include \"material_table.hlsli\"\n"
            + "static WindEffect Wind;\n"
            + "void LoadWindEffect(uint _materialRow) {\n"
            + "    Wind.Strength = MaterialRows[_materialRow - 1u].x;\n"
            + "    Wind.Speed = MaterialRows[_materialRow - 1u].y;\n"
            + "    Wind.Height = MaterialRows[_materialRow - 1u].z;\n"
            + "}\n"
            + "#else\n"
            + "ConstantBuffer<WindEffect> Wind : register(b1, space2);\n"
            + "#define LoadWindEffect(row)\n"
            + "#endif\n",
            declaration.ToString());

        // The expansion replaces the block and keeps the later lines' numbers.
        StringBuilder expanded = new StringBuilder();
        List<ShaderEffectBlock> blocks = [];
        ShaderProperties.ExpandEffects(
            "// head\n"
            + "effect Wind : WIND\n"
            + "{\n"
            + "    float Strength = 0 (gate);\n"
            + "}\n"
            + "float Sway() { return Wind.Strength; }\n", "wind.hlsli", expanded, blocks);
        Assert.Single(blocks);
        Assert.Equal(
            "// head\n"
            + "struct WindEffect {\n"
            + "    float Strength; // offset 0\n"
            + "};\n"
            + "#ifdef MATERIAL_TABLE\n"
            + "#include \"material_table.hlsli\"\n"
            + "static WindEffect Wind;\n"
            + "void LoadWindEffect(uint _materialRow) {\n"
            + "    Wind.Strength = MaterialRows[_materialRow - 1u].x;\n"
            + "}\n"
            + "#else\n"
            + "ConstantBuffer<WindEffect> Wind : register(b1, space2);\n"
            + "#define LoadWindEffect(row)\n"
            + "#endif\n"
            + "#line 6 \"wind.hlsli\"\n"
            + "float Sway() { return Wind.Strength; }\n",
            expanded.ToString());

        // A block with errors becomes an #error at each error's line, so a compile reaching it
        // fails naming the file and line.
        StringBuilder broken = new StringBuilder();
        List<ShaderEffectBlock> bad = [];
        ShaderProperties.ExpandEffects(
            "effect Wind : WIND {\n  float S (gate);\n  Texture T;\n}\nfloat x;\n",
            "wind.hlsli", broken, bad);
        Assert.Single(bad);
        Assert.False(bad[0].IsOk);
        string brokenText = broken.ToString();
        Assert.Contains("#line 3 \"wind.hlsli\"\n#error effect: 'Texture'", brokenText,
            StringComparison.Ordinal);
        Assert.Contains("#line 5 \"wind.hlsli\"\nfloat x;\n", brokenText,
            StringComparison.Ordinal);

        // A source without a block is returned as it is.
        StringBuilder same = new StringBuilder();
        List<ShaderEffectBlock> noBlocks = [];
        ShaderProperties.ExpandEffects("float x;\n", "a.hlsli", same, noBlocks);
        Assert.Empty(noBlocks);
        Assert.Equal("float x;\n", same.ToString());
    }

    [Fact]
    public void ALibraryHoldsEachEffectOnceByNameAndByFlag()
    {
        ShaderEffectLibrary library = new ShaderEffectLibrary();
        ShaderEffectBlock wind = new ShaderEffectBlock();
        ShaderProperties.ParseEffect("effect Wind : WIND {\n float S (gate);\n}\n", 0, wind);
        Assert.True(library.Add(wind.Effect, out string error));
        Assert.NotNull(library.Find("Wind"));
        Assert.NotSame(wind.Effect, library.Find("Wind"));
        Assert.NotNull(library.ForFlag(ShaderFlags.Wind));
        Assert.Null(library.ForFlag(ShaderFlags.Dither));

        // The same name.
        Assert.False(library.Add(wind.Effect, out error));
        Assert.Contains("declared twice", error, StringComparison.Ordinal);

        ShaderEffectBlock gust = new ShaderEffectBlock();
        ShaderProperties.ParseEffect("effect Gust : WIND {\n float S (gate);\n}\n", 0, gust);

        // The same flag.
        Assert.False(library.Add(gust.Effect, out error));
        Assert.Contains("share a variant flag", error, StringComparison.Ordinal);
        Assert.Equal(1, library.Count);
    }
}
