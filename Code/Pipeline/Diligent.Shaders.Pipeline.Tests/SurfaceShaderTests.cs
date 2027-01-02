namespace Diligent.Shaders.Pipeline.Tests;

using global::System;
using global::System.Text;
using Diligent.Shaders.Resource;
using Diligent.VFS;
using Xunit;

/// Surface shaders: a `// surface:` line makes a shader's text a Surface() (and optionally a
/// Vertex()) the engine wraps in its templates, as three programs (forward, depth, pick) with the
/// template's lattices. Each compiles in every variant against the engine's library; an error in the
/// author's text keeps the author's line; the directive's word and a commented-out Vertex() are read
/// correctly; a property named like an engine declaration is reported at the property.
public sealed class SurfaceShaderTests
{
    /// Waves: a lit surface that moves its vertices and scrolls a texture.
    private const string Waves = """
        // surface: lit
        properties
        {
            Color   Water  = (0.1, 0.4, 0.8, 1);
            float   Height = 0.2 [0, 1];
            Texture Ripples;
            Sampler MainSampler;
        }
        void Surface(SurfaceInput input, inout SurfaceOutput surface) {
            float r = Ripples.Sample(MainSampler, input.uv + Time() * 0.1).r;
            surface.albedo = Water.rgb * (0.5 + 0.5 * r);
            surface.roughness = 0.2;
        }
        void Vertex(inout VertexInput v) {
            v.position.y += sin(v.position.x * 2.0 + Time()) * Height;
        }
        """;

    /// A cut-out leaf: unlit, its alpha from a texture, a commented-out Vertex() example.
    private const string Leaf = """
        // surface: unlit
        properties
        {
            float   AlphaCutoff = 0.4 [0, 1];
            Texture Mask;
            Sampler MainSampler;
        }
        // void Vertex(inout VertexInput v) { }   (none: an example)
        void Surface(SurfaceInput input, inout SurfaceOutput surface) {
            surface.albedo = input.color.rgb;
            surface.alpha = Mask.Sample(MainSampler, input.uv).a;
        }
        """;

    /// A heat shimmer: a distortion surface scrolling a noise map into its offset, its strength the
    /// material's.
    private const string Shimmer = """
        // surface: distortion
        properties
        {
            float   DistortionStrength = 0.2 [0, 1];
            Texture Noise;
            Sampler MainSampler;
        }
        void Surface(SurfaceInput input, inout SurfaceOutput surface) {
            float2 n = Noise.Sample(MainSampler, input.uv + Time() * 0.2).rg;
            surface.distortion = n * 2.0 - 1.0;
        }
        """;

    [Fact]
    public void ALitSurfaceWithVertexIsThreeProgramsEveryVariantCompiling()
    {
        if (!HaveCompiler())
        {
            // No DXC runtime.
            return;
        }

        ShaderCheck check = new ShaderCheck();
        check.Run(Waves, "Waves.hlsl", LibraryOptions());
        Assert.True(check.IsOk, Errors(check));
        Assert.Equal(SurfaceModel.Lit, check.Surface);
        Assert.True(check.HasVertex);
        Assert.Equal(3, check.Programs.Count);
        Assert.Equal(string.Empty, check.Programs[0].Suffix);
        Assert.Equal(ShaderSource.DepthProgramSuffix, check.Programs[1].Suffix);
        Assert.Equal(ShaderSource.PickProgramSuffix, check.Programs[2].Suffix);
        Assert.Equal(ShaderCheck.SurfaceForwardFragmentMask, check.Programs[0].FragmentMask);
        Assert.Equal(ShaderCheck.SurfaceDepthVertexMask, check.Programs[1].VertexMask);
        Assert.Equal(ShaderCheck.SurfaceDepthFragmentMask, check.Programs[1].FragmentMask);
        Assert.Equal(ShaderCheck.SurfacePickVertexMask, check.Programs[2].VertexMask);
        Assert.Equal(ShaderCheck.SurfacePickFragmentMask, check.Programs[2].FragmentMask);

        // The depth program reads the material table; the pick, whose records have no room for the
        // row, not.
        Assert.True(check.Programs[1].VertexMask.HasFlag(ShaderFlags.MaterialTable));
        Assert.False(check.Programs[2].VertexMask.HasFlag(ShaderFlags.MaterialTable));

        // NO_MOTION in both forward stages, as the engine's own forward pair: a view nothing reads
        // motion vectors in skips them.
        Assert.True(check.Programs[0].VertexMask.HasFlag(ShaderFlags.NoMotion));
        Assert.True(check.Programs[0].FragmentMask.HasFlag(ShaderFlags.NoMotion));
        Assert.Contains("#define SURFACE_HAS_VERTEX 1", check.Programs[0].Text,
            StringComparison.Ordinal);
        Assert.Contains("#line 1 \"Waves.hlsl\"", check.Programs[0].Text,
            StringComparison.Ordinal);
        Assert.Equal(4, check.Block.Properties.Count);
    }

    [Fact]
    public void AnUnlitCutOutUsesItsAlphaCutoffAndACommentedVertexIsNone()
    {
        if (!HaveCompiler())
        {
            return;
        }

        ShaderCheck check = new ShaderCheck();
        check.Run(Leaf, "Leaf.hlsl", LibraryOptions());
        Assert.True(check.IsOk, Errors(check));
        Assert.Equal(SurfaceModel.Unlit, check.Surface);
        Assert.False(check.HasVertex);
        Assert.Contains("#define SURFACE_HAS_ALPHA_CUTOFF 1", check.Programs[1].Text,
            StringComparison.Ordinal);
        Assert.DoesNotContain("SURFACE_HAS_VERTEX", check.Programs[1].Text,
            StringComparison.Ordinal);
    }

