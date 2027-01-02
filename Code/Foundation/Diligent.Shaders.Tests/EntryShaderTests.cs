namespace Diligent.Shaders.Tests;

using global::System;
using Diligent.VFS;
using Xunit;

/// Shaders that name their entry points (the RHI samples'): a shader the RHI binds directly
/// names its entry points and model in its own comments, and a cook reads them, so a device
/// with no compiler gets the same modules the sample compiles as it runs.
public class EntryShaderTests
{
    /// The "// entry:" and "// model:" lines name what is cooked.
    [Fact]
    public void TheEntryAndModelLinesNameWhatIsCooked()
    {
        ShaderEntryDirectives directives = new ShaderEntryDirectives();
        Assert.True(ShaderPackCooker.ParseEntryDirectives(
            "// A shader.\n// entry: vertex VSMain\n  // entry: fragment   PSMain  \n"
            + "// model: 6_5\nfloat4 PSMain() : SV_TARGET { return 1; }\n// entry: raygen",
            directives, out string error));
        Assert.Equal(3, directives.Entries.Count);
        Assert.Equal(ShaderStage.Vertex, directives.Entries[0].Stage);
        Assert.Equal("VSMain", directives.Entries[0].Entry);
        Assert.Equal(ShaderStage.Fragment, directives.Entries[1].Stage);
        Assert.Equal("PSMain", directives.Entries[1].Entry);
        Assert.Equal(ShaderStage.RayGen, directives.Entries[2].Stage);

        // A ray tracing library's entry has no name.
        Assert.Empty(directives.Entries[2].Entry);
        Assert.Equal("6_5", directives.ShaderModel);

        ShaderEntryDirectives none = new ShaderEntryDirectives();
        Assert.True(ShaderPackCooker.ParseEntryDirectives(
            "float4 main() : SV_TARGET { return 1; }", none, out error));
        Assert.Empty(none.Entries);
        Assert.Equal("6_0", none.ShaderModel);

        ShaderEntryDirectives bad = new ShaderEntryDirectives();
        Assert.False(ShaderPackCooker.ParseEntryDirectives("// entry: geometry GSMain", bad,
            out error));
        Assert.Contains("geometry", error, StringComparison.Ordinal);

        Assert.Equal("Sample001_Triangle/Shader.hlsl:VSMain",
            ShaderPackCooker.EntryShaderName("Sample001_Triangle/Shader.hlsl", "VSMain"));
    }

    /// One definition of how such a shader compiles: SPIR-V takes the standard shifts over
    /// four sets, at vulkan1.1 only for native WebGPU; DXIL takes none.
    [Fact]
    public void DirectOptionsFollowTheTarget()
    {
        CompileOptions spirv = CompileOptions.Direct(ShaderTarget.SPIRV, "6_5");
        Assert.Equal("6_5", spirv.ShaderModel);
        Assert.Equal(3, spirv.OptimizationLevel);
        Assert.Equal(4u, spirv.BindingShiftSets);
        Assert.Equal(BindingShifts.Standard.TextureShift, spirv.BindingShifts.TextureShift);
        Assert.Equal(BindingShifts.Standard.SamplerShift, spirv.BindingShifts.SamplerShift);
        Assert.Equal(BindingShifts.Standard.UavShift, spirv.BindingShifts.UavShift);
        Assert.Equal("vulkan1.3", spirv.SpirvTargetEnvironment);

        CompileOptions webGpu = CompileOptions.Direct(ShaderTarget.SPIRV, "6_0", true);
        Assert.Equal("vulkan1.1", webGpu.SpirvTargetEnvironment);

        CompileOptions dxil = CompileOptions.Direct(ShaderTarget.DXIL, "6_0", true);
        Assert.Equal(1u, dxil.BindingShiftSets);
        Assert.Equal(0u, dxil.BindingShifts.TextureShift);

        // WebGPU's environment is SPIR-V's alone.
        Assert.Equal("vulkan1.3", dxil.SpirvTargetEnvironment);
    }

    /// Every RHI sample's shader cooks, so the pack a device without a compiler carries has
    /// each entry its sample loads.
    [Fact]
    public void EveryRhiSampleShaderCooksToSpirvUnderItsFileAndEntry()
    {
        using ShaderCompiler compiler = new ShaderCompiler();
        if (!compiler.Initialize().IsOk)
        {
            Assert.Skip("no DXC runtime");
        }

        string dataRoot = DataRoot.FindDataRoot();
        Assert.NotEmpty(dataRoot);
        string folder = DataRoot.DataPath(dataRoot, "Samples/RHI");

        ShaderEntryCookOptions options = new ShaderEntryCookOptions();
        options.ShaderDirectory = folder;
        options.Formats = [CookedShaderFormat.SpirV];
        CookedShaderPack pack = new CookedShaderPack();
        ShaderCookReport report = new ShaderCookReport();
        ShaderPackCooker.CookEntryShaders(compiler, options, pack, report);
        Assert.True(report.Success, string.Join('\n', report.Errors));

        // The 35 files of the 30 samples, and the 64 compiles they make.
        Assert.Equal(35, report.FilesCooked);
        Assert.Equal(64, report.VariantsCooked);
        Assert.Equal(pack.Count, report.VariantsCooked);
        Assert.True(pack.Find("Sample001_Triangle/Shader.hlsl:VSMain", ShaderStage.Vertex,
            ShaderFlags.None, CookedShaderFormat.SpirV).IsOk);
        Assert.True(pack.Find("Sample001_Triangle/Shader.hlsl:PSMain", ShaderStage.Fragment,
            ShaderFlags.None, CookedShaderFormat.SpirV).IsOk);
        Assert.True(pack.Find("Sample004_Compute/Compute.hlsl:CSMain", ShaderStage.Compute,
            ShaderFlags.None, CookedShaderFormat.SpirV).IsOk);

        // A ray tracing library's entry has no name.
        Assert.True(pack.Find("Sample021_RayTracing/RtShader.hlsl:", ShaderStage.RayGen,
            ShaderFlags.None, CookedShaderFormat.SpirV).IsOk);
        Assert.Equal("MSMain",
            pack.EntryPoint("Sample020_MeshShaders/MeshShader.hlsl:MSMain", ShaderStage.Mesh));
    }
}
