using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using Path = Diligent.Core.IO.Path;

namespace Diligent.Shaders.Tests;

/// The WGSL cook driving the real naga and tint binaries.
///
/// These shell out for real. A host without the vendored binaries skips, but the point of
/// vendoring them is that a development machine has them, and the browser conformance gate is
/// only worth anything if it actually runs.
///
/// The Beef named the linux-x86_64 binaries outright, so this suite skipped its WGSL half on
/// Windows even though Bin/Naga and Bin/Tint carry a win-x64 build. The platform's folder is
/// chosen here instead, which is how the gate comes to run on this machine.
public class WgslCookTests
{
    /// A self contained pixel shader: a texture, a sampler and a constant buffer, sampling
    /// through SampleLevel so it carries no implicit derivative and is browser conformant.
    private const string CleanPixelShader = """
        Texture2D Tex : register(t0, space0);
        SamplerState Samp : register(s0, space0);
        cbuffer C : register(b0, space0) { float4 Tint; };
        float4 main(float2 uv : TEXCOORD0) : SV_Target0 {
            return Tex.SampleLevel(Samp, uv, 0) * Tint;
        }
        """;

    /// The same, but sampling with implicit derivatives inside a per pixel branch. Legal
    /// HLSL, and a WGSL uniformity error that naga only warns about while tint rejects it.
    /// This is exactly the shader class the second gate exists to catch.
    private const string NonUniformPixelShader = """
        Texture2D Tex : register(t0, space0);
        SamplerState Samp : register(s0, space0);
        float4 main(float2 uv : TEXCOORD0) : SV_Target0 {
            float4 c = float4(0,0,0,1);
            if (uv.x > 0.5) { c = Tex.Sample(Samp, uv); }
            return c;
        }
        """;

    /// One file, both stages, each its own entry point: what a one file custom shader is.
    private const string TwoEntryShader = """
        cbuffer C : register(b0, space0) { float4 Tint; };
        struct VSOut { float4 pos : SV_Position; float2 uv : TEXCOORD0; };
        VSOut VSMain(uint id : SV_VertexID) {
            VSOut o;
            o.uv = float2((id << 1) & 2, id & 2);
            o.pos = float4(o.uv * 2.0 - 1.0, 0.0, 1.0);
            return o;
        }
        float4 PSMain(VSOut input) : SV_Target0 {
            return float4(input.uv, 0.0, 1.0) * Tint;
        }
        """;

    /// The vendored tool for this platform. naga has no macOS build, so a Mac has no WGSL
    /// half and says so through ToolsPresent.
    private static string ToolFolder => OperatingSystem.IsWindows()
        ? "win-x64"
        : (OperatingSystem.IsMacOS() ? "mac-arm64" : "linux-x86_64");

    private static string Executable(string tool) =>
        OperatingSystem.IsWindows() ? tool + ".exe" : tool;

    private static string NagaPath() =>
        RepositoryPath("Bin", $"Naga/bin/{ToolFolder}/{Executable("naga")}");

    private static string TintPath() =>
        RepositoryPath("Bin", $"Tint/bin/{ToolFolder}/{Executable("tint")}");

    private static bool ToolsPresent() =>
        FileExists(NagaPath()) && FileExists(TintPath());

