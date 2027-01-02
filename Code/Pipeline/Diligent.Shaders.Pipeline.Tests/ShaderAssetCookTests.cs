namespace Diligent.Shaders.Pipeline.Tests;

using global::System;
using global::System.Collections.Generic;
using global::System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.Shaders.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

/// The custom shader cook: one .hlsl file with both stages, its properties block and its variant
/// lattices, through ShaderAssetBuilder into an output content database. A good shader cooks every
/// declared variant and writes the expanded source, both entries, both lattices and the property
/// table; a broken one fails the cook with its file and line; a flag the file tests but no stage
/// declares fails it; the toon sample's real shader, which includes the engine's vertex library,
/// cooks against the data root.
///
/// The cases install a logger of their own to read what the cook reported, which is process wide, so
/// the suite's classes share one non parallel collection.
[Collection("ShadersPipeline")]
public sealed class ShaderAssetCookTests
{
    private const string SourceRoot = "scratch_shaders_pipeline_src";
    private const string CookedRoot = "scratch_shaders_pipeline_out";
    private const string ProductType = "Diligent.Shaders.Resource.ShaderSource";

    /// A one file shader: a properties block, a lattice per stage, VSMain and PSMain.
    private const string Good = """
        // variants(vertex): SKINNED
        // variants(fragment): ALPHA_TEST
        properties
        {
            Color   Tint     = (1, 0.5, 0);
            float   Strength = 2 [0, 4];
            Texture AlbedoMap;
            Sampler MainSampler;
        }
        struct VSOut { float4 pos : SV_Position; float2 uv : TEXCOORD0; };
        VSOut VSMain(uint id : SV_VertexID) {
            VSOut o; o.uv = float2(id & 1, id >> 1);
        #ifdef SKINNED
            o.uv *= 2.0;
        #endif
            o.pos = float4(o.uv, 0, 1); return o;
        }
        float4 PSMain(VSOut input) : SV_Target0 {
            float4 c = AlbedoMap.Sample(MainSampler, input.uv) * Tint * Strength;
        #ifdef ALPHA_TEST
            if (c.a < 0.5) discard;
        #endif
            return c;
        }
        """;

    /// The same kind of shader with a mistake on line 6.
    private const string Broken = """
        properties
        {
            float Strength = 2;
        }
        float4 VSMain(uint id : SV_VertexID) : SV_Position { return float4(0, 0, 0, 1); }
        float4 PSMain() : SV_Target0 { return float4(1, 1, 1, 1) * Strenght; }
        """;

    /// Tests GBUFFER, which neither stage declares.
    private const string Undeclared = """
        // variants(fragment): ALPHA_TEST
        float4 VSMain(uint id : SV_VertexID) : SV_Position { return float4(0, 0, 0, 1); }
        float4 PSMain() : SV_Target0 {
        #ifdef GBUFFER
            return float4(0, 0, 0, 1);
        #endif
            return float4(1, 1, 1, 1);
        }
        """;

    [Fact]
    public void AOneFileShaderCooksItsVariantsEntriesLatticesAndTable()
    {
        if (!HaveCompiler())
        {
            // No DXC runtime.
            return;
        }

        Fresh();
        try
        {
            Assert.True(Cook(Good, string.Empty, out ShaderSource? source).IsOk);
            Assert.NotNull(source);
            Assert.Equal("custom", source.Name);
            Assert.Equal("VSMain", source.VertexEntryPoint);
            Assert.Equal("PSMain", source.FragmentEntryPoint);
            Assert.Equal((uint)ShaderFlags.Skinned, source.VertexVariantMask);
            Assert.Equal((uint)ShaderFlags.AlphaTest, source.FragmentVariantMask);

            // The expanded source: the block replaced by its declarations, line numbers kept.
            Assert.DoesNotContain("properties\n{", source.FragmentSource,
                StringComparison.Ordinal);
            Assert.Contains("cbuffer Material : register(b0, space2)", source.FragmentSource,
                StringComparison.Ordinal);
            Assert.Contains("#line 10 \"shader.hlsl\"", source.FragmentSource,
                StringComparison.Ordinal);

            List<ShaderProperty> table = [];
            source.GetProperties(table);
            Assert.Equal(4, table.Count);
            Assert.Equal("Tint", table[0].Name);
            Assert.Equal(ShaderPropertyType.Color, table[0].Type);
            Assert.Equal(1.0f, table[0].Value.W);
            Assert.Equal("Strength", table[1].Name);
            Assert.Equal(16u, table[1].Offset);
            Assert.True(table[1].HasRange);
            Assert.Equal(4.0f, table[1].RangeMax);
            Assert.Equal(ShaderPropertyType.Texture, table[2].Type);
            Assert.Equal(ShaderPropertyType.Sampler, table[3].Type);
            Assert.Equal(32u, source.UniformSize);
        }
        finally
        {
            Clean();
        }
    }

