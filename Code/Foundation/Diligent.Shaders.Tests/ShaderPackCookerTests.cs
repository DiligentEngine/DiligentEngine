namespace Diligent.Shaders.Tests;

using global::System;
using global::System.Collections.Generic;
using global::System.Text;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using MemoryStream = Diligent.Core.IO.MemoryStream;

/// Cooking a corpus of HLSL files into a pack.
///
/// The corpus is BUILT here rather than pointed at the engine's, so the tests own exactly
/// what they assert about: a shader added to the engine later cannot quietly change a variant
/// count.
public class ShaderPackCookerTests
{
    private static ShaderCompiler? MakeCompiler()
    {
        ShaderCompiler compiler = new ShaderCompiler();
        if (!compiler.Initialize().IsOk)
        {
            compiler.Dispose();
            return null;
        }

        return compiler;
    }

    /// A fresh directory for one test's corpus, emptied first so a previous run cannot leak
    /// files into this one's counts.
    ///
    /// Under the build tree the suite runs in, where the port's other suites put theirs,
    /// rather than the Beef's system temp path.
    private static string MakeCorpusDirectory(string name)
    {
        string path = $"scratch_cook_{name}";
        _ = RemoveDirectoryRecursive(path);
        Assert.True(CreateDirectory(path));
        return path;
    }

    private static void WriteShader(string directory, string fileName, string text)
    {
        string path = Diligent.Core.IO.Path.Join(directory, fileName);
        _ = WriteFile(path, Encoding.UTF8.GetBytes(text));
    }

    private static ShaderCookOptions SpirvOnly(string directory, string scratch,
        CookedShaderFormat[] formats)
    {
        ShaderCookOptions options = new ShaderCookOptions();
        options.ShaderDirectory = directory;
        options.ScratchDirectory = scratch;
        options.Formats = formats;
        options.ValidateWgsl = false;
        return options;
    }

