using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Engine.Project;
using Diligent.Shaders;
using Diligent.Shaders.Pipeline;
using Diligent.Shaders.Resource;
using Diligent.VFS;
using Diligent.VFS.Pak;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// What a dist carries of its shaders: the engine's corpus and the project's own, cooked to
/// bytecode in the dist's pack, with their HLSL left out of the pak; and the web path, whose pack
/// is WGSL alone.
///
/// EACH OF THESE COOKS THE WHOLE SHADER CORPUS through DXC, so they are the slowest cases in the
/// row and they share the compiler, which is why the export collection is serial.
[Collection("EditorProjectExport")]
public sealed class ExportDriverShaderTests
{
    [Fact]
    public void AWebPresetStagesThePublishedSiteAndAWgslShaderPack()
    {
        // The whole web path: a Web preset, its player published, the BC and ASTC variant cooks,
        // the two paks, and a WGSL only shader pack under Data.
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_web");
        string dataRoot = ExportProjectFixture.DataRootPath();

        ExportPreset preset = new ExportPreset
        {
            Name = "Web Build",
            Platform = "Web",
            OutputSubdir = "web",
        };
        // The WGSL cook runs naga and tint, and the cooker looks for them BESIDE THE RUNNING
        // BINARY (ShaderPackCooker.ConfigureTools): the build copies the vendored ones beside every
        // executable that cooks, this suite among them. naga has no macOS build.
        if (OperatingSystem.IsMacOS())
        {
            return;
        }

        string suffix = OperatingSystem.IsWindows() ? ".exe" : string.Empty;
        Assert.True(FileSystem.FileExists(IoPath.Join(FileSystem.ExecutableDirectory,
            "naga" + suffix)), "the build put naga beside the binary");
        Assert.True(FileSystem.FileExists(IoPath.Join(FileSystem.ExecutableDirectory,
            "tint" + suffix)), "the build put tint beside the binary");

        ExportResult result = new ExportResult();
        Core.Result exported = ExportDriver.ExportOne(fx.Project, preset, fx.Builders, fx.OutRoot, dataRoot, false, result, publisher: fx.Publisher);
        Assert.True(exported.IsOk, $"the web export: {exported.Error}");

        NativeFileSystem dist = new NativeFileSystem(result.OutputDirectory);
        Assert.True(dist.Exists("index.html"), "the published site");
        Assert.True(dist.Exists("Content-bc.pak"));
        Assert.True(dist.Exists("Content-astc.pak"));
        Assert.False(dist.Exists("Content.pak"), "the two web paks, no desktop one");
        Assert.True(dist.Exists(ProjectLayout.DistManifestFile));
        Assert.True(dist.Exists("Data/.dataroot"));
        Assert.True(dist.Exists("Data/Engine/Shaders/shaders.dpak"));
        CookedShaderPack pack = ReadPack(result.OutputDirectory);
        Assert.True(pack.Find("tonemap", ShaderStage.Fragment, ShaderFlags.None,
            CookedShaderFormat.Wgsl).IsOk, "WGSL for the browser");
        Assert.True(pack.Find("tonemap", ShaderStage.Fragment, ShaderFlags.None,
            CookedShaderFormat.SpirV).IsError, "and nothing the browser cannot use");
    }