    /// A distortion surface's product says it is one, which is what its materials are checked
    /// against; any other shader's does not.
    [Fact]
    public void ADistortionSurfacesProductSaysItIsOne()
    {
        if (!HaveCompiler())
        {
            return;
        }

        Fresh();
        try
        {
            const string Shimmer = """
                // surface: distortion
                void Surface(SurfaceInput input, inout SurfaceOutput surface) {
                    surface.distortion = float2(1.0, 0.0);
                }
                """;
            string dataRoot = DataRoot.FindDataRoot();
            Assert.NotEqual(string.Empty, dataRoot);
            Assert.True(Cook(Shimmer, dataRoot, out ShaderSource? shimmer).IsOk);
            Assert.NotNull(shimmer);
            Assert.True(shimmer.DistortionSurface);
            Assert.Equal((uint)ShaderCheck.SurfaceDistortionFragmentMask,
                shimmer.FragmentVariantMask);

            Assert.True(Cook(Good, string.Empty, out ShaderSource? other).IsOk);
            Assert.NotNull(other);
            Assert.False(other.DistortionSurface);
        }
        finally
        {
            Clean();
        }
    }

    [Fact]
    public void ACompileErrorFailsTheCookWithTheFileAndTheAuthorsLine()
    {
        if (!HaveCompiler())
        {
            return;
        }

        Fresh();
        ErrorLines errors = new ErrorLines();
        ILogger? previous = GlobalLogger.Detach();
        GlobalLogger.Init(errors);
        try
        {
            Assert.False(Cook(Broken, string.Empty, out _).IsOk);
            Assert.Contains("shader.hlsl:6:", errors.Text, StringComparison.Ordinal);
            Assert.Contains("Strenght", errors.Text, StringComparison.Ordinal);
        }
        finally
        {
            Restore(previous);
            Clean();
        }
    }

    [Fact]
    public void AMalformedPropertiesBlockFailsWithItsLine()
    {
        Fresh();
        ErrorLines errors = new ErrorLines();
        ILogger? previous = GlobalLogger.Detach();
        GlobalLogger.Init(errors);
        try
        {
            Assert.False(Cook("properties\n{\n    Colour Tint;\n}\n", string.Empty, out _).IsOk);
            Assert.Contains("shader.hlsl:3: unknown property type 'Colour'", errors.Text,
                StringComparison.Ordinal);
        }
        finally
        {
            Restore(previous);
            Clean();
        }
    }

    [Fact]
    public void AFlagTheFileTestsButNoStageDeclaresFailsTheCook()
    {
        Fresh();
        ErrorLines errors = new ErrorLines();
        ILogger? previous = GlobalLogger.Detach();
        GlobalLogger.Init(errors);
        try
        {
            Assert.False(Cook(Undeclared, string.Empty, out _).IsOk);
            Assert.Contains("tests GBUFFER but no stage declares it", errors.Text,
                StringComparison.Ordinal);
        }
        finally
        {
            Restore(previous);
            Clean();
        }
    }

    /// A source file that is not there is an ERROR rather than an empty shader: an empty one would
    /// cook, ship, and fail to draw with nothing said about why.
    [Fact]
    public void AMissingSourceFileFailsTheBuild()
    {
        Fresh();
        try
        {
            NativeFileSystem sourceMount = new NativeFileSystem(SourceRoot);
            NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase database = new ContentDatabase(cookedMount, serializers, "rasset");
            Instance? instance = database.RootGroup.CreateInstance("missing", ProductType);
            Assert.NotNull(instance);

            ShaderAsset asset = new ShaderAsset();
            ShaderImporter.Import("missing", "does_not_exist.hlsl", asset);
            AssetBuildContext context = new AssetBuildContext
            {
                Sources = sourceMount,
                Output = instance,
            };
            Assert.False(new ShaderAssetBuilder().Build(asset, context).IsOk);
        }
        finally
        {
            Clean();
        }
    }

    /// The toon sample's shader: a low level shader that includes the engine's forward vertex
    /// library (under VSMain) and declares the frame's sets itself. It cooks against the data root,
    /// every variant of both stages.
    [Fact]
    public void TheToonSamplesShaderCooksAgainstTheEnginesShaderLibrary()
    {
        string dataRoot = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, dataRoot);
        string toon = System.IO.File.ReadAllText(
            DataRoot.DataPath(dataRoot, "Samples/Shaders/toon/toon.hlsl"));
        if (!HaveCompiler())
        {
            return;
        }