    /// A file of this repository, folder/relative: found by walking up from the test
    /// executable, whose build folder moves per configuration. Empty when it is not there.
    private static string RepositoryPath(string folder, string relative)
    {
        string directory = ExecutableDirectory;
        while (directory.Length != 0)
        {
            string candidate = Path.Join(Path.Join(directory, folder), relative);
            if (FileExists(candidate))
            {
                return candidate;
            }

            string parent = new string(Path.Parent(directory));
            if (string.Equals(parent, directory, StringComparison.Ordinal))
            {
                break;
            }

            directory = parent;
        }

        return string.Empty;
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

    /// Under the build tree the suite runs in, where the port's other suites put their
    /// scratch data, rather than the Beef's system temp path.
    private static string ScratchDirectory(string name = "wgslcook_tests")
    {
        string path = $"scratch_{name}";
        Assert.True(CreateDirectory(path) || DirectoryExists(path));
        return path;
    }

    private static WgslTranslator MakeTranslator(ShaderCompiler compiler, string scratch)
    {
        WgslTranslator translator = new WgslTranslator(compiler, scratch);
        translator.SetNagaPath(NagaPath());
        translator.SetTintPath(TintPath());
        return translator;
    }

    /// The names of a SPIR-V module's OpEntryPoint instructions (opcode 15: the execution
    /// model, the id, then the name as a nul terminated literal string).
    private static void SpirvEntryPointNames(ReadOnlySpan<byte> code, List<string> outNames)
    {
        ReadOnlySpan<uint> words = MemoryMarshal.Cast<byte, uint>(code);
        int count = words.Length;
        int i = 5;
        while (i < count)
        {
            int wordCount = (int)(words[i] >> 16);
            uint opcode = words[i] & 0xFFFF;
            if (wordCount == 0)
            {
                break;
            }

            if ((opcode == 15) && (wordCount > 3))
            {
                ReadOnlySpan<byte> literal =
                    MemoryMarshal.AsBytes(words[(i + 3)..(i + wordCount)]);
                int end = literal.IndexOf((byte)0);
                outNames.Add(Encoding.UTF8.GetString(end < 0 ? literal : literal[..end]));
            }

            i += wordCount;
        }
    }

    /// A custom shader is one file whose stages are named functions, not a "main" per file.
    /// The name survives every target: SPIR-V carries it as the entry point, DXIL compiles
    /// from it, and the WGSL cook keeps it (naga takes SPIR-V's entry name), so a pipeline can
    /// ask each backend for the name the source declares.
    [Fact]
    public void OneFilesEntryPointsKeepTheirNamesInEveryTarget()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            byte[] source = Encoding.UTF8.GetBytes(TwoEntryShader);
            (ShaderStage Stage, string Entry)[] stages =
                [(ShaderStage.Vertex, "VSMain"), (ShaderStage.Fragment, "PSMain")];

            foreach ((ShaderStage stage, string entry) in stages)
            {
                CompileResult spirv = compiler.Compile(source, stage, entry,
                    ShaderTarget.SPIRV, new CompileOptions());
                Assert.True(spirv.Success, $"SPIR-V {entry}");
                List<string> names = [];
                SpirvEntryPointNames(spirv.Bytecode!, names);
                Assert.Single(names);
                Assert.Equal(entry, names[0]);

                CompileResult dxil = compiler.Compile(source, stage, entry,
                    ShaderTarget.DXIL, new CompileOptions());
                Assert.True(dxil.Success, $"DXIL {entry}");
            }

            if (!ToolsPresent())
            {
                Assert.Skip("no naga or tint for the WGSL half");
            }

            string scratch = ScratchDirectory();
            WgslTranslator translator = MakeTranslator(compiler, scratch);
            foreach ((ShaderStage stage, string entry) in stages)
            {
                WgslCookResult result = new WgslCookResult();
                translator.Translate(TwoEntryShader, stage, entry, ShaderFlags.None, null,
                    result);
                Assert.True(result.Success,
                    $"naga translated {entry} and tint accepted it: {result.Error}");
                Assert.Contains($"fn {entry}(", result.Wgsl, StringComparison.Ordinal);
                Assert.DoesNotContain("fn main(", result.Wgsl, StringComparison.Ordinal);
            }
        }
    }

    /// A one file shader includes the engine's forward vertex library beside its own pixel
    /// function, naming the library's vertex function for itself (FORWARD_VS_ENTRY): the
    /// compiled module's entry is that name, not "main".
    [Fact]
    public void TheForwardVertexLibraryTakesTheIncludersEntryName()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            string library = RepositoryPath("Data/Engine/Shaders", "forward_vs.hlsli");
            Assert.NotEmpty(library);
            string shaderDirectory = new string(Path.Parent(library));

            const string Source = """
                #define FORWARD_VS_ENTRY VSMain
                #include "forward_vs.hlsli"
                """;
            CompileOptions options = new CompileOptions();
            options.IncludePaths = [shaderDirectory];
            options.BindingShifts = BindingShifts.Standard;
            options.BindingShiftSets = 4;
            CompileResult spirv = compiler.Compile(Encoding.UTF8.GetBytes(Source),
                ShaderStage.Vertex, "VSMain", ShaderTarget.SPIRV, options);
            Assert.True(spirv.Success, $"the library compiles as VSMain: {spirv.Messages}");

            List<string> names = [];
            SpirvEntryPointNames(spirv.Bytecode!, names);
            Assert.Single(names);
            Assert.Equal("VSMain", names[0]);
        }
    }

    /// A project's shader cooks into a dist pack the way the corpus does: each stage under its
    /// own entry point and lattice, every variant, for every requested format. The toon
    /// sample's shader (a properties block, VSMain from the engine's vertex library, PSMain)
    /// is the real case; WGSL passing naga and tint is the web build's proof.
    [Fact]
    public void AOneFileProjectShaderCooksBothStagesIntoThePack()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            string library = RepositoryPath("Data/Engine/Shaders", "forward_vs.hlsli");
            string toonPath = RepositoryPath("Data/Samples/Shaders/toon", "toon.hlsl");
            Assert.NotEmpty(library);
            Assert.NotEmpty(toonPath);
            string shaderDirectory = new string(Path.Parent(library));

            List<byte> bytes = [];
            Assert.True(ReadFile(toonPath, bytes).IsOk);
            string text = Encoding.UTF8.GetString(bytes.ToArray());

            StringBuilder expanded = new StringBuilder();
            ShaderPropertiesBlock block = new ShaderPropertiesBlock();
            ShaderProperties.Expand(text, "toon.hlsl", expanded, block);
            Assert.True(block.IsOk);

            string scratch = ScratchDirectory();
            WgslTranslator translator = MakeTranslator(compiler, scratch);
            List<CookedShaderFormat> formats = [CookedShaderFormat.SpirV];
            if (ToolsPresent())
            {
                formats.Add(CookedShaderFormat.Wgsl);
            }

            ShaderCookOptions options = new ShaderCookOptions();
            options.ShaderDirectory = shaderDirectory;
            options.ScratchDirectory = scratch;
            options.Formats = [.. formats];

            CookedShaderPack pack = new CookedShaderPack();
            ShaderCookReport report = new ShaderCookReport();
            ShaderFlags vertexMask =
                ShaderVariants.ParseStageVariantDirective(text, ShaderStage.Vertex).Mask;
            ShaderFlags fragmentMask =
                ShaderVariants.ParseStageVariantDirective(text, ShaderStage.Fragment).Mask;
            string source = expanded.ToString();
            bool vertexOk = ShaderPackCooker.CookShaderStage(compiler, translator, "toon",
                ShaderStage.Vertex, source, "VSMain", vertexMask, "toon.hlsl", options,
                [shaderDirectory], pack, report);
            bool fragmentOk = ShaderPackCooker.CookShaderStage(compiler, translator, "toon",
                ShaderStage.Fragment, source, "PSMain", fragmentMask, "toon.hlsl", options,
                [shaderDirectory], pack, report);
            Assert.True(vertexOk && fragmentOk, string.Join('\n', report.Errors));

            Assert.Equal("VSMain", pack.EntryPoint("toon", ShaderStage.Vertex));
            Assert.Equal("PSMain", pack.EntryPoint("toon", ShaderStage.Fragment));
            Assert.Equal(fragmentMask, pack.DeclaredMask("toon", ShaderStage.Fragment));

            // Every variant of every stage, in every format: 4 vertex and 8 fragment per
            // format.
            Assert.Equal(12 * formats.Count, report.VariantsCooked);
            foreach (CookedShaderFormat format in formats)
            {
                Assert.True(pack.Find("toon", ShaderStage.Vertex,
                    ShaderFlags.Skinned | ShaderFlags.Instanced, format).IsOk);
                Assert.True(pack.Find("toon", ShaderStage.Fragment,
                    ShaderFlags.GBuffer | ShaderFlags.AlphaTest | ShaderFlags.Dither,
                    format).IsOk);
            }
        }
    }

    /// HLSL becomes WGSL, and the binding shifts SURVIVE the translation.
    ///
    /// The shifts are the load bearing part: a texture at t0 must land on binding 100 and a
    /// sampler at s0 on 300, because that is where the WebGPU backend's bind group layout puts
    /// them. WGSL that lost the shifts compiles and then binds nothing.
    [Fact]
    public void HlslTranslatesToWgslWithTheShiftsIntact()
    {
        if (!ToolsPresent())
        {
            Assert.Skip("no naga or tint");
        }

        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            WgslTranslator translator = MakeTranslator(compiler, ScratchDirectory());

            WgslCookResult result = new WgslCookResult();
            translator.Translate(CleanPixelShader, ShaderStage.Fragment, "main",
                ShaderFlags.None, null, result);

            Assert.True(result.Success, result.Error);
            Assert.Equal(WgslCookStage.Ok, result.FailedStage);
            Assert.NotEmpty(result.Wgsl);
            Assert.Contains("fn main", result.Wgsl, StringComparison.Ordinal);

            // t0 with the SRV shift is binding 100; s0 with the sampler shift is 300.
            Assert.Contains("@binding(100)", result.Wgsl, StringComparison.Ordinal);
            Assert.Contains("@binding(300)", result.Wgsl, StringComparison.Ordinal);

            // b0 takes the constant buffer shift, which is zero, so it stays at 0.
            Assert.Contains("@binding(0)", result.Wgsl, StringComparison.Ordinal);
        }
    }

    /// A float literal of more than nine whole digits is written with an exponent; nine digits
    /// or fewer, a fraction, an exponent, an integer and a name are left alone.
    [Fact]
    public void AFloatLiteralOfMoreThanNineWholeDigitsIsWrittenWithAnExponent()
    {
        static void Check(string wgsl, string expected)
        {
            StringBuilder shortened = new StringBuilder();
            WgslTranslator.ShortenLongFloatLiterals(wgsl, shortened);
            Assert.Equal(expected, shortened.ToString());
        }

        Check("vec3<f32>(1000000000000000000000000000000f, -1000000000000000000000000000000f)",
            "vec3<f32>(1e30f, -1e30f)");
        Check("x = 123450000000f;", "x = 1.2345e11f;");
        Check("x = 3402823500000000000000000000000000000000f;", "x = 3.4028235e39f;");

        const string Kept =
            "a = 100000000f + 1.5f + 1e30f + 10000000000000u + 1000000000000i + _e1000000000000f;";
        Check(Kept, Kept);
    }

    /// A large constant, as the cluster build and the forward pass write a bound, cooks to
    /// WGSL with no float literal longer than nine digits: Safari refused naga's 31 digits for
    /// 1e30.
    [Fact]
    public void ALargeConstantCooksToWgslWithNoLongFloatLiteral()
    {
        if (!ToolsPresent())
        {
            Assert.Skip("no naga or tint");
        }

        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            WgslTranslator translator = MakeTranslator(compiler, ScratchDirectory());

            const string LargeConstantPs = """
                cbuffer C : register(b0, space0) { float4 Value; };
                float4 main() : SV_Target0 {
                    float3 low = min(float3(1e30, 1e30, 1e30), Value.xyz);
                    return float4(low, Value.w < 1e30 ? 1.0 : 0.0);
                }
                """;
            WgslCookResult result = new WgslCookResult();
            translator.Translate(LargeConstantPs, ShaderStage.Fragment, "main",
                ShaderFlags.None, null, result);
            Assert.True(result.Success, result.Error);
            Assert.DoesNotContain("0000000000f", result.Wgsl, StringComparison.Ordinal);
            Assert.Contains("1e30f", result.Wgsl, StringComparison.Ordinal);
        }
    }

    /// tint rejects a uniformity violation that naga lets through, which is the whole reason
    /// there are two tools rather than one.
    [Fact]
    public void TintRejectsAUniformityViolation()
    {
        if (!ToolsPresent())
        {
            Assert.Skip("no naga or tint");
        }

        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            WgslTranslator translator = MakeTranslator(compiler, ScratchDirectory());

            WgslCookResult validated = new WgslCookResult();
            translator.Translate(NonUniformPixelShader, ShaderStage.Fragment, "main",
                ShaderFlags.None, null, validated);
            Assert.False(validated.Success, "the non-uniform shader was rejected");
            Assert.Equal(WgslCookStage.Validate, validated.FailedStage);
            Assert.NotEmpty(validated.Error);

            // naga alone lets it through: without the second gate this would have shipped.
            WgslCookResult unvalidated = new WgslCookResult();
            translator.SetValidateWithTint(false);
            translator.Translate(NonUniformPixelShader, ShaderStage.Fragment, "main",
                ShaderFlags.None, null, unvalidated);
            Assert.True(unvalidated.Success, "naga alone translates it happily");
        }
    }

    /// Validation requested with no tint is a FAILURE, not a silent skip: unvalidated WGSL is
    /// exactly what a browser rejects at runtime.
    [Fact]
    public void AMissingTintFailsUnlessValidationIsWaived()
    {
        if (!ToolsPresent())
        {
            Assert.Skip("no naga or tint");
        }

        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            WgslTranslator translator =
                new WgslTranslator(compiler, ScratchDirectory());
            translator.SetNagaPath(NagaPath());

            // Deliberately no tint path.
            WgslCookResult result = new WgslCookResult();
            translator.Translate(CleanPixelShader, ShaderStage.Fragment, "main",
                ShaderFlags.None, null, result);
            Assert.False(result.Success, "no tint means no validated WGSL");
            Assert.Equal(WgslCookStage.Validate, result.FailedStage);

            // Waiving it is an explicit choice the caller owns.
            translator.SetValidateWithTint(false);
            WgslCookResult waived = new WgslCookResult();
            translator.Translate(CleanPixelShader, ShaderStage.Fragment, "main",
                ShaderFlags.None, null, waived);
            Assert.True(waived.Success, "and waiving validation cooks it anyway");
        }
    }

    /// A missing naga is REPORTED rather than crashed on, and reported at the translate stage
    /// so the message says which tool.
    [Fact]
    public void AMissingNagaIsReported()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            string scratch = ScratchDirectory();

            // No naga configured at all.
            WgslTranslator unconfigured = new WgslTranslator(compiler, scratch);
            WgslCookResult result = new WgslCookResult();
            unconfigured.Translate(CleanPixelShader, ShaderStage.Fragment, "main",
                ShaderFlags.None, null, result);
            Assert.False(result.Success);
            Assert.Equal(WgslCookStage.Translate, result.FailedStage);
            Assert.NotEmpty(result.Error);

            // A naga path that does not exist: the process cannot start, which is a different
            // failure from a naga that ran and refused.
            WgslTranslator missing = new WgslTranslator(compiler, scratch);
            missing.SetNagaPath(NagaPath() + "_does_not_exist");
            WgslCookResult notRun = new WgslCookResult();
            missing.Translate(CleanPixelShader, ShaderStage.Fragment, "main",
                ShaderFlags.None, null, notRun);
            Assert.False(notRun.Success);
            Assert.Equal(WgslCookStage.Translate, notRun.FailedStage);
            Assert.Contains("naga", notRun.Error, StringComparison.Ordinal);
        }
    }

    /// A shader DXC cannot compile fails at the compile stage, before naga is ever reached.
    [Fact]
    public void ABadShaderFailsBeforeTranslation()
    {
        if (!ToolsPresent())
        {
            Assert.Skip("no naga or tint");
        }

        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            WgslTranslator translator = MakeTranslator(compiler, ScratchDirectory());

            WgslCookResult result = new WgslCookResult();
            translator.Translate("this is not valid hlsl @#$", ShaderStage.Fragment, "main",
                ShaderFlags.None, null, result);

            Assert.False(result.Success);
            Assert.Equal(WgslCookStage.Compile, result.FailedStage);
            Assert.NotEmpty(result.Error);
        }
    }

    /// The translation leaves no intermediates behind: a cook that runs over a whole corpus
    /// would otherwise fill the scratch directory with one pair of files per variant.
    [Fact]
    public void IntermediatesAreCleanedUp()
    {
        if (!ToolsPresent())
        {
            Assert.Skip("no naga or tint");
        }

        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            // Its own directory, so the count is only this test's doing.
            string scratch = "scratch_wgslcook_cleanup";
            _ = RemoveDirectoryRecursive(scratch);
            Assert.True(CreateDirectory(scratch));
            try
            {
                WgslTranslator translator = MakeTranslator(compiler, scratch);

                WgslCookResult result = new WgslCookResult();
                translator.Translate(CleanPixelShader, ShaderStage.Fragment, "main",
                    ShaderFlags.None, null, result);
                Assert.True(result.Success, result.Error);

                int leftOver = 0;
                ListDirectory(scratch, (name, isDirectory) =>
                {
                    if (!isDirectory && name.StartsWith("wgslcook_", StringComparison.Ordinal))
                    {
                        leftOver++;
                    }
                });
                Assert.Equal(0, leftOver);
            }
            finally
            {
                _ = RemoveDirectoryRecursive(scratch);
            }
        }
    }
}
