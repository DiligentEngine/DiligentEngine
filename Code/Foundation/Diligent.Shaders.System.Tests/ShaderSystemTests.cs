namespace Diligent.Shaders.System.Tests;

using Diligent.RHI;
using Xunit;
using ShaderCompiler = Diligent.Shaders.ShaderCompiler;
using ShaderSystem = Diligent.Shaders.ShaderSystem;
using ShaderStage = Diligent.Shaders.ShaderStage;

/// Compile on demand, the cooked pack path, and the canonicalization both share.
public class ShaderSystemTests : IClassFixture<NullDeviceFixture>
{
    /// A shader whose output depends on a flag, so two variants cannot produce the same
    /// bytecode.
    private const string FlaggedPixelShader = """
        float4 main() : SV_Target0 {
        #ifdef SKINNED
            return float4(1, 0, 0, 1);
        #else
            return float4(0, 0, 1, 1);
        #endif
        }
        """;

    private readonly NullDeviceFixture m_fixture;

    public ShaderSystemTests(NullDeviceFixture fixture) => m_fixture = fixture;

    /// One file can serve both stages as named functions: each registered stage carries its
    /// entry, every module made from it records that entry (so a pipeline need not name it),
    /// and the cooked path takes the entry from the pack.
    [Fact]
    public void AStagesEntryPointIsRegisteredWithItAndRecordedOnItsModules()
    {
        IDevice device = m_fixture.RequireDevice();
        ShaderCompiler compiler = m_fixture.RequireCompiler();

        const string OneFile = """
            struct VSOut { float4 pos : SV_Position; };
            VSOut VSMain(uint id : SV_VertexID) { VSOut o; o.pos = float4(0, 0, 0, 1); return o; }
            float4 PSMain(VSOut input) : SV_Target0 { return float4(1, 0, 0, 1); }
            """;

        using (ShaderSystem shaders = new ShaderSystem(compiler, device))
        {
            shaders.OptimizationLevel = 0;
            shaders.RegisterSource("one", ShaderStage.Vertex, OneFile, "VSMain");
            shaders.RegisterSource("one", ShaderStage.Fragment, OneFile, "PSMain");
            ShaderModuleHandle vs = shaders.GetVariant("one", ShaderStage.Vertex,
                ShaderFlags.None);
            ShaderModuleHandle ps = shaders.GetVariant("one", ShaderStage.Fragment,
                ShaderFlags.None);
            Assert.True(vs.IsValid && ps.IsValid);
            Assert.Equal("VSMain", device.EntryPointOf(vs));
            Assert.Equal("PSMain", device.EntryPointOf(ps));

            // A stage that names none runs its module's own; one that names one runs that.
            Assert.Equal("VSMain",
                new ProgrammableStage(vs, Diligent.RHI.ShaderStage.Vertex)
                    .ResolvedEntryPoint(device));
            Assert.Equal("Other",
                new ProgrammableStage(vs, "Other", Diligent.RHI.ShaderStage.Vertex)
                    .ResolvedEntryPoint(device));

            // A wrong entry name is a compile failure, not a module named something it lacks.
            shaders.RegisterSource("wrong", ShaderStage.Vertex, OneFile, "NoSuchFunction");
            Assert.False(shaders.GetVariant("wrong", ShaderStage.Vertex, ShaderFlags.None)
                .IsValid);
        }

        // Compiler free: the cooked pack supplies the entry the cook compiled the stage for.
        byte[] blob = [1, 2, 3, 4];
        CookedShaderPack pack = new CookedShaderPack();
        pack.Add("cooked", ShaderStage.Fragment, ShaderFlags.None, CookedShaderFormat.SpirV,
            blob);
        pack.AddEntryPoint("cooked", ShaderStage.Fragment, "PSMain");
        using ShaderSystem game = new ShaderSystem(device);
        game.SetCookedPack(pack);
        ShaderModuleHandle module = game.GetVariant("cooked", ShaderStage.Fragment,
            ShaderFlags.None);
        Assert.True(module.IsValid);
        Assert.Equal("PSMain", device.EntryPointOf(module));

        // A pack stage with no entry recorded is refused, not run as "main".
        pack.Add("unnamed", ShaderStage.Fragment, ShaderFlags.None, CookedShaderFormat.SpirV,
            blob);
        Assert.False(game.GetVariant("unnamed", ShaderStage.Fragment, ShaderFlags.None)
            .IsValid);
    }