    /// A corpus cooks: every stage file becomes its declared variants, and the mask is
    /// recorded so a shipped runtime can canonicalize onto them.
    [Fact]
    public void ACorpusCooksToASpirvPack()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            string corpus = MakeCorpusDirectory("basic");
            try
            {
                // Two declared flags, so four variants.
                WriteShader(corpus, "forward.vs.hlsl", """
                    // variants: SKINNED INSTANCED
                    float4 main(uint id : SV_VertexID) : SV_Position {
                    #ifdef SKINNED
                        return float4(1, 0, 0, 1);
                    #elif defined(INSTANCED)
                        return float4(0, 1, 0, 1);
                    #else
                        return float4(0, 0, 1, 1);
                    #endif
                    }
                    """);

                // No directive at all, so a single variant.
                WriteShader(corpus, "flat.ps.hlsl", """
                    float4 main() : SV_Target0 { return float4(1, 1, 1, 1); }
                    """);

                // Shared code, which must be SKIPPED as a stage file.
                WriteShader(corpus, "shared.hlsli", "#define SHARED_THING 1\n");

                CookedShaderFormat[] formats = [CookedShaderFormat.SpirV];
                CookedShaderPack pack = new CookedShaderPack();
                ShaderCookReport report = new ShaderCookReport();
                ShaderPackCooker.CookEngineShaders(compiler,
                    SpirvOnly(corpus, corpus, formats), pack, report);

                Assert.True(report.Success, string.Join('\n', report.Errors));
                Assert.Empty(report.Errors);
                Assert.Equal(2, report.FilesCooked);

                // Four variants for the vertex shader plus one for the fragment shader.
                Assert.Equal(5, report.VariantsCooked);
                Assert.Equal(5, pack.Count);

                // Every declared variant is present and distinct from the others.
                Assert.True(pack.Find("forward", ShaderStage.Vertex, ShaderFlags.None,
                    CookedShaderFormat.SpirV).TryGetValue(out ReadOnlyMemory<byte> none));
                Assert.True(pack.Find("forward", ShaderStage.Vertex, ShaderFlags.Skinned,
                    CookedShaderFormat.SpirV).TryGetValue(out ReadOnlyMemory<byte> skinned));
                Assert.True(pack.Find("forward", ShaderStage.Vertex, ShaderFlags.Instanced,
                    CookedShaderFormat.SpirV).IsOk);
                Assert.True(pack.Find("forward", ShaderStage.Vertex,
                    ShaderFlags.Skinned | ShaderFlags.Instanced,
                    CookedShaderFormat.SpirV).IsOk);

                // The defines really reached the compile, so the branches differ.
                Assert.False(none.Span.SequenceEqual(skinned.Span),
                    "the variants are not the same blob");

                Assert.True(pack.Find("flat", ShaderStage.Fragment, ShaderFlags.None,
                    CookedShaderFormat.SpirV).IsOk);

                // Every corpus stage records the corpus's entry point, "main".
                Assert.Equal(ShaderCorpus.EntryPoint,
                    pack.EntryPoint("forward", ShaderStage.Vertex));
                Assert.Equal(ShaderCorpus.EntryPoint,
                    pack.EntryPoint("flat", ShaderStage.Fragment));

                // The mask is what a shipped runtime canonicalizes with.
                Assert.Equal(ShaderFlags.Skinned | ShaderFlags.Instanced,
                    pack.DeclaredMask("forward", ShaderStage.Vertex));
                Assert.Equal(ShaderFlags.None,
                    pack.DeclaredMask("flat", ShaderStage.Fragment));
            }
            finally
            {
                _ = RemoveDirectoryRecursive(corpus);
            }
        }
    }

    /// A stage that branches on a flag it did not declare FAILS the cook. Canonicalization
    /// would strip that flag in a shipped build and the visuals would silently be wrong.
    [Fact]
    public void TheDriftLintFailsAnUndeclaredFlag()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            string corpus = MakeCorpusDirectory("drift");
            try
            {
                WriteShader(corpus, "drifty.ps.hlsl", """
                    // variants: SKINNED
                    float4 main() : SV_Target0 {
                    #ifdef GBUFFER
                        return float4(1, 0, 0, 1);
                    #endif
                        return float4(0, 0, 0, 1);
                    }
                    """);

                CookedShaderFormat[] formats = [CookedShaderFormat.SpirV];
                CookedShaderPack pack = new CookedShaderPack();
                ShaderCookReport report = new ShaderCookReport();
                ShaderPackCooker.CookEngineShaders(compiler,
                    SpirvOnly(corpus, corpus, formats), pack, report);

                Assert.False(report.Success, "the cook failed");
                Assert.Single(report.Errors);
                Assert.Contains("GBUFFER", report.Errors[0], StringComparison.Ordinal);
                Assert.Contains("drifty.ps.hlsl", report.Errors[0],
                    StringComparison.Ordinal);

                // The stage is skipped entirely rather than cooked with a stripped flag.
                Assert.Equal(0, pack.Count);
            }
            finally
            {
                _ = RemoveDirectoryRecursive(corpus);
            }
        }
    }

    /// The lint sees THROUGH an include: a stage file is often just a directive and one
    /// include, and the conditionals live in the .hlsli.
    [Fact]
    public void TheDriftLintSeesThroughAnInclude()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            string corpus = MakeCorpusDirectory("include");
            try
            {
                // The stage file's own text is clean. Only the include is not.
                WriteShader(corpus, "viainclude.ps.hlsl", """
                    // variants: SKINNED
                    #include "body.hlsli"
                    """);
                WriteShader(corpus, "body.hlsli", """
                    float4 main() : SV_Target0 {
                    #ifdef EMISSIVE
                        return float4(1, 1, 0, 1);
                    #endif
                        return float4(0, 0, 0, 1);
                    }
                    """);

                CookedShaderFormat[] formats = [CookedShaderFormat.SpirV];
                CookedShaderPack pack = new CookedShaderPack();
                ShaderCookReport report = new ShaderCookReport();
                ShaderPackCooker.CookEngineShaders(compiler,
                    SpirvOnly(corpus, corpus, formats), pack, report);

                Assert.False(report.Success,
                    "linting only the stage file would have passed this");
                Assert.Single(report.Errors);
                Assert.Contains("EMISSIVE", report.Errors[0], StringComparison.Ordinal);
            }
            finally
            {
                _ = RemoveDirectoryRecursive(corpus);
            }
        }
    }

    /// The same corpus cooked twice produces the same bytes, which a build that caches on a
    /// pack's hash depends on.
    [Fact]
    public void TheCookIsReproducible()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            string corpus = MakeCorpusDirectory("repro");
            try
            {
                // Several files, so the directory listing order has a chance to differ
                // between runs and the sort has something to do.
                WriteShader(corpus, "zeta.vs.hlsl",
                    "float4 main() : SV_Position { return float4(0, 0, 0, 1); }\n");
                WriteShader(corpus, "alpha.ps.hlsl",
                    "float4 main() : SV_Target0 { return 0; }\n");
                WriteShader(corpus, "middle.cs.hlsl", """
                    RWStructuredBuffer<uint> Out : register(u0);
                    [numthreads(1,1,1)] void main(uint3 id : SV_DispatchThreadID) { Out[id.x] = 1; }
                    """);

                CookedShaderFormat[] formats = [CookedShaderFormat.SpirV];

                CookedShaderPack first = new CookedShaderPack();
                ShaderCookReport firstReport = new ShaderCookReport();
                ShaderPackCooker.CookEngineShaders(compiler,
                    SpirvOnly(corpus, corpus, formats), first, firstReport);
                Assert.True(firstReport.Success, string.Join('\n', firstReport.Errors));

                CookedShaderPack second = new CookedShaderPack();
                ShaderCookReport secondReport = new ShaderCookReport();
                ShaderPackCooker.CookEngineShaders(compiler,
                    SpirvOnly(corpus, corpus, formats), second, secondReport);
                Assert.True(secondReport.Success);

                MemoryStream firstBytes = new MemoryStream();
                MemoryStream secondBytes = new MemoryStream();
                Assert.True(first.Write(firstBytes).IsOk);
                Assert.True(second.Write(secondBytes).IsOk);

                Assert.Equal(firstBytes.Bytes.Length, secondBytes.Bytes.Length);
                Assert.True(firstBytes.Bytes.SequenceEqual(secondBytes.Bytes),
                    "and byte for byte identical");
            }
            finally
            {
                _ = RemoveDirectoryRecursive(corpus);
            }
        }
    }

    /// However many threads cook, the pack's bytes and the errors are the same, in the same order:
    /// in every format, with a shader whose every variant fails among them.
    [Fact]
    public void ManyThreadsCookThePackOneDoes()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            string corpus = MakeCorpusDirectory("threads");
            try
            {
                for (int i = 0; i < 6; i++)
                {
                    WriteShader(corpus, $"stage{i}.vs.hlsl", $$"""
                        // variants: SKINNED INSTANCED
                        float4 main(uint id : SV_VertexID) : SV_Position
                        {
                        #if defined(SKINNED) && defined(INSTANCED)
                            return float4(id, {{i}}, 3, 1);
                        #elif defined(SKINNED)
                            return float4(id, {{i}}, 2, 1);
                        #elif defined(INSTANCED)
                            return float4(id, {{i}}, 1, 1);
                        #else
                            return float4(id, {{i}}, 0, 1);
                        #endif
                        }
                        """);
                }

                WriteShader(corpus, "broken.vs.hlsl",
                    "// variants: SKINNED INSTANCED\n"
                    + "#if defined(SKINNED) || defined(INSTANCED)\n#endif\nnot hlsl @#$\n");

                (byte[] oneBytes, ShaderCookReport one) = CookWith(compiler, corpus, 0);
                (byte[] manyBytes, ShaderCookReport many) = CookWith(compiler, corpus, 8);

                // Two formats at least cook wherever DXC is (WGSL wants its tools too).
                Assert.True(one.VariantsCooked >= 48);
                Assert.True(one.Errors.Count >= 12);
                Assert.Equal(one.VariantsCooked, many.VariantsCooked);
                Assert.Equal(one.Errors, many.Errors);
                Assert.True(oneBytes.AsSpan().SequenceEqual(manyBytes));
            }
            finally
            {
                _ = RemoveDirectoryRecursive(corpus);
            }
        }
    }

    private static (byte[] Bytes, ShaderCookReport Report) CookWith(ShaderCompiler compiler,
        string corpus, int workers)
    {
        ShaderCookOptions options = SpirvOnly(corpus, corpus,
            [CookedShaderFormat.SpirV, CookedShaderFormat.Dxil, CookedShaderFormat.Wgsl]);
        options.Workers = workers;
        CookedShaderPack pack = new CookedShaderPack();
        ShaderCookReport report = new ShaderCookReport();
        ShaderPackCooker.CookEngineShaders(compiler, options, pack, report);
        MemoryStream bytes = new MemoryStream();
        Assert.True(pack.Write(bytes).IsOk);
        return (bytes.Bytes.ToArray(), report);
    }

    /// A shader DXC refuses is reported with its diagnostic, and the rest of the corpus still
    /// cooks: one broken shader must not hide the others.
    [Fact]
    public void ABrokenShaderDoesNotStopTheCook()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            string corpus = MakeCorpusDirectory("broken");
            try
            {
                WriteShader(corpus, "good.ps.hlsl",
                    "float4 main() : SV_Target0 { return 0; }\n");
                WriteShader(corpus, "broken.ps.hlsl", "this is not valid hlsl @#$\n");

                CookedShaderFormat[] formats = [CookedShaderFormat.SpirV];
                CookedShaderPack pack = new CookedShaderPack();
                ShaderCookReport report = new ShaderCookReport();
                ShaderPackCooker.CookEngineShaders(compiler,
                    SpirvOnly(corpus, corpus, formats), pack, report);

                Assert.False(report.Success, "the cook is not clean");
                Assert.Single(report.Errors);
                Assert.Contains("broken.ps.hlsl", report.Errors[0],
                    StringComparison.Ordinal);

                // The good one still made it, so the report is a list of what to fix rather
                // than a stop at the first problem.
                Assert.True(pack.Find("good", ShaderStage.Fragment, ShaderFlags.None,
                    CookedShaderFormat.SpirV).IsOk);
            }
            finally
            {
                _ = RemoveDirectoryRecursive(corpus);
            }
        }
    }

    /// A directory that does not exist is reported rather than treated as an empty corpus,
    /// which would cook a silently empty pack.
    [Fact]
    public void AMissingDirectoryIsReported()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            CookedShaderFormat[] formats = [CookedShaderFormat.SpirV];
            CookedShaderPack pack = new CookedShaderPack();
            ShaderCookReport report = new ShaderCookReport();
            ShaderPackCooker.CookEngineShaders(compiler,
                SpirvOnly("no_such_shader_directory", ".", formats), pack, report);

            Assert.False(report.Success);
            Assert.Single(report.Errors);
            Assert.True(pack.IsEmpty);
        }
    }

    /// The file name convention: the stem is the shader name and the double extension is the
    /// stage, and anything else is not a stage file.
    [Fact]
    public void StageFileNamesAreParsed()
    {
        Assert.True(ShaderPackCooker.ParseStageFile("tonemap.ps.hlsl",
            out ShaderStage stage, out string stem));
        Assert.Equal(ShaderStage.Fragment, stage);
        Assert.Equal("tonemap", stem);

        Assert.True(ShaderPackCooker.ParseStageFile("skin.vs.hlsl", out stage, out stem));
        Assert.Equal(ShaderStage.Vertex, stage);
        Assert.Equal("skin", stem);

        Assert.True(ShaderPackCooker.ParseStageFile("blur.cs.hlsl", out stage, out stem));
        Assert.Equal(ShaderStage.Compute, stage);
        Assert.Equal("blur", stem);

        // Shared code, not a stage.
        Assert.False(ShaderPackCooker.ParseStageFile("common.hlsli", out stage, out stem));
        Assert.False(ShaderPackCooker.ParseStageFile("notes.txt", out stage, out stem));

        // A missing stage marker is not a stage file either.
        Assert.False(ShaderPackCooker.ParseStageFile("plain.hlsl", out stage, out stem));

        // An empty stem has no name to key on.
        Assert.False(ShaderPackCooker.ParseStageFile(".ps.hlsl", out stage, out stem));
    }

    /// The corpus's effect blocks, in its includes and its subfolders' (the surface templates
    /// live in one), are stored in the pack, and a stage reading one cooks.
    [Fact]
    public void TheCorpussEffectBlocksAreStoredInThePackAndAStageReadingOneCooks()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            string corpus = MakeCorpusDirectory("effects");
            try
            {
                string surface = Diligent.Core.IO.Path.Join(corpus, "surface");
                Assert.True(CreateDirectory(surface));
                WriteShader(corpus, "fx_wind.hlsli", ShaderEffectCompileTests.WindEffect);
                WriteShader(surface, "fx_fade.hlsli",
                    "effect Fade : DITHER\n{\n    float Amount = 1 (gate);\n}\n");
                WriteShader(corpus, "fxsway.vs.hlsl", """
                    // variants: WIND
                    #include "fx_wind.hlsli"
                    float4 main(uint id : SV_VertexID) : SV_Position {
                    #ifdef WIND
                        return float4(Wind.Strength, Wind.Speed, Wind.Height, 1);
                    #else
                        return float4(0, 0, 0, 1);
                    #endif
                    }
                    """);

                CookedShaderFormat[] formats = [CookedShaderFormat.SpirV];
                CookedShaderPack pack = new CookedShaderPack();
                ShaderCookReport report = new ShaderCookReport();
                ShaderPackCooker.CookEngineShaders(compiler,
                    SpirvOnly(corpus, corpus, formats), pack, report);
                Assert.True(report.Success, string.Join('\n', report.Errors));
                Assert.Equal(2, report.VariantsCooked);
                Assert.True(pack.Find("fxsway", ShaderStage.Vertex, ShaderFlags.Wind,
                    CookedShaderFormat.SpirV).IsOk);

                Assert.Equal(2, pack.Effects.Count);
                ShaderEffect? wind = pack.Effects.Find("Wind");
                Assert.NotNull(wind);
                Assert.Equal(ShaderFlags.Wind, wind.Flag);
                Assert.Equal(0u, wind.GateIndex);
                Assert.Equal(16u, wind.UniformSize);
                Assert.Equal(3, wind.Properties.Count);
                Assert.Equal("Height", wind.Properties[2].Name);
                Assert.Equal(8u, wind.Properties[2].Offset);
                Assert.Same(pack.Effects.Find("Fade"),
                    pack.Effects.ForFlag(ShaderFlags.Dither));
            }
            finally
            {
                _ = RemoveDirectoryRecursive(corpus);
            }
        }
    }

    /// Two effects with one name or one flag, or a malformed one, fail the cook naming the
    /// file and line; the pack keeps the first.
    [Fact]
    public void TwoEffectsWithOneNameOrOneFlagOrAMalformedOneFailTheCook()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            string corpus = MakeCorpusDirectory("effects_dup");
            try
            {
                WriteShader(corpus, "a.hlsli", ShaderEffectCompileTests.WindEffect);
                WriteShader(corpus, "b.hlsli",
                    "effect Gust : WIND\n{\n    float Amount = 1 (gate);\n}\n");
                WriteShader(corpus, "c.hlsli", ShaderEffectCompileTests.BadEffect);

                CookedShaderFormat[] formats = [CookedShaderFormat.SpirV];
                CookedShaderPack pack = new CookedShaderPack();
                ShaderCookReport report = new ShaderCookReport();
                ShaderPackCooker.CookEngineShaders(compiler,
                    SpirvOnly(corpus, corpus, formats), pack, report);
                Assert.False(report.Success);

                bool sharedFlag = false;
                bool badLine = false;
                foreach (string error in report.Errors)
                {
                    sharedFlag = sharedFlag
                        || (error.Contains("b.hlsli:1", StringComparison.Ordinal)
                            && error.Contains("share a variant flag",
                                StringComparison.Ordinal));
                    badLine = badLine
                        || error.Contains("c.hlsli:3: ", StringComparison.Ordinal);
                }

                Assert.True(sharedFlag, string.Join('\n', report.Errors));
                Assert.True(badLine, string.Join('\n', report.Errors));
                Assert.Equal(1, pack.Effects.Count);
            }
            finally
            {
                _ = RemoveDirectoryRecursive(corpus);
            }
        }
    }

    /// What a tool with no shader system reads the effects' tables from (the headless host's
    /// material_set_shader): the library's effects, no compiler needed, each refused one an
    /// error naming its file and line, the first of a name or flag kept.
    [Fact]
    public void TheLibrarysEffectsAreCollectedWithoutACompiler()
    {
        string corpus = MakeCorpusDirectory("effects_collect");
        try
        {
            WriteShader(corpus, "a.hlsli", ShaderEffectCompileTests.WindEffect);
            WriteShader(corpus, "b.hlsli",
                "effect Gust : WIND\n{\n    float Amount = 1 (gate);\n}\n");

            ShaderEffectLibrary library = new ShaderEffectLibrary();
            List<string> errors = [];
            Assert.False(ShaderPackCooker.CollectShaderLibraryEffects(corpus, library,
                errors));
            Assert.Equal(1, library.Count);
            Assert.NotNull(library.Find("Wind"));
            Assert.Single(errors);
            Assert.Contains("b.hlsli:1", errors[0], StringComparison.Ordinal);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(corpus);
        }
    }

    /// A plugin package carries its shaders in its own folder; they cook into the pack beside the
    /// engine's, under their own names, and include the engine's library as well as their own
    /// files.
    [Fact]
    public void APluginsShaderFolderCooksBesideTheEnginesIncludingFromBoth()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            string engine = MakeCorpusDirectory("plugin_engine");
            string plugin = MakeCorpusDirectory("plugin_lamp");
            try
            {
                WriteShader(engine, "shade.hlsli", "float4 Shade(float4 c) { return c * 0.5; }\n");
                WriteShader(engine, "plain.ps.hlsl", "#include \"shade.hlsli\"\n"
                    + "float4 main() : SV_Target0 { return Shade(float4(1,1,1,1)); }\n");
                WriteShader(plugin, "glow.hlsli", "float4 Glow(float4 c) { return c + 0.25; }\n");
                WriteShader(plugin, "lamp.ps.hlsl", "#include \"shade.hlsli\"\n"
                    + "#include \"glow.hlsli\"\n"
                    + "float4 main() : SV_Target0 { return Glow(Shade(float4(1,0,0,1))); }\n");

                CookedShaderFormat[] formats = [CookedShaderFormat.SpirV];
                ShaderCookOptions options = SpirvOnly(engine, engine, formats);
                options.PluginShaderDirectories = [plugin];
                CookedShaderPack pack = new CookedShaderPack();
                ShaderCookReport report = new ShaderCookReport();
                ShaderPackCooker.CookEngineShaders(compiler, options, pack, report);
                Assert.True(report.Success, string.Join('\n', report.Errors));
                Assert.Equal(2, report.FilesCooked);
                Assert.True(pack.Find("plain", ShaderStage.Fragment, ShaderFlags.None,
                    CookedShaderFormat.SpirV).IsOk);
                Assert.True(pack.Find("lamp", ShaderStage.Fragment, ShaderFlags.None,
                    CookedShaderFormat.SpirV).IsOk);

                // Without the plugin's folder its shader is not in the pack.
                options.PluginShaderDirectories = null;
                CookedShaderPack engineOnly = new CookedShaderPack();
                ShaderCookReport engineReport = new ShaderCookReport();
                ShaderPackCooker.CookEngineShaders(compiler, options, engineOnly, engineReport);
                Assert.True(engineReport.Success, string.Join('\n', engineReport.Errors));
                Assert.True(engineOnly.Find("lamp", ShaderStage.Fragment, ShaderFlags.None,
                    CookedShaderFormat.SpirV).IsError);
            }
            finally
            {
                _ = RemoveDirectoryRecursive(engine);
                _ = RemoveDirectoryRecursive(plugin);
            }
        }
    }
}