    /// A distortion surface ships to the browser: its forward program, the offset template, cooks
    /// to WGSL, whose rules on where a texture is sampled are the strictest.
    [Fact]
    public void ADistortionSurfaceCooksToWgslForTheWeb()
    {
        if (OperatingSystem.IsMacOS())
        {
            return;
        }

        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_distortion");
        string dataRoot = ExportProjectFixture.DataRootPath();
        ShadersPipeline.RegisterAll();
        ShaderResources.RegisterAll();
        {
            NativeFileSystem sources = new NativeFileSystem(fx.Project.SourcesRoot());
            const string Text = """
                // surface: distortion
                properties
                {
                    float   DistortionStrength = 0.2;
                    Texture Noise;
                    Sampler MainSampler;
                }
                void Surface(SurfaceInput input, inout SurfaceOutput surface) {
                    surface.distortion = Noise.Sample(MainSampler, input.uv + Time() * 0.2).rg * 2.0 - 1.0;
                }
                """;
            Assert.True(sources.Save("shimmer.hlsl", Encoding.UTF8.GetBytes(Text)).IsOk);
            ShaderAsset asset = new ShaderAsset();
            ShaderImporter.Import("shimmer", "shimmer.hlsl", asset);
            Instance? instance = fx.Project.SourceDb.RootGroup.CreateInstance("shimmer",
                typeof(ShaderAsset).FullName!);
            Assert.NotNull(instance);
            Assert.True(instance.WriteObject(asset).IsOk);
        }

        _ = fx.Builders.Register(new ShaderAssetBuilder(dataRoot));

        ExportPreset preset = new ExportPreset
        {
            Name = "Web Build",
            Platform = "Web",
            OutputSubdir = "web",
        };
        ExportResult result = new ExportResult();
        Assert.True(ExportDriver.ExportOne(fx.Project, preset, fx.Builders, fx.OutRoot, dataRoot,
            false, result, publisher: fx.Publisher).IsOk, result.Refusal);
        Assert.Equal(0, result.Content.CookFailed);

        CookedShaderPack pack = ReadPack(result.OutputDirectory);
        Assert.True(pack.Find("shimmer", ShaderStage.Fragment, ShaderFlags.NoMotion,
            CookedShaderFormat.Wgsl).IsOk, "the offset program, in WGSL");
        Assert.True(pack.Find("shimmer", ShaderStage.Fragment, ShaderFlags.GBuffer,
            CookedShaderFormat.Wgsl).IsError, "no G-buffer variant: it never draws there");
    }

    /// A surface shader is three programs: the dist's pack holds the depth and pick programs'
    /// variants beside the forward one's, and the dist's product keeps none of their HLSL.
    [Fact]
    public void ASurfaceShaderShipsItsDepthAndPickProgramsInTheDistPack()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_surface");
        string dataRoot = ExportProjectFixture.DataRootPath();
        ShadersPipeline.RegisterAll();
        ShaderResources.RegisterAll();
        {
            NativeFileSystem sources = new NativeFileSystem(fx.Project.SourcesRoot());
            const string Text = """
                // surface: lit
                properties
                {
                    float Height = 0.2;
                }
                void Surface(SurfaceInput input, inout SurfaceOutput surface) {
                    surface.albedo = float3(0.1, 0.4, 0.8);
                }
                void Vertex(inout VertexInput v) {
                    v.position.y += sin(v.position.x + Time()) * Height;
                }
                """;
            Assert.True(sources.Save("waves.hlsl", Encoding.UTF8.GetBytes(Text)).IsOk);
            ShaderAsset asset = new ShaderAsset();
            ShaderImporter.Import("waves", "waves.hlsl", asset);
            Instance? instance = fx.Project.SourceDb.RootGroup.CreateInstance("waves",
                typeof(ShaderAsset).FullName!);
            Assert.NotNull(instance);
            Assert.True(instance.WriteObject(asset).IsOk);
        }

        _ = fx.Builders.Register(new ShaderAssetBuilder(dataRoot));

        ExportPreset preset = ExportProjectFixture.HostPreset("dist", "dist");
        ExportResult result = new ExportResult();
        Assert.True(ExportDriver.ExportOne(fx.Project, preset, fx.Builders,
            fx.OutRoot, dataRoot, false, result, publisher: fx.Publisher).IsOk, result.Refusal);
        Assert.Equal(0, result.Content.CookFailed);

