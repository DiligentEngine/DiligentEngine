namespace Diligent.Shaders.System.Tests;

using global::System;
using global::System.Collections.Generic;
using global::System.Text;
using Diligent.RHI;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using Path = Diligent.Core.IO.Path;
using ShaderCompiler = Diligent.Shaders.ShaderCompiler;
using ShaderSystem = Diligent.Shaders.ShaderSystem;
using ShaderStage = Diligent.Shaders.ShaderStage;

/// Shaders pulled from real files, and the hot reload built on top.
public class FileProviderTests : IClassFixture<NullDeviceFixture>
{
    private readonly NullDeviceFixture m_fixture;

    public FileProviderTests(NullDeviceFixture fixture) => m_fixture = fixture;

    /// A fresh root for one test, emptied first.
    ///
    /// Under the build tree the suite runs in, where the port's other suites put their
    /// scratch data, but returned ABSOLUTE: the Beef's temp path was absolute and
    /// ReloadWorksWithAnAbsoluteRoot is a regression test about exactly that, so the full
    /// path is what the mount is given.
    private static string MakeRoot(string name)
    {
        string relative = $"scratch_provider_{name}";
        _ = RemoveDirectoryRecursive(relative);
        Assert.True(CreateDirectory(relative));
        return global::System.IO.Path.GetFullPath(relative);
    }

    private static void Write(string directory, string fileName, string text) =>
        _ = WriteFile(Path.Join(directory, fileName), Encoding.UTF8.GetBytes(text));

