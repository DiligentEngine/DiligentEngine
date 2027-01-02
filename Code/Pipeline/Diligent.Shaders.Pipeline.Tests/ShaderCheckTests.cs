namespace Diligent.Shaders.Pipeline.Tests;

using global::System;
using global::System.Collections.Generic;
using Xunit;

/// A custom shader checked without cooking it: DXC's messages read into file, line and column; a
/// properties error and an undeclared flag reported with their lines; a compile error at the
/// author's line after the block; an error under a flag only the full check finds, named with its
/// flag; a caller's compiler reused.
public sealed class ShaderCheckTests
{
    /// Wrong only under ALPHA_TEST (line 7): the plain variant compiles.
    private const string BrokenUnderFlag = """
        // variants(fragment): ALPHA_TEST
        float4 VSMain(uint id : SV_VertexID) : SV_Position { return float4(0, 0, 0, 1); }
        float4 PSMain() : SV_Target0
        {
            float4 c = float4(1, 1, 1, 1);
        #ifdef ALPHA_TEST
            if (c.a < Cutof) discard;
        #endif
            return c;
        }
        """;

    [Fact]
    public void DxcsMessageTextIsReadIntoFileLineColumnAndMessage()
    {
        string messages = "Lava.hlsl:12:21: error: use of undeclared identifier 'Sped'\n"
            + "    float2 uv = input.uv * Sped;\n                    ^\n"
            + "Lava.hlsl:14:5: warning: implicit truncation of vector type\n"
            + "C:\\Game\\Shaders\\lighting.hlsli:30:1: fatal error: 'missing.hlsli' file not found\r\n"
            + "Lava.hlsl:3:1: note: in file included from here\n";
        List<ShaderDiagnostic> errors = [];
        Assert.True(ShaderCheck.ParseCompilerDiagnostics(messages, errors));
        Assert.Equal(2, errors.Count);
        Assert.Equal("Lava.hlsl", errors[0].File);
        Assert.Equal(12u, errors[0].Line);
        Assert.Equal(21u, errors[0].Column);
        Assert.Equal("use of undeclared identifier 'Sped'", errors[0].Message);
        Assert.Equal("C:\\Game\\Shaders\\lighting.hlsli", errors[1].File);
        Assert.Equal(30u, errors[1].Line);
        Assert.Equal("'missing.hlsli' file not found", errors[1].Message);

        List<ShaderDiagnostic> none = [];
        Assert.False(ShaderCheck.ParseCompilerDiagnostics("nothing to see\n", none));
        Assert.Empty(none);
    }

    [Fact]
    public void ADiagnosticPrintsAsFileLineColumnFileLineOrFile()
    {
        ShaderDiagnostic diagnostic = new ShaderDiagnostic
        {
            File = "Lava.hlsl",
            Line = 12,
            Column = 21,
            Message = "oops",
        };
        Assert.Equal("Lava.hlsl:12:21: oops", diagnostic.Format());
        diagnostic.Column = 0;
        Assert.Equal("Lava.hlsl:12: oops", diagnostic.Format());
        diagnostic.Line = 0;
        Assert.Equal("Lava.hlsl: oops", diagnostic.Format());
    }

    [Fact]
    public void ACompileErrorIsFoundAtTheAuthorsLineAfterTheBlock()
    {
        if (!HaveCompiler())
        {
            // No DXC runtime.
            return;
        }

        // The block's four lines are replaced by generated declarations; the error stays on line 6.
        string text = """
            properties
            {
                float Strength = 2;
            }
            float4 VSMain(uint id : SV_VertexID) : SV_Position { return float4(0, 0, 0, 1); }
            float4 PSMain() : SV_Target0 { return float4(1, 1, 1, 1) * Strenght; }
            """;
        ShaderCheckOptions options = new ShaderCheckOptions
        {
            Depth = ShaderCheckDepth.BaseVariants,
        };
        ShaderCheck check = new ShaderCheck();
        check.Run(text, "Lava.hlsl", options);
        Assert.Single(check.Errors);
        Assert.Equal("Lava.hlsl", check.Errors[0].File);
        Assert.Equal(6u, check.Errors[0].Line);
        Assert.True(check.Errors[0].Column > 0);
        Assert.Contains("Strenght", check.Errors[0].Message, StringComparison.Ordinal);
        Assert.DoesNotContain("(under", check.Errors[0].Message, StringComparison.Ordinal);
        Assert.Single(check.Block.Properties);
    }