        Fresh();
        ErrorLines errors = new ErrorLines();
        ILogger? previous = GlobalLogger.Detach();
        GlobalLogger.Init(errors);
        try
        {
            Result result = Cook(toon, dataRoot, out ShaderSource? source);
            Assert.True(result.IsOk, $"the toon cooks: {errors.Text}");
            Assert.NotNull(source);
            Assert.Equal((uint)(ShaderFlags.Skinned | ShaderFlags.Instanced
                    | ShaderFlags.MaterialTable),
                source.VertexVariantMask);
            Assert.Equal(
                (uint)(ShaderFlags.AlphaTest | ShaderFlags.GBuffer | ShaderFlags.Dither
                    | ShaderFlags.MaterialTable),
                source.FragmentVariantMask);
            Assert.NotEmpty(source.PropertyNames);
        }
        finally
        {
            Restore(previous);
            Clean();
        }
    }

    /// One name keys a shader in the shader system and a shipped build's pack, so a project shader
    /// named like an engine shader would replace the engine's everywhere. The cook refuses it.
    [Fact]
    public void AProjectShaderCannotTakeAnEngineShadersName()
    {
        string dataRoot = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, dataRoot);
        Fresh();
        ErrorLines errors = new ErrorLines();
        ILogger? previous = GlobalLogger.Detach();
        GlobalLogger.Init(errors);
        try
        {
            Assert.False(Cook(Good, dataRoot, out _, "forward").IsOk);
            Assert.Contains("the name 'forward' is the engine's shader", errors.Text,
                StringComparison.Ordinal);
        }
        finally
        {
            Restore(previous);
            Clean();
        }
    }

    private static bool HaveCompiler()
    {
        using ShaderCompiler compiler = new ShaderCompiler();
        return compiler.Initialize().IsOk;
    }

    private static void Restore(ILogger? previous)
    {
        _ = GlobalLogger.Detach();
        if (previous is not null)
        {
            GlobalLogger.Init(previous);
        }
    }

    private static void Save(NativeFileSystem mount, string name, string text) =>
        Assert.True(mount.Save(name, Encoding.UTF8.GetBytes(text)).IsOk);

    private static void Fresh()
    {
        foreach (string root in new[] { SourceRoot, CookedRoot })
        {
            _ = RemoveDirectoryRecursive(root);
            _ = CreateDirectory(root);
        }

        ShadersPipeline.RegisterAll();
        ShaderResources.RegisterAll();
    }

    private static void Clean()
    {
        _ = RemoveDirectoryRecursive(SourceRoot);
        _ = RemoveDirectoryRecursive(CookedRoot);
    }

    /// One cook of `source` saved as shader.hlsl, its product read back into `outProduct` (null when
    /// the cook failed).
    private static Result Cook(string source, string dataRoot, out ShaderSource? outProduct,
        string name = "custom")
    {
        outProduct = null;
        NativeFileSystem sourceMount = new NativeFileSystem(SourceRoot);
        Save(sourceMount, "shader.hlsl", source);
        NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
        SerializerFactory serializers =
            (stream, mode) => new BinarySerializerContext(stream, mode);

        Guid id;
        Result result;
        {
            ContentDatabase database = new ContentDatabase(cookedMount, serializers, "rasset");
            Instance? instance = database.RootGroup.CreateInstance("shader", ProductType);
            Assert.NotNull(instance);
            id = instance.Id;
            ShaderAsset asset = new ShaderAsset();
            ShaderImporter.Import(name, "shader.hlsl", asset);
            AssetBuildContext context = new AssetBuildContext
            {
                Sources = sourceMount,
                Output = instance,
            };
            result = new ShaderAssetBuilder(dataRoot).Build(asset, context);
        }

        if (result.IsOk)
        {
            ContentDatabase reopened =
                new ContentDatabase(cookedMount, serializers, "rasset");
            outProduct = reopened.ReadObject(id) as ShaderSource;
        }

        return result;
    }

    /// Keeps the error lines logged, so a test can read what the cook reported.
    private sealed class ErrorLines : ILogger
    {
        private readonly StringBuilder m_text = new StringBuilder();

        public LogLevel MinimumLogLevel { get; set; } = LogLevel.Trace;

        public string Name => "errors";

        public string Text => m_text.ToString();

        public bool IsEnabled(LogLevel logLevel) => logLevel < LogLevel.None;

        public void Write(LogLevel logLevel, ReadOnlySpan<char> message)
        {
            if (logLevel != LogLevel.Error)
            {
                return;
            }

            _ = m_text.Append(message).Append('\n');
        }
    }
}