    /// The requested flags become defines, and a FAILURE IS NOT CACHED: a shader fixed after
    /// a bad compile must resolve on the next request, which is what makes hot reload useful.
    [Fact]
    public void FlagsBecomeDefinesAndFailuresAreNotCached()
    {
        IDevice device = m_fixture.RequireDevice();
        ShaderCompiler compiler = m_fixture.RequireCompiler();

        using ShaderSystem shaders = new ShaderSystem(compiler, device);

        // Nothing here reads the bytecode's quality, and optimization is most of what DXC
        // spends its time on.
        shaders.OptimizationLevel = 0;
        shaders.RegisterSource("flagged", ShaderStage.Fragment, FlaggedPixelShader, "main");

        ShaderModuleHandle plain = shaders.GetVariant("flagged", ShaderStage.Fragment,
            ShaderFlags.None);
        ShaderModuleHandle skinned = shaders.GetVariant("flagged", ShaderStage.Fragment,
            ShaderFlags.Skinned);
        Assert.True(plain.IsValid, "the unflagged variant compiled");
        Assert.True(skinned.IsValid, "and so did the flagged one");
        Assert.NotEqual(plain, skinned);

        // A source that cannot compile yields an invalid handle, and is not compiled again
        // until it changes.
        shaders.RegisterSource("broken", ShaderStage.Fragment, "this is not valid hlsl @#$",
            "main");
        Assert.False(shaders.GetVariant("broken", ShaderStage.Fragment, ShaderFlags.None)
            .IsValid);
        Assert.Equal(1, shaders.FailedVariantCount);
        Assert.False(shaders.GetVariant("broken", ShaderStage.Fragment, ShaderFlags.None)
            .IsValid);
        shaders.InvalidateShader("broken");
        Assert.Equal(0, shaders.FailedVariantCount);
        Assert.False(shaders.GetVariant("broken", ShaderStage.Fragment, ShaderFlags.None)
            .IsValid);

        shaders.RegisterSource("broken", ShaderStage.Fragment,
            "float4 main() : SV_Target0 { return 0; }", "main");
        Assert.True(shaders.GetVariant("broken", ShaderStage.Fragment, ShaderFlags.None)
            .IsValid, "the fixed source compiles: registering forgot the failure");
        Assert.Equal(0, shaders.FailedVariantCount);
    }

    /// A registered source with a declared mask (a cooked shader asset's lattice)
    /// canonicalizes requests onto it, as the corpus does: a flag the stage ignores lands on
    /// the variant it has.
    [Fact]
    public void ARegisteredSourcesDeclaredMaskCanonicalizesRequests()
    {
        IDevice device = m_fixture.RequireDevice();
        ShaderCompiler compiler = m_fixture.RequireCompiler();

        using ShaderSystem shaders = new ShaderSystem(compiler, device);
        shaders.OptimizationLevel = 0;
        shaders.RegisterSource("masked", ShaderStage.Fragment, FlaggedPixelShader, "main",
            ShaderFlags.Skinned);
        ShaderModuleHandle skinned = shaders.GetVariant("masked", ShaderStage.Fragment,
            ShaderFlags.Skinned);
        Assert.True(skinned.IsValid);
        Assert.Equal(skinned, shaders.GetVariant("masked", ShaderStage.Fragment,
            ShaderFlags.Skinned | ShaderFlags.GBuffer));
        Assert.Equal(shaders.GetVariant("masked", ShaderStage.Fragment, ShaderFlags.None),
            shaders.GetVariant("masked", ShaderStage.Fragment, ShaderFlags.GBuffer));

        // Without a mask the raw flags compile: GBUFFER makes a variant of its own.
        shaders.RegisterSource("raw", ShaderStage.Fragment, FlaggedPixelShader, "main");
        Assert.NotEqual(shaders.GetVariant("raw", ShaderStage.Fragment, ShaderFlags.None),
            shaders.GetVariant("raw", ShaderStage.Fragment, ShaderFlags.GBuffer));
    }