    [Fact]
    public void APropertiesErrorAndAnUndeclaredFlagAreErrorsWithLines()
    {
        ShaderCheck bad = new ShaderCheck();
        bad.Run("properties\n{\n    Colour Tint;\n}\n", "a.hlsl");
        Assert.Single(bad.Errors);
        Assert.Equal(3u, bad.Errors[0].Line);
        Assert.Contains("unknown property type 'Colour'", bad.Errors[0].Message,
            StringComparison.Ordinal);

        ShaderCheck undeclared = new ShaderCheck();
        undeclared.Run("float4 PSMain() : SV_Target0 {\n#ifdef GBUFFER\n#endif\n return 1; }\n",
            "b.hlsl");
        Assert.Single(undeclared.Errors);

        // About the file's directives, not a line.
        Assert.Equal(0u, undeclared.Errors[0].Line);
        Assert.Contains("tests GBUFFER but no stage declares it", undeclared.Errors[0].Message,
            StringComparison.Ordinal);
    }

    /// It takes the motion values out of what one stage passes on and the other reads.
    [Fact]
    public void NoMotionInOneStagesVariantsAloneIsAnError()
    {
        ShaderCheck one = new ShaderCheck();
        one.Run("// variants(vertex): NO_MOTION\n// variants(fragment): GBUFFER\n", "a.hlsl");
        Assert.Single(one.Errors);
        Assert.Contains("NO_MOTION in one stage's variants only", one.Errors[0].Message,
            StringComparison.Ordinal);

        if (!HaveCompiler())
        {
            return;
        }

        string stages =
            "float4 VSMain(uint id : SV_VertexID) : SV_Position { return float4(0, 0, 0, 1); }\n"
            + "float4 PSMain() : SV_Target0 { return float4(1, 1, 1, 1); }\n";
        ShaderCheck both = new ShaderCheck();
        both.Run($"// variants(vertex): NO_MOTION\n// variants(fragment): GBUFFER NO_MOTION\n{stages}",
            "b.hlsl");
        Assert.True(both.IsOk);

        // The untagged line is both stages'.
        ShaderCheck shared = new ShaderCheck();
        shared.Run($"// variants: NO_MOTION\n{stages}", "c.hlsl");
        Assert.True(shared.IsOk);
    }

    /// One stage passes on the row the other reads, and a pixel stage that never loads its
    /// properties would draw with zeros.
    [Fact]
    public void TheMaterialTableIsBothStagesAndThePixelStageLoadsItsProperties()
    {
        ShaderCheck one = new ShaderCheck();
        one.Run("// variants(vertex): MATERIAL_TABLE\n// variants(fragment): GBUFFER\n",
            "a.hlsl");
        Assert.Contains("MATERIAL_TABLE in one stage's variants only",
            Assert.Single(one.Errors).Message, StringComparison.Ordinal);

        ShaderCheck unread = new ShaderCheck();
        unread.Run("// variants: MATERIAL_TABLE\nproperties\n{\n    float Glow = 1;\n}\n",
            "a.hlsl");
        Assert.Contains("never loads its properties", Assert.Single(unread.Errors).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void AnErrorUnderAFlagIsTheFullChecksNamedWithItsFlag()
    {
        if (!HaveCompiler())
        {
            return;
        }

        ShaderCheckOptions live = new ShaderCheckOptions
        {
            Depth = ShaderCheckDepth.BaseVariants,
        };
        ShaderCheck quick = new ShaderCheck();
        quick.Run(BrokenUnderFlag, "cut.hlsl", live);
        Assert.True(quick.IsOk);
        Assert.Equal(ShaderFlags.AlphaTest, quick.FragmentMask);

        // Every variant.
        ShaderCheck full = new ShaderCheck();
        full.Run(BrokenUnderFlag, "cut.hlsl");
        Assert.Single(full.Errors);
        Assert.Equal(7u, full.Errors[0].Line);
        Assert.Contains("Cutof", full.Errors[0].Message, StringComparison.Ordinal);
        Assert.Contains("(under ALPHA_TEST)", full.Errors[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ACallersCompilerIsReusedAndLeftAlive()
    {
        using ShaderCompiler compiler = new ShaderCompiler();
        if (!compiler.Initialize().IsOk)
        {
            return;
        }

        ShaderCheckOptions options = new ShaderCheckOptions
        {
            Compiler = compiler,
            Depth = ShaderCheckDepth.BaseVariants,
        };
        ShaderCheck first = new ShaderCheck();
        first.Run(BrokenUnderFlag, "cut.hlsl", options);
        Assert.True(first.IsOk);
        ShaderCheck second = new ShaderCheck();
        second.Run(BrokenUnderFlag, "cut.hlsl", options);
        Assert.True(second.IsOk, "still usable");
    }

    private static bool HaveCompiler()
    {
        using ShaderCompiler compiler = new ShaderCompiler();
        return compiler.Initialize().IsOk;
    }
}
