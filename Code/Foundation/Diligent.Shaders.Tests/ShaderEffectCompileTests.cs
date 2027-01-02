namespace Diligent.Shaders.Tests;

using global::System;
using global::System.Text;
using Xunit;
using static Diligent.Core.IO.FileSystem;

/// Effect blocks through the compiler: an include's "effect" block is expanded by the
/// engine's include handler on the cook's disk route and the editor's resolver route alike,
/// and one in the source itself is expanded too; a malformed one fails the compile naming its
/// file and line.
public class ShaderEffectCompileTests
{
    public const string WindEffect = """
        // a vertex effect's parameters
        effect Wind : WIND
        {
            float Strength = 0 [0, 2] (gate);
            float Speed = 1 [0, 20];
            float Height = 1 [0.01, 100];
        }
        float WindAmount() { return Wind.Strength * Wind.Speed; }

        """;

    /// An effect whose third line declares a texture, which an effect may not.
    public const string BadEffect = """
        effect Wind : WIND
        {
            Texture Gusts;
            float Strength (gate);
        }

        """;

    /// Reads the effect's members by their declared names, through the effect's buffer.
    private const string ReadsWind = """
        #include "fx_wind.hlsli"
        float4 main() : SV_Target {
            return float4(Wind.Strength, Wind.Speed, Wind.Height, WindAmount());
        }
        """;

    /// Serves the effect headers from memory.
    private sealed class EffectIncludeResolver : IShaderIncludeResolver
    {
        public bool LoadInclude(ReadOnlySpan<char> path, StringBuilder outSource)
        {
            if (path.SequenceEqual("fx_wind.hlsli"))
            {
                outSource.Append(WindEffect);
                return true;
            }

            if (path.SequenceEqual("fx_bad.hlsli"))
            {
                outSource.Append(BadEffect);
                return true;
            }

            return false;
        }
    }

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

    /// A fresh scratch directory for one test, emptied first.
    ///
    /// Under the build tree the suite runs in, where the port's other suites put theirs,
    /// rather than the Beef's system temp path.
    private static string MakeScratch(string name)
    {
        string path = $"scratch_effects_{name}";
        _ = RemoveDirectoryRecursive(path);
        Assert.True(CreateDirectory(path));
        return path;
    }

    private static void WriteScratch(string directory, string fileName, string text)
    {
        string path = Diligent.Core.IO.Path.Join(directory, fileName);
        Assert.True(WriteFile(path, Encoding.UTF8.GetBytes(text)).IsOk, path);
    }

    /// Compiles source as a fragment stage; its success, and its messages in outMessages.
    private static bool CompileFragment(ShaderCompiler compiler, string source,
        CompileOptions options, out string outMessages)
    {
        CompileResult result = compiler.Compile(Encoding.UTF8.GetBytes(source),
            ShaderStage.Fragment, "main", ShaderTarget.SPIRV, options);
        outMessages = result.Messages ?? string.Empty;
        return result.Success;
    }