    /// The device's format picks the pack bucket. Pure, so it needs no device.
    [Fact]
    public void TheDeviceFormatSelectsThePackBucket()
    {
        Assert.Equal(CookedShaderFormat.SpirV,
            ShaderSystem.SelectCookedFormat(ShaderFormat.SpirV));
        Assert.Equal(CookedShaderFormat.Dxil,
            ShaderSystem.SelectCookedFormat(ShaderFormat.DXIL));
        Assert.Equal(CookedShaderFormat.Wgsl,
            ShaderSystem.SelectCookedFormat(ShaderFormat.WGSL));
    }

    /// The pack path serves prebuilt blobs with NO compiler, and canonicalizes a request
    /// against the declared mask so a flag the stage ignores still lands on a variant.
    [Fact]
    public void ThePackPathServesBlobsWithoutACompiler()
    {
        IDevice device = m_fixture.RequireDevice();

        // A blob the null backend will accept as a module.
        byte[] blob = [1, 2, 3, 4, 5, 6, 7, 8];
        CookedShaderPack pack = new CookedShaderPack();
        pack.Add("lit", ShaderStage.Fragment, ShaderFlags.None, CookedShaderFormat.SpirV,
            blob);
        pack.Add("lit", ShaderStage.Fragment, ShaderFlags.Skinned, CookedShaderFormat.SpirV,
            blob);

        // The stage branches only on SKINNED.
        pack.AddDeclaredMask("lit", ShaderStage.Fragment, ShaderFlags.Skinned);
        pack.AddEntryPoint("lit", ShaderStage.Fragment, "main");

        // Constructed WITHOUT a compiler, which is what a shipped build has.
        using ShaderSystem shaders = new ShaderSystem(device);
        shaders.SetCookedPack(pack);

        ShaderModuleHandle plain = shaders.GetVariant("lit", ShaderStage.Fragment,
            ShaderFlags.None);
        Assert.True(plain.IsValid, "a cooked variant resolves with no compiler at all");

        // GBUFFER is not declared, so it is stripped and this must land on the None variant
        // that was cooked, not miss.
        Assert.Equal(plain, shaders.GetVariant("lit", ShaderStage.Fragment,
            ShaderFlags.GBuffer));

        // SKINNED is declared, so it is a different variant.
        ShaderModuleHandle skinned = shaders.GetVariant("lit", ShaderStage.Fragment,
            ShaderFlags.Skinned);
        Assert.True(skinned.IsValid);
        Assert.NotEqual(plain, skinned);

        // Nothing was cooked for this name, which is a coverage bug and returns an invalid
        // handle.
        Assert.False(shaders.GetVariant("absent", ShaderStage.Fragment, ShaderFlags.None)
            .IsValid);
    }

    /// Distinct variants cache separately, and invalidating drops them and bumps the version
    /// a pipeline cache watches.
    [Fact]
    public void VariantsCacheAndInvalidateTogether()
    {
        IDevice device = m_fixture.RequireDevice();
        ShaderCompiler compiler = m_fixture.RequireCompiler();

        using ShaderSystem shaders = new ShaderSystem(compiler, device);
        shaders.OptimizationLevel = 0;
        shaders.RegisterSource("cached", ShaderStage.Fragment, FlaggedPixelShader, "main");

        Assert.Equal(0ul, shaders.Version("cached"));

        ShaderModuleHandle first = shaders.GetVariant("cached", ShaderStage.Fragment,
            ShaderFlags.None);
        ShaderModuleHandle again = shaders.GetVariant("cached", ShaderStage.Fragment,
            ShaderFlags.None);
        Assert.Equal(first, again);

        ShaderModuleHandle skinned = shaders.GetVariant("cached", ShaderStage.Fragment,
            ShaderFlags.Skinned);
        Assert.NotEqual(first, skinned);

        Assert.Equal(2, shaders.InvalidateShader("cached"));
        Assert.Equal(1ul, shaders.Version("cached"));

        Assert.True(shaders.GetVariant("cached", ShaderStage.Fragment, ShaderFlags.None)
            .IsValid, "the next request recompiles");
    }