    /// The manifest is scanned eagerly and maps stems to names and double extensions to
    /// stages, while the sources themselves are read only when asked for.
    [Fact]
    public void TheManifestMapsStemsAndStages()
    {
        string root = MakeRoot("manifest");
        try
        {
            Write(root, "tonemap.ps.hlsl", "float4 main() : SV_Target0 { return 0; }\n");
            Write(root, "skin.vs.hlsl",
                "float4 main() : SV_Position { return float4(0, 0, 0, 1); }\n");
            Write(root, "blur.cs.hlsl", "[numthreads(1,1,1)] void main() {}\n");

            // Shared code and unrelated files are not stages.
            Write(root, "common.hlsli", "#define SHARED 1\n");
            Write(root, "notes.txt", "not a shader\n");

            FileShaderSourceProvider provider = new FileShaderSourceProvider();
            Assert.True(provider.Initialize(new NativeFileSystem(root), string.Empty).IsOk);
            Assert.Equal(3, provider.ShaderFileCount);
            Assert.Empty(provider.Folder);

            List<string> names = [];
            provider.CollectShaderNames(names);
            Assert.Equal(3, names.Count);

            StringBuilder source = new StringBuilder();
            StringBuilder entryPoint = new StringBuilder();
            Assert.True(provider.FetchSource("tonemap", ShaderStage.Fragment, source,
                entryPoint));
            Assert.Contains("SV_Target0", source.ToString(), StringComparison.Ordinal);
            Assert.Equal("main", entryPoint.ToString());

            // The stage is part of the identity: the same stem in another stage is a miss.
            Assert.False(provider.FetchSource("tonemap", ShaderStage.Vertex, source,
                entryPoint));
            Assert.False(provider.FetchSource("nosuchshader", ShaderStage.Fragment, source,
                entryPoint));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    /// A root that does not exist is refused, so a caller falls back loudly rather than
    /// serving nothing in silence.
    [Fact]
    public void AMissingRootIsRefused()
    {
        FileShaderSourceProvider provider = new FileShaderSourceProvider();
        Assert.False(provider
            .Initialize(new NativeFileSystem("no_such_shader_root"), "Shaders").IsOk);
        Assert.Equal(0, provider.ShaderFileCount);
    }

    /// The shader system PULLS from the provider on a miss, and an include resolves through
    /// the root.
    [Fact]
    public void TheSystemPullsFromTheProvider()
    {
        IDevice device = m_fixture.RequireDevice();
        ShaderCompiler compiler = m_fixture.RequireCompiler();

        string root = MakeRoot("pull");
        try
        {
            Write(root, "shared.hlsli",
                "float4 Shared() { return float4(0, 1, 0, 1); }\n");
            Write(root, "viainclude.ps.hlsl", """
                #include "shared.hlsli"
                float4 main() : SV_Target0 { return Shared(); }
                """);

            FileShaderSourceProvider provider = new FileShaderSourceProvider();
            Assert.True(provider.Initialize(new NativeFileSystem(root), string.Empty).IsOk);

            using ShaderSystem shaders = new ShaderSystem(compiler, device);
            shaders.OptimizationLevel = 0;
            shaders.SetSourceProvider(provider);

            // The provider is the include resolver too, so the #include is read back through
            // the same mount the source came from rather than off a native -I path.
            shaders.SetIncludeResolver(provider);

            // Nothing was registered, so this can only have come from the provider, and it
            // only compiles if the include resolved.
            Assert.True(shaders.GetVariant("viainclude", ShaderStage.Fragment,
                ShaderFlags.None).IsValid, "the source was pulled and its include resolved");
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    /// A provider fetched source is canonicalized against its declared mask, EXACTLY as the
    /// cooked path does. Development and a shipped build must agree, and it dedupes: a stage
    /// that ignores a flag stops compiling a variant per value of it.
    [Fact]
    public void DevelopmentCanonicalizesLikeTheCookedPath()
    {
        IDevice device = m_fixture.RequireDevice();
        ShaderCompiler compiler = m_fixture.RequireCompiler();

        string root = MakeRoot("canon");
        try
        {
            // Declares SKINNED only.
            Write(root, "declared.ps.hlsl", """
                // variants: SKINNED
                float4 main() : SV_Target0 {
                #ifdef SKINNED
                    return float4(1, 0, 0, 1);
                #endif
                    return float4(0, 0, 1, 1);
                }
                """);

            FileShaderSourceProvider provider = new FileShaderSourceProvider();
            Assert.True(provider.Initialize(new NativeFileSystem(root), string.Empty).IsOk);

            using ShaderSystem shaders = new ShaderSystem(compiler, device);
            shaders.OptimizationLevel = 0;
            shaders.SetSourceProvider(provider);

            ShaderModuleHandle plain = shaders.GetVariant("declared", ShaderStage.Fragment,
                ShaderFlags.None);
            Assert.True(plain.IsValid);

            // GBUFFER is not declared, so it is stripped and this must be the SAME module,
            // not a second compile of an identical shader.
            Assert.Equal(plain, shaders.GetVariant("declared", ShaderStage.Fragment,
                ShaderFlags.GBuffer));

            // SKINNED is declared, so it is genuinely a different variant.
            Assert.NotEqual(plain, shaders.GetVariant("declared", ShaderStage.Fragment,
                ShaderFlags.Skinned));

            // A registered source has no mask, so its raw flags all apply.
            shaders.RegisterSource("raw", ShaderStage.Fragment, """
                float4 main() : SV_Target0 {
                #ifdef GBUFFER
                    return float4(1, 0, 0, 1);
                #endif
                    return float4(0, 0, 1, 1);
                }
                """, "main");
            ShaderModuleHandle rawPlain = shaders.GetVariant("raw", ShaderStage.Fragment,
                ShaderFlags.None);
            ShaderModuleHandle rawGBuffer = shaders.GetVariant("raw", ShaderStage.Fragment,
                ShaderFlags.GBuffer);
            Assert.True(rawPlain.IsValid && rawGBuffer.IsValid);
            Assert.NotEqual(rawPlain, rawGBuffer);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    /// An edit is picked up: the changed source is dropped, its variants go, and the version
    /// moves so a pipeline cache rebuilds.
    [Fact]
    public void AnEditIsPickedUp()
    {
        IDevice device = m_fixture.RequireDevice();
        ShaderCompiler compiler = m_fixture.RequireCompiler();

        string root = MakeRoot("reload");
        try
        {
            Write(root, "live.ps.hlsl",
                "float4 main() : SV_Target0 { return float4(1,0,0,1); }\n");

            FileShaderSourceProvider provider = new FileShaderSourceProvider();
            Assert.True(provider.Initialize(new NativeFileSystem(root), string.Empty).IsOk);

            using ShaderSystem shaders = new ShaderSystem(compiler, device);
            shaders.OptimizationLevel = 0;
            shaders.SetSourceProvider(provider);
            Assert.True(shaders.GetVariant("live", ShaderStage.Fragment, ShaderFlags.None)
                .IsValid);
            Assert.Equal(0ul, shaders.Version("live"));

            Write(root, "live.ps.hlsl",
                "float4 main() : SV_Target0 { return float4(0,1,0,1); }\n");

            // The provider throttles its sweep, so the poll has to be driven the number of
            // times a frame loop would drive it.
            int reloaded = 0;
            for (uint i = 0; i < FileShaderSourceProvider.PollEveryNCalls * 2; i++)
            {
                reloaded += shaders.PumpReloads();
                if (reloaded > 0)
                {
                    break;
                }
            }

            Assert.True(reloaded > 0, "the edit was seen");
            Assert.True(shaders.Version("live") >= 1);
            Assert.True(shaders.GetVariant("live", ShaderStage.Fragment, ShaderFlags.None)
                .IsValid, "and the shader still resolves afterwards");
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    /// A registered (project) shader that includes a library file the provider serves: its
    /// failure is remembered, and fixing the library and reloading gives it another compile,
    /// since the provider cannot say which registered shaders include the file. A compiled one
    /// is rebuilt by a later edit too, not kept from before it: only the provider's own
    /// shaders were dropped.
    [Fact]
    public void AReloadRetriesARegisteredShadersRememberedFailure()
    {
        IDevice device = m_fixture.RequireDevice();
        ShaderCompiler compiler = m_fixture.RequireCompiler();

        string root = MakeRoot("reloadfailure");
        try
        {
            Write(root, "reload_common.hlsli", "// v1\n");
            Write(root, "corpus.ps.hlsl", "#include \"reload_common.hlsli\"\n"
                + "float4 main() : SV_Target0 { return 1; }\n");

            FileShaderSourceProvider provider = new FileShaderSourceProvider();
            Assert.True(provider.Initialize(new NativeFileSystem(root), string.Empty).IsOk);
            using ShaderSystem shaders = new ShaderSystem(compiler, device);
            shaders.OptimizationLevel = 0;
            shaders.SetSourceProvider(provider);
            shaders.SetIncludeResolver(provider);

            // The library does not yet define what the project shader needs: it fails,
            // remembered.
            shaders.RegisterSource("user", ShaderStage.Fragment,
                "#include \"reload_common.hlsli\"\n"
                + "float4 main() : SV_Target0 { return float4(COMMON_RED, 0, 0, 1); }\n",
                "main");
            Assert.False(shaders.GetVariant("user", ShaderStage.Fragment, ShaderFlags.None)
                .IsValid);
            Assert.Equal(1, shaders.FailedVariantCount);

            Write(root, "reload_common.hlsli",
                "// v2, bigger than before\n#define COMMON_RED 1\n");
            Assert.Equal(2, PumpUntilReloaded(shaders));
            Assert.Equal(1ul, shaders.Version("user"));
            Assert.True(shaders.GetVariant("user", ShaderStage.Fragment, ShaderFlags.None)
                .IsValid, "the project shader that needed it now compiles");

            Write(root, "reload_common.hlsli",
                "// v3, bigger than both before it\n#define COMMON_RED 0.5\n");
            Assert.Equal(2, PumpUntilReloaded(shaders));
            Assert.Equal(2ul, shaders.Version("user"));
            Assert.True(shaders.GetVariant("user", ShaderStage.Fragment, ShaderFlags.None)
                .IsValid);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    /// Reload detection works with an ABSOLUTE root.
    ///
    /// A regression test: the mount joins its root with each relative name, so a root that is
    /// already absolute is the case where a path can end up normalised differently from the
    /// one the change source reports, and a changed file then matches nothing. Nothing
    /// changing is reported until something does.
    [Fact]
    public void ReloadWorksWithAnAbsoluteRoot()
    {
        string root = MakeRoot("absolute");
        try
        {
            // MakeRoot returns an absolute path, which is the point: this asserts the
            // provider handles it rather than only handling a relative one.
            Assert.True(Path.IsAbsolute(root), "the root under test is absolute");

            Write(root, "hot.ps.hlsl",
                "float4 main() : SV_Target0 { return float4(1,0,0,1); }\n");

            FileShaderSourceProvider provider = new FileShaderSourceProvider();
            Assert.True(provider.Initialize(new NativeFileSystem(root), string.Empty).IsOk);

            List<string> changed = [];

            // Nothing has been touched since the mount was made, so polling past the throttle
            // must report nothing. A provider that reports a change here would reload every
            // frame forever.
            for (uint i = 0; i <= FileShaderSourceProvider.PollEveryNCalls * 2; i++)
            {
                provider.PollChanges(changed);
            }

            Assert.Empty(changed);

            Write(root, "hot.ps.hlsl",
                "float4 main() : SV_Target0 { return float4(0,1,0,1); }\n");

            for (uint i = 0; i <= FileShaderSourceProvider.PollEveryNCalls * 2; i++)
            {
                if (provider.PollChanges(changed))
                {
                    break;
                }
            }

            Assert.Single(changed);
            Assert.Equal("hot", changed[0]);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    /// An .hlsli edit reloads EVERY shader the provider serves. Which shaders include it is
    /// unknown, so a full recompile is the correct answer rather than a guess.
    [Fact]
    public void AnIncludeEditReloadsEverything()
    {
        string root = MakeRoot("includereload");
        try
        {
            Write(root, "shared.hlsli", "static const float kTint = 1.0;\n");
            Write(root, "one.ps.hlsl", """
                #include "shared.hlsli"
                float4 main() : SV_Target0 { return float4(kTint, 0, 0, 1); }
                """);
            Write(root, "two.ps.hlsl", """
                #include "shared.hlsli"
                float4 main() : SV_Target0 { return float4(0, kTint, 0, 1); }
                """);

            FileShaderSourceProvider provider = new FileShaderSourceProvider();
            Assert.True(provider.Initialize(new NativeFileSystem(root), string.Empty).IsOk);

            Write(root, "shared.hlsli", "static const float kTint = 0.5;\n");

            List<string> changed = [];
            for (uint i = 0; i < FileShaderSourceProvider.PollEveryNCalls * 2; i++)
            {
                if (provider.PollChanges(changed))
                {
                    break;
                }
            }

            // Every shader, since the includers are unknown, and the include itself, so the
            // shader system rebuilds the registered shaders that include.
            Assert.Equal(3, changed.Count);
            bool namesInclude = false;
            foreach (string name in changed)
            {
                namesInclude = namesInclude
                    || name.EndsWith("shared.hlsli", StringComparison.Ordinal);
            }

            Assert.True(namesInclude, "the include is named");
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    /// A game reads the effects' tables from the cooked pack.
    [Fact]
    public void EffectsAreServedByNameAndByFlagFromThePack()
    {
        IDevice device = m_fixture.RequireDevice();

        CookedShaderPack pack = new CookedShaderPack();
        ShaderEffectBlock wind = new ShaderEffectBlock();
        ShaderProperties.ParseEffect(
            "effect Wind : WIND\n{\n    float Strength = 0 [0, 2] (gate);\n"
            + "    float Speed = 1 [0, 20];\n    float Height = 1 [0.01, 100];\n}\n", 0,
            wind);
        Assert.True(wind.IsOk);
        Assert.True(pack.AddEffect(wind.Effect, out string error));

        // A game's: no compiler.
        using ShaderSystem shaders = new ShaderSystem(device);
        Assert.Null(shaders.FindEffect("Wind"));
        shaders.SetCookedPack(pack);
        ShaderEffect? byName = shaders.FindEffect("Wind");
        Assert.NotNull(byName);
        Assert.Equal(ShaderFlags.Wind, byName.Flag);
        Assert.Equal(3, byName.Properties.Count);
        Assert.Equal(0u, byName.GateIndex);
        Assert.Equal(16u, byName.UniformSize);
        Assert.Same(byName, shaders.EffectForFlag(ShaderFlags.Wind));
        Assert.Null(shaders.EffectForFlag(ShaderFlags.Dither));
        Assert.Null(shaders.FindEffect("Gust"));
        Assert.Equal(1, shaders.Effects.Count);
        shaders.SetCookedPack(null);
    }

    /// The editor parses them from the sources it serves.
    [Fact]
    public void InDevelopmentEffectsAreParsedFromTheProvidersIncludes()
    {
        IDevice device = m_fixture.RequireDevice();

        string root = MakeRoot("effects");
        try
        {
            string surface = Path.Join(root, "surface");
            Assert.True(CreateDirectory(surface));
            Write(root, "sway.vs.hlsl",
                "// variants: WIND\n#include \"surface/wind_fx.hlsli\"\n"
                + "float4 main(uint id : SV_VertexID) : SV_Position { return float4(0,0,0,1); }\n");

            // An include in a subfolder, as the corpus's surface templates are.
            Write(surface, "wind_fx.hlsli",
                "effect Wind : WIND\n{\n    float Strength = 0 (gate);\n}\n");
            Write(root, "plain.hlsli", "float Plain() { return 1; }\n");

            FileShaderSourceProvider provider = new FileShaderSourceProvider();
            Assert.True(provider.Initialize(new NativeFileSystem(root), string.Empty).IsOk);
            List<string> includes = [];
            provider.CollectIncludeNames(includes);
            Assert.Equal(2, includes.Count);

            using ShaderSystem shaders = new ShaderSystem(device);
            shaders.SetSourceProvider(provider);
            shaders.SetIncludeResolver(provider);
            ShaderEffect? wind = shaders.FindEffect("Wind");
            Assert.NotNull(wind);
            Assert.Equal(ShaderFlags.Wind, wind.Flag);
            Assert.Same(wind, shaders.EffectForFlag(ShaderFlags.Wind));
            Assert.Equal(1, shaders.Effects.Count);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    /// Drives the poll the number of times a frame loop would, past the provider's throttle.
    private static int PumpUntilReloaded(ShaderSystem shaders)
    {
        int reloaded = 0;
        for (uint i = 0; i < FileShaderSourceProvider.PollEveryNCalls * 2; i++)
        {
            reloaded += shaders.PumpReloads();
            if (reloaded > 0)
            {
                break;
            }
        }

        return reloaded;
    }
}