    [Fact]
    public void AnIncludesEffectCompilesFromDiskBesideItsIncluderOrOnTheSearchPath()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            string root = MakeScratch("disk");
            try
            {
                string sub = Diligent.Core.IO.Path.Join(root, "sub");
                Assert.True(CreateDirectory(sub));
                WriteScratch(root, "fx_wind.hlsli", WindEffect);

                // Only beside its includer (sub/), never on the search path: found relative
                // to the includer first, as DXC's own handler does, and its effect expanded
                // there too.
                WriteScratch(sub, "fx_sibling.hlsli",
                    "effect Fade : DITHER\n{\n    float Amount = 1 (gate);\n}\n");
                WriteScratch(sub, "fx_nested.hlsli",
                    "#include \"fx_sibling.hlsli\"\n"
                    + "float FadeAmount() { return Fade.Amount; }\n");

                CompileOptions options = new CompileOptions();
                options.IncludePaths = [root];
                options.SourceName = "reads_wind.hlsl";

                Assert.True(CompileFragment(compiler, ReadsWind, options,
                    out string messages), messages);
                Assert.True(CompileFragment(compiler,
                    "#include \"sub/fx_nested.hlsli\"\n"
                    + "float4 main() : SV_Target { return FadeAmount(); }\n",
                    options, out messages), messages);

                // An include without an effect block is served as it was read.
                WriteScratch(root, "fx_plain.hlsli", "float Plain() { return 2; }\n");
                Assert.True(CompileFragment(compiler,
                    "#include \"fx_plain.hlsli\"\n"
                    + "float4 main() : SV_Target { return Plain(); }\n",
                    options, out messages), messages);

                // A missing include is still a reported error.
                Assert.False(CompileFragment(compiler,
                    "#include \"fx_absent.hlsli\"\n"
                    + "float4 main() : SV_Target { return 0; }\n",
                    options, out messages));
            }
            finally
            {
                _ = RemoveDirectoryRecursive(root);
            }
        }
    }

    [Fact]
    public void AnIncludesEffectCompilesThroughAResolver()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            CompileOptions options = new CompileOptions();
            options.IncludeResolver = new EffectIncludeResolver();
            Assert.True(CompileFragment(compiler, ReadsWind, options, out string messages),
                messages);

            // The effect's members are not global names: a shader whose own material has a
            // "Speed" and a "Height" (a surface shader declares WIND whatever its properties
            // are called) compiles.
            const string OwnSpeed = """
                cbuffer Material : register(b0, space2) {
                    float Speed;
                    float Height;
                };
                #include "fx_wind.hlsli"
                float4 main() : SV_Target {
                    return float4(Speed, Height, Wind.Speed, Wind.Height);
                }
                """;
            Assert.True(CompileFragment(compiler, OwnSpeed, options, out messages), messages);
        }
    }

    [Fact]
    public void AnEffectBlockInTheSourceItselfIsExpandedToo()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            string top =
                "effect Wind : WIND\n"
                + "{\n"
                + "    float Strength = 0 (gate);\n"
                + "}\n"
                + "float4 main() : SV_Target {\n"

                // Line 6: the mistake.
                + "    return Wind.Strength * Sped;\n"
                + "}\n";
            CompileOptions options = new CompileOptions();
            options.SourceName = "Top.hlsl";
            Assert.False(CompileFragment(compiler, top, options, out string messages));
            Assert.Contains("Top.hlsl:6:", messages, StringComparison.Ordinal);
            Assert.Contains("Sped", messages, StringComparison.Ordinal);
            Assert.DoesNotContain("'Strength'", messages, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AMalformedEffectInAnIncludeFailsTheCompileNamingItsFileAndLine()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            const string ReadsBad = "#include \"fx_bad.hlsli\"\n"
                + "float4 main() : SV_Target { return Wind.Strength; }\n";

            // Disk.
            string root = MakeScratch("bad");
            try
            {
                WriteScratch(root, "fx_bad.hlsli", BadEffect);
                CompileOptions disk = new CompileOptions();
                disk.IncludePaths = [root];
                Assert.False(CompileFragment(compiler, ReadsBad, disk, out string messages));
                Assert.Contains("fx_bad.hlsli:3:", messages, StringComparison.Ordinal);
                Assert.Contains("uniforms only", messages, StringComparison.Ordinal);
            }
            finally
            {
                _ = RemoveDirectoryRecursive(root);
            }

            // A resolver.
            CompileOptions resolved = new CompileOptions();
            resolved.IncludeResolver = new EffectIncludeResolver();
            Assert.False(CompileFragment(compiler, ReadsBad, resolved,
                out string resolvedMessages));
            Assert.Contains("fx_bad.hlsli:3:", resolvedMessages, StringComparison.Ordinal);
            Assert.Contains("uniforms only", resolvedMessages, StringComparison.Ordinal);
        }
    }
}