        CookedShaderPack pack = ReadPack(result.OutputDirectory);
        Assert.True(pack.Find("waves", ShaderStage.Fragment, ShaderFlags.GBuffer,
            CookedShaderFormat.SpirV).IsOk);
        Assert.True(pack.Find("waves.depth", ShaderStage.Vertex, ShaderFlags.Instanced,
            CookedShaderFormat.SpirV).IsOk);
        Assert.True(pack.Find("waves.depth", ShaderStage.Fragment, ShaderFlags.AlphaTest,
            CookedShaderFormat.SpirV).IsOk);
        Assert.True(pack.Find("waves.pick", ShaderStage.Vertex, ShaderFlags.Skinned,
            CookedShaderFormat.SpirV).IsOk);

        ShaderSource? source = ReadShader(result.OutputDirectory, "waves");
        Assert.NotNull(source);
        Assert.True(source.DepthProgramsAlways, "it moves its vertices");
        List<ShaderProgram> programs = [];
        source.GetPrograms(programs);
        Assert.Equal(3, programs.Count);
        foreach (ShaderProgram program in programs)
        {
            Assert.Empty(program.VertexSource);
            Assert.Empty(program.FragmentSource);
        }
    }

    /// A project's custom shader ships as bytecode: the export cooks both its stages, every
    /// declared variant under its entry point, into the dist's shader pack beside the engine's, so
    /// a compiler free player draws it; the dist's product carries no HLSL unless the preset keeps
    /// it.
    [Fact]
    public void ACustomShaderShipsAsBytecodeInTheDistPackItsSourceLeftOut()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_shader");
        string dataRoot = ExportProjectFixture.DataRootPath();
        ShadersPipeline.RegisterAll();
        ShaderResources.RegisterAll();
        {
            NativeFileSystem sources = new NativeFileSystem(fx.Project.SourcesRoot());
            const string Text = """
                // variants(fragment): GBUFFER
                properties
                {
                    Color Tint = (1, 0.5, 0);
                }
                float4 VSMain(uint id : SV_VertexID) : SV_Position {
                    return float4(0, 0, 0, 1);
                }
                float4 PSMain() : SV_Target0 { return Tint; }
                """;
            Assert.True(sources.Save("glow.hlsl", Encoding.UTF8.GetBytes(Text)).IsOk);
            ShaderAsset asset = new ShaderAsset();
            ShaderImporter.Import("glow", "glow.hlsl", asset);
            Instance? instance = fx.Project.SourceDb.RootGroup.CreateInstance("glow",
                typeof(ShaderAsset).FullName!);
            Assert.NotNull(instance);
            Assert.True(instance.WriteObject(asset).IsOk);
        }

        _ = fx.Builders.Register(new ShaderAssetBuilder(dataRoot));

        string ExportWith(bool includeSource, string subdir)
        {
            ExportPreset preset = ExportProjectFixture.HostPreset(subdir, subdir);
            preset.IncludeShaderSource = includeSource;
            ExportResult result = new ExportResult();
            Assert.True(ExportDriver.ExportOne(fx.Project, preset, fx.Builders,
                fx.OutRoot, dataRoot, false, result, publisher: fx.Publisher).IsOk, result.Refusal);
            Assert.Equal(0, result.Content.CookFailed);
            Assert.Single(result.Content.Shaders);
            return result.OutputDirectory;
        }

        // The default: bytecode only.
        string stripped = ExportWith(false, "stripped");
        {
            CookedShaderPack pack = ReadPack(stripped);
            Assert.Equal("VSMain", pack.EntryPoint("glow", ShaderStage.Vertex));
            Assert.Equal("PSMain", pack.EntryPoint("glow", ShaderStage.Fragment));
            Assert.True(pack.Find("glow", ShaderStage.Fragment, ShaderFlags.GBuffer,
                CookedShaderFormat.SpirV).IsOk);
            Assert.True(pack.Find("glow", ShaderStage.Fragment, ShaderFlags.None,
                CookedShaderFormat.SpirV).IsOk);
            Assert.True(pack.Find("forward", ShaderStage.Fragment, ShaderFlags.None,
                CookedShaderFormat.SpirV).IsOk, "the engine's");

            ShaderSource? source = ReadShader(stripped, "glow");
            Assert.NotNull(source);
            Assert.Empty(source.VertexSource);
            Assert.Empty(source.FragmentSource);
            Assert.Equal("PSMain", source.FragmentEntryPoint);
            Assert.Equal((uint)ShaderFlags.GBuffer, source.FragmentVariantMask);
            Assert.Single(source.PropertyNames);
            Assert.False(PakHasSource(stripped),
                "the original product does not ship beside the stripped one");
        }

        // The project's own product keeps its source: the editor compiles from it.
        {
            Instance? product = fx.Project.CookedDb.GetInstanceByPath("glow");
            Assert.NotNull(product);
            ShaderSource? source = product.ReadObject() as ShaderSource;
            Assert.NotNull(source);
            Assert.NotEmpty(source.FragmentSource);
        }

        // The preset keeps the source.
        string kept = ExportWith(true, "kept");
        {
            ShaderSource? source = ReadShader(kept, "glow");
            Assert.NotNull(source);
            Assert.NotEmpty(source.FragmentSource);
            Assert.True(PakHasSource(kept));
        }
    }

    /// The dist's shader pack, read back.
    private static CookedShaderPack ReadPack(string distDirectory)
    {
        IStream? stream = new NativeFileSystem(distDirectory)
            .Open("Data/Engine/Shaders/shaders.dpak", Core.IO.FileMode.Read);
        Assert.NotNull(stream);
        CookedShaderPack pack = new CookedShaderPack();
        Assert.True(pack.Read(stream).IsOk);
        (stream as IDisposable)?.Dispose();
        return pack;
    }

    /// A shader's product out of the dist's pak.
    private static ShaderSource? ReadShader(string distDirectory, string name)
    {
        PakFileSystem pak = new PakFileSystem(
            IoPath.Join(distDirectory, ProjectLayout.DistContentPak));
        Assert.True(pak.IsValid);
        SerializerFactory binary = (stream, mode) => new BinarySerializerContext(stream, mode);
        ContentDatabase db = new ContentDatabase(pak, binary,
            ProjectLayout.CookedAssetExtension);
        Instance? product = db.GetInstanceByPath(name);
        Assert.NotNull(product);
        return product.ReadObject() as ShaderSource;
    }

    /// Whether the dist's pak holds the shader's HLSL anywhere, in any entry: a reader finds the
    /// stripped copy, but the original product must not ship beside it either. Each entry is read
    /// through the pak, as an entry may be stored compressed.
    private static bool PakHasSource(string distDirectory)
    {
        PakFileSystem pak = new PakFileSystem(
            IoPath.Join(distDirectory, ProjectLayout.DistContentPak));
        Assert.True(pak.IsValid);
        byte[] needle = Encoding.UTF8.GetBytes("return Tint;");
        return AnyEntryHolds(pak, string.Empty, needle);
    }

    private static bool AnyEntryHolds(PakFileSystem pak, string folder, byte[] needle)
    {
        List<DirEntry> entries = [];
        Assert.True(pak.Enumerate(folder, entries).IsOk);
        foreach (DirEntry entry in entries)
        {
            string path = (folder.Length == 0) ? entry.Name : folder + "/" + entry.Name;
            if (entry.IsDirectory)
            {
                if (AnyEntryHolds(pak, path, needle))
                {
                    return true;
                }

                continue;
            }

            IStream? stream = pak.Open(path, Core.IO.FileMode.Read);
            Assert.NotNull(stream);
            byte[] bytes = new byte[stream.Size()];
            int read = stream.Read(bytes);
            (stream as IDisposable)?.Dispose();
            if (bytes.AsSpan(0, read).IndexOf(needle) >= 0)
            {
                return true;
            }
        }

        return false;
    }
}