    /// An explicitly registered source BEATS the pack. The engine pack covers the engine
    /// corpus, while registered sources carry bespoke and user shaders, and those must keep
    /// resolving in pack mode or a custom material shader dies in a shipped build.
    [Fact]
    public void ARegisteredSourceBeatsThePack()
    {
        IDevice device = m_fixture.RequireDevice();
        ShaderCompiler compiler = m_fixture.RequireCompiler();

        byte[] blob = [1, 2, 3, 4, 5, 6, 7, 8];
        CookedShaderPack pack = new CookedShaderPack();
        pack.Add("overridden", ShaderStage.Fragment, ShaderFlags.None,
            CookedShaderFormat.SpirV, blob);
        pack.AddEntryPoint("overridden", ShaderStage.Fragment, "main");

        using ShaderSystem shaders = new ShaderSystem(compiler, device);
        shaders.OptimizationLevel = 0;
        shaders.SetCookedPack(pack);

        // Before registering, the pack answers.
        Assert.True(shaders.GetVariant("overridden", ShaderStage.Fragment, ShaderFlags.None)
            .IsValid);

        shaders.RegisterSource("overridden", ShaderStage.Fragment,
            "float4 main() : SV_Target0 { return float4(1, 1, 1, 1); }", "main");

        // Registering must not be shadowed by the pack entry of the same name.
        Assert.True(shaders.GetVariant("overridden", ShaderStage.Fragment, ShaderFlags.None)
            .IsValid, "the registered source still resolves in pack mode");
    }

    /// A registered source in a COMPILER FREE build that the pack never cooked is a miss: a
    /// source needs a compiler, and there is none.
    [Fact]
    public void ARegisteredSourceThePackLacksIsAMissWithoutACompiler()
    {
        IDevice device = m_fixture.RequireDevice();

        byte[] blob = [1, 2, 3, 4, 5, 6, 7, 8];
        CookedShaderPack pack = new CookedShaderPack();
        pack.Add("cooked", ShaderStage.Fragment, ShaderFlags.None, CookedShaderFormat.SpirV,
            blob);
        pack.AddEntryPoint("cooked", ShaderStage.Fragment, "main");

        using ShaderSystem shaders = new ShaderSystem(device);
        shaders.SetCookedPack(pack);
        shaders.RegisterSource("uncooked", ShaderStage.Fragment,
            "float4 main() : SV_Target0 { return 0; }", "main");

        Assert.False(shaders.GetVariant("uncooked", ShaderStage.Fragment, ShaderFlags.None)
            .IsValid, "a source needs a compiler, and there is none");
        Assert.True(shaders.GetVariant("cooked", ShaderStage.Fragment, ShaderFlags.None)
            .IsValid, "while the cooked one still resolves");
    }

    /// A shipped build (no compiler) serves a project's registered shader from the pack, as
    /// the corpus is served: the export cooked it there with its entry point and lattice.
    [Fact]
    public void ACompilerFreeBuildServesARegisteredShaderFromThePack()
    {
        IDevice device = m_fixture.RequireDevice();

        byte[] blob = [1, 2, 3, 4];
        CookedShaderPack pack = new CookedShaderPack();
        pack.Add("toon", ShaderStage.Fragment, ShaderFlags.None, CookedShaderFormat.SpirV,
            blob);
        pack.Add("toon", ShaderStage.Fragment, ShaderFlags.GBuffer,
            CookedShaderFormat.SpirV, blob);
        pack.AddDeclaredMask("toon", ShaderStage.Fragment, ShaderFlags.GBuffer);
        pack.AddEntryPoint("toon", ShaderStage.Fragment, "PSMain");

        using ShaderSystem shaders = new ShaderSystem(device);
        shaders.SetCookedPack(pack);
        shaders.RegisterSource("toon", ShaderStage.Fragment, string.Empty, "PSMain",
            ShaderFlags.GBuffer);
        ShaderModuleHandle plain = shaders.GetVariant("toon", ShaderStage.Fragment,
            ShaderFlags.None);
        Assert.True(plain.IsValid);
        Assert.Equal("PSMain", device.EntryPointOf(plain));
        Assert.Equal(plain, shaders.GetVariant("toon", ShaderStage.Fragment,
            ShaderFlags.Skinned));
        Assert.True(shaders.GetVariant("toon", ShaderStage.Fragment, ShaderFlags.GBuffer)
            .IsValid);
        Assert.False(shaders.GetVariant("toon", ShaderStage.Vertex, ShaderFlags.None)
            .IsValid, "a stage the pack never cooked is a miss");
    }