    /// A distortion surface's forward program writes an offset in the distortion pass alone, so it
    /// cooks without the G-buffer, cut-out and fade variants, and reads the material's
    /// DistortionStrength; its depth and pick programs are as any surface's. Every variant
    /// compiles.
    [Fact]
    public void ADistortionSurfaceWritesItsOffsetInItsOwnTemplate()
    {
        if (!HaveCompiler())
        {
            return;
        }

        ShaderCheck check = new ShaderCheck();
        check.Run(Shimmer, "Shimmer.hlsl", LibraryOptions());
        Assert.True(check.IsOk, Errors(check));
        Assert.Equal(SurfaceModel.Distortion, check.Surface);
        Assert.Equal(3, check.Programs.Count);
        Assert.Equal(ShaderCheck.SurfaceDistortionFragmentMask, check.Programs[0].FragmentMask);
        Assert.Equal(ShaderCheck.SurfaceDistortionFragmentMask, check.FragmentMask);
        Assert.Equal(ShaderCheck.SurfaceForwardVertexMask, check.Programs[0].VertexMask);
        Assert.Contains("#include \"surface/forward_distortion.hlsli\"", check.Programs[0].Text,
            StringComparison.Ordinal);
        Assert.Contains("#define SURFACE_HAS_DISTORTION_STRENGTH 1", check.Programs[0].Text,
            StringComparison.Ordinal);
        Assert.Contains("#include \"surface/depth.hlsli\"", check.Programs[1].Text,
            StringComparison.Ordinal);
        Assert.Equal(ShaderCheck.SurfaceDepthFragmentMask, check.Programs[1].FragmentMask);
    }

    [Fact]
    public void AnErrorInSurfaceKeepsTheAuthorsLine()
    {
        if (!HaveCompiler())
        {
            return;
        }

        ShaderCheckOptions options = LibraryOptions();
        options.Depth = ShaderCheckDepth.BaseVariants;
        ShaderCheck check = new ShaderCheck();
        check.Run(
            "// surface: lit\nproperties\n{\n    float Glow = 1;\n}\nvoid Surface(SurfaceInput input, inout SurfaceOutput surface) {\n    surface.emissive = Glw;\n}\n",
            "Lava.hlsl", options);
        Assert.NotEmpty(check.Errors);
        Assert.Equal("Lava.hlsl", check.Errors[0].File);
        Assert.Equal(7u, check.Errors[0].Line);
    }

    [Fact]
    public void TheDirectivesWordVariantsLinesAndALowLevelShader()
    {
        ShaderCheck bad = new ShaderCheck();
        bad.Run("// surface: shiny\n", "a.hlsl");
        Assert.Single(bad.Errors);
        Assert.Equal(1u, bad.Errors[0].Line);
        Assert.Contains("'shiny' is not a surface model", bad.Errors[0].Message,
            StringComparison.Ordinal);

        ShaderCheck variants = new ShaderCheck();
        variants.Run("// surface: lit\n// variants(fragment): GBUFFER\n", "b.hlsl");
        Assert.Single(variants.Errors);
        Assert.Contains("variants are the engine's", variants.Errors[0].Message,
            StringComparison.Ordinal);

        // A low-level shader stays one program of its own.
        ShaderCheck low = new ShaderCheck();
        low.Run("properties\n{\n    float A = 1;\n}\n", "c.hlsl");
        Assert.Equal(SurfaceModel.None, low.Surface);

        Assert.True(ShaderCheck.DefinesVertexFunction("void  Vertex (inout VertexInput v) {}"));
        Assert.False(ShaderCheck.DefinesVertexFunction(
            "/* void Vertex(inout VertexInput v) {} */ void VertexColour() {}"));
        Assert.False(ShaderCheck.DefinesVertexFunction("voidVertex(x)"));
    }

    /// A property's name is a global in the generated code: one the engine's shaders already declare
    /// is reported at the property's line, not in the engine's file.
    [Fact]
    public void APropertyNamedLikeAnEngineDeclarationIsReportedAtTheProperty()
    {
        if (!HaveCompiler())
        {
            return;
        }

        ShaderCheckOptions options = LibraryOptions();
        options.Depth = ShaderCheckDepth.BaseVariants;
        ShaderCheck check = new ShaderCheck();
        check.Run(
            "// surface: lit\nproperties\n{\n    Color Tint = (1, 1, 1, 1);\n}\nvoid Surface(SurfaceInput input, inout SurfaceOutput surface) { surface.albedo = Tint.rgb; }\n",
            "Paint.hlsl", options);
        Assert.NotEmpty(check.Errors);
        Assert.Equal("Paint.hlsl", check.Errors[0].File);
        Assert.Equal(4u, check.Errors[0].Line);
        Assert.Contains("property 'Tint' takes a name the engine's shaders",
            check.Errors[0].Message, StringComparison.Ordinal);
    }

    private static bool HaveCompiler()
    {
        using ShaderCompiler compiler = new ShaderCompiler();
        return compiler.Initialize().IsOk;
    }

    private static ShaderCheckOptions LibraryOptions() => new ShaderCheckOptions
    {
        ShaderLibrary = DataRoot.DataPath(DataRoot.FindDataRoot(), "Engine/Shaders"),
    };

    private static string Errors(ShaderCheck check)
    {
        StringBuilder text = new StringBuilder();
        foreach (ShaderDiagnostic error in check.Errors)
        {
            _ = text.Append('\n').Append(error.Format());
        }

        return text.ToString();
    }
}