    /// A dist's player can carry a compiler (a dev build exported as a host template does),
    /// but the export stripped the project shader's source: an empty registered source is
    /// served from the pack, never compiled (DXC would report a missing entry point).
    [Fact]
    public void WithACompilerAStrippedRegisteredShaderIsServedFromThePack()
    {
        IDevice device = m_fixture.RequireDevice();
        ShaderCompiler compiler = m_fixture.RequireCompiler();

        byte[] blob = [1, 2, 3, 4];
        CookedShaderPack pack = new CookedShaderPack();
        pack.Add("toon", ShaderStage.Fragment, ShaderFlags.None, CookedShaderFormat.SpirV,
            blob);
        pack.AddEntryPoint("toon", ShaderStage.Fragment, "PSMain");

        using ShaderSystem shaders = new ShaderSystem(compiler, device);
        shaders.SetCookedPack(pack);
        shaders.RegisterSource("toon", ShaderStage.Fragment, string.Empty, "PSMain");
        ShaderModuleHandle module = shaders.GetVariant("toon", ShaderStage.Fragment,
            ShaderFlags.None);
        Assert.True(module.IsValid);
        Assert.Equal("PSMain", device.EntryPointOf(module));
        Assert.Equal(0, shaders.FailedVariantCount);
    }

    /// Removing a source drops it: the next request has nothing to compile.
    [Fact]
    public void RemovingASourceDropsIt()
    {
        IDevice device = m_fixture.RequireDevice();
        ShaderCompiler compiler = m_fixture.RequireCompiler();

        using ShaderSystem shaders = new ShaderSystem(compiler, device);
        shaders.OptimizationLevel = 0;
        shaders.RegisterSource("temporary", ShaderStage.Fragment,
            "float4 main() : SV_Target0 { return 0; }", "main");
        Assert.True(shaders.GetVariant("temporary", ShaderStage.Fragment, ShaderFlags.None)
            .IsValid);

        shaders.RemoveSource("temporary");

        // The cached module is still there until the shader is invalidated, so both are done,
        // which is what PumpReloads does.
        shaders.InvalidateShader("temporary");
        Assert.False(shaders.GetVariant("temporary", ShaderStage.Fragment, ShaderFlags.None)
            .IsValid, "with no source and no provider there is nothing to compile");
    }

    /// PumpReloads with no provider is a no-op rather than a crash: a system built on
    /// registered sources alone is a supported configuration.
    [Fact]
    public void PumpReloadsWithoutAProviderIsHarmless()
    {
        IDevice device = m_fixture.RequireDevice();

        using ShaderSystem shaders = new ShaderSystem(device);
        Assert.Equal(0, shaders.PumpReloads());
        Assert.Null(shaders.SourceProvider);
    }

    /// What a shader's stage declares, asked by the material factory for the effects a
    /// material on it carries: a registered lattice, the pack's, or the source's line.
    [Fact]
    public void AStagesDeclaredVariantsRegisteredPackedOrReadFromItsSource()
    {
        IDevice device = m_fixture.RequireDevice();

        CookedShaderPack pack = new CookedShaderPack();
        pack.AddDeclaredMask("packed", ShaderStage.Vertex,
            ShaderFlags.Instanced | ShaderFlags.Wind);

        // No compiler: the pack answers.
        using ShaderSystem game = new ShaderSystem(device);
        game.SetCookedPack(pack);
        Assert.Equal(ShaderFlags.Instanced | ShaderFlags.Wind,
            game.DeclaredVariants("packed", ShaderStage.Vertex));
        Assert.Equal(ShaderFlags.None,
            game.DeclaredVariants("packed", ShaderStage.Fragment));
        Assert.Equal(ShaderFlags.None,
            game.DeclaredVariants("unknown", ShaderStage.Vertex));
        game.SetCookedPack(null);

        using ShaderSystem editor = new ShaderSystem(device);
        editor.RegisterSource("lattice", ShaderStage.Vertex,
            "float4 main() : SV_Position { return 0; }\n", "main",
            ShaderFlags.Skinned | ShaderFlags.Wind);
        Assert.Equal(ShaderFlags.Skinned | ShaderFlags.Wind,
            editor.DeclaredVariants("lattice", ShaderStage.Vertex));

        // Registered without a lattice: its own line says what its code reads.
        editor.RegisterSource("raw", ShaderStage.Vertex,
            "// variants(vertex): WIND\n// variants(fragment): DITHER\n"
            + "float4 main() : SV_Position { return 0; }\n", "main");
        Assert.Equal(ShaderFlags.Wind,
            editor.DeclaredVariants("raw", ShaderStage.Vertex));
    }
}
