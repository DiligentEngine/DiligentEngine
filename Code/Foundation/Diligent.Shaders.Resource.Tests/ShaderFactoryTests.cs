namespace Diligent.Shaders.Resource.Tests;

using global::System;
using global::System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.RHI;
using Diligent.RHI.Null;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using ShaderStage = Diligent.Shaders.ShaderStage;

/// Authoring a shader into a content database and loading it back as a runtime handle, through the
/// whole stack rather than against a stand in.
public class ShaderFactoryTests
{
    private const string Vertex = """
        float4 main(uint id : SV_VertexID) : SV_Position {
            return float4(0, 0, 0, 1);
        }
        """;

    /// An authored shader loads as a handle whose variants resolve through the shared system.
    [Fact]
    public void AnAuthoredShaderLoadsAsAHandle()
    {
        using Fixture fixture = new Fixture("scratch_shader_resource");
        RequireCompiler(fixture);

        Guid id = fixture.Cook("material");
        Proxy<ShaderResource> proxy = fixture.Manager.Bind<ShaderResource>(id);
        ShaderResource? shader = proxy.Get;

        // The record built a product.
        Assert.NotNull(shader);
        Assert.Equal("material", shader.Name);

        // The variants come from the SHARED system, which the factory registered the sources
        // with. Nothing was registered by hand here.
        Assert.True(shader.GetVariant(ShaderStage.Vertex, ShaderFlags.None).IsValid);
        Assert.True(shader.GetVariant(ShaderStage.Fragment, ShaderFlags.None).IsValid);

        // The flag reaches the compile, so it is a different module.
        ShaderModuleHandle plain = shader.GetVariant(ShaderStage.Fragment, ShaderFlags.None);
        ShaderModuleHandle skinned = shader.GetVariant(ShaderStage.Fragment, ShaderFlags.Skinned);

        // A flagged variant is its own module.
        Assert.NotEqual(plain, skinned);

        // The product's lattice reached the system: a flag the stage does not declare is
        // stripped, landing on a variant that exists. GBUFFER is not declared.
        Assert.Equal(plain, shader.GetVariant(ShaderStage.Fragment, ShaderFlags.GBuffer));
        Assert.Equal(skinned,
            shader.GetVariant(ShaderStage.Fragment, ShaderFlags.Skinned | ShaderFlags.GBuffer));
    }

    /// Building the resource INVALIDATES the shader, so a reload drops stale variants and moves
    /// the version a pipeline cache watches.
    [Fact]
    public void BuildingInvalidatesAndBumpsTheVersion()
    {
        using Fixture fixture = new Fixture("scratch_shader_reload");
        RequireCompiler(fixture);

        Guid id = fixture.Cook("reloaded");
        Proxy<ShaderResource> proxy = fixture.Manager.Bind<ShaderResource>(id);
        ShaderResource? shader = proxy.Get;
        Assert.NotNull(shader);

        // The factory invalidated on build, so the version has already moved off zero.
        ulong afterBuild = shader.Version;
        Assert.True(afterBuild >= 1);

        ShaderModuleHandle before = shader.GetVariant(ShaderStage.Fragment, ShaderFlags.None);
        Assert.True(before.IsValid);

        // A second build, as a reload would do.
        fixture.Shaders.RegisterSource("reloaded", ShaderStage.Fragment,
            "float4 main() : SV_Target0 { return float4(0, 1, 0, 1); }", "main");
        _ = fixture.Shaders.InvalidateShader("reloaded");

        // The version moved again, and the shader still resolves.
        Assert.True(shader.Version > afterBuild);
        Assert.True(shader.GetVariant(ShaderStage.Fragment, ShaderFlags.None).IsValid);
    }

    /// A handle with no system behind it answers rather than crashing, which is the shape a caller
    /// sees if a product outlives its system.
    [Fact]
    public void AnUninitializedHandleIsHarmless()
    {
        ShaderResource shader = new ShaderResource();
        Assert.Empty(shader.Name);
        Assert.Equal(0ul, shader.Version);
        Assert.False(shader.GetVariant(ShaderStage.Fragment, ShaderFlags.None).IsValid);
    }

    /// A record with no name builds nothing: the name is the key every variant is stored under, so
    /// an empty one would collide with every other unnamed shader.
    [Fact]
    public void AnUnnamedRecordIsRefused()
    {
        using Fixture fixture = new Fixture("scratch_shader_unnamed");

        Instance instance = fixture.Database.RootGroup.CreateInstance("unnamed",
            "Diligent.Shaders.Resource.ShaderSource")!;
        ShaderSource record = new ShaderSource
        {
            VertexSource = "float4 main() : SV_Position { return 0; }",
        };

        Assert.True(instance.WriteObject(record).IsOk);

        // An unnamed record produces no product.
        Assert.Null(fixture.Manager.Bind<ShaderResource>(instance.Id).Get);
    }

    /// A shader with programs beside its main one (a surface shader's depth and pick): each is
    /// registered under the shader's name plus its suffix, the product round-trips them, and the
    /// resource says which a material uses (always, or only for a masked one).
    [Fact]
    public void AShadersDepthAndPickProgramsRegisterBesideIt()
    {
        using Fixture fixture = new Fixture("scratch_shader_programs");
        RequireCompiler(fixture);

        Instance instance = fixture.Database.RootGroup.CreateInstance("waves",
            "Diligent.Shaders.Resource.ShaderSource")!;
        {
            ShaderSource record = new ShaderSource
            {
                Name = "waves",
                VertexSource = Vertex,
                VertexEntryPoint = "main",

                // The main fragment is not asked for here.
                FragmentEntryPoint = "none",
            };

            record.AddProgram(ShaderSource.DepthProgramSuffix, Vertex, "main", ShaderFlags.None,
                string.Empty, "none", ShaderFlags.None);
            record.AddProgram(ShaderSource.PickProgramSuffix, Vertex, "main", ShaderFlags.None,
                string.Empty, "none", ShaderFlags.None);
            Assert.True(instance.WriteObject(record).IsOk);
        }

        {
            // Round-tripped: read back from the database rather than reused in memory.
            ISerializable? stored = fixture.Database.ReadObject(instance.Id);
            ShaderSource? read = Assert.IsType<ShaderSource>(stored);
            List<ShaderProgram> programs = [];
            read.GetPrograms(programs);
            Assert.Equal(3, programs.Count);
            Assert.Equal("waves", programs[0].Name);
            Assert.Equal("waves.depth", programs[1].Name);
            Assert.Equal("waves.pick", programs[2].Name);
            Assert.Equal("main", programs[1].VertexEntryPoint);
        }

        ShaderResource? shader = fixture.Manager.Bind<ShaderResource>(instance.Id).Get;
        Assert.NotNull(shader);
        Assert.True(fixture.Shaders.GetVariant("waves.depth", ShaderStage.Vertex,
            ShaderFlags.None).IsValid);
        Assert.True(fixture.Shaders.GetVariant("waves.pick", ShaderStage.Vertex,
            ShaderFlags.None).IsValid);

        // Not always: only a masked material uses them.
        Assert.Empty(shader.DepthProgram(false));
        Assert.Equal("waves.depth", shader.DepthProgram(true));
        Assert.Equal("waves.pick", shader.PickProgram(true));
    }

    /// A shader whose programs are always used (it moves its vertices) hands them to an opaque
    /// material too; one without programs hands none, masked or not.
    [Fact]
    public void ProgramsAlwaysUsedReachAnOpaqueMaterialAndNoneAreNone()
    {
        ShaderResource resource = new ShaderResource();
        resource.Initialize(null, "waves");
        resource.SetDepthPrograms(true, true, true);
        Assert.Equal("waves.depth", resource.DepthProgram(false));
        Assert.Equal("waves.pick", resource.PickProgram(false));
        resource.SetDepthPrograms(false, false, true);
        Assert.Empty(resource.DepthProgram(true));
        Assert.Empty(resource.PickProgram(true));
    }

    /// Stripping an export's copy empties every program's HLSL and keeps the rest.
    [Fact]
    public void StrippingEmptiesEveryProgramsHlsl()
    {
        ShaderSource source = new ShaderSource
        {
            Name = "waves",
            VertexSource = Vertex,
            FragmentSource = Vertex,
        };

        source.AddProgram(ShaderSource.DepthProgramSuffix, Vertex, "VSMain", ShaderFlags.None,
            Vertex, "PSMain", ShaderFlags.None);
        source.DepthProgramsAlways = true;
        source.StripSources();
        Assert.Empty(source.VertexSource);
        Assert.Empty(source.FragmentSource);
        Assert.Empty(source.ProgramVertexSources[0]);
        Assert.Empty(source.ProgramFragmentSources[0]);

        // The entries stay.
        Assert.Equal("VSMain", source.ProgramVertexEntryPoints[0]);
        Assert.True(source.HasProgram(".depth"));
        Assert.True(source.DepthProgramsAlways);
    }

    /// The cases that compile need a DXC runtime beside the test binary.
    ///
    /// The Beef printed "SKIP: no DXC runtime" and returned, which a sequential runner reported as
    /// a pass. Assert.Skip says so to the runner instead, so a machine without DXC shows a skip
    /// rather than a silent pass.
    private static void RequireCompiler(Fixture fixture)
    {
        if (fixture.Compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }
    }

    /// A scratch mount, a database over it, a null device, a shader system, and the factory.
    private sealed class Fixture : IDisposable
    {
        private readonly string m_root;

        public Fixture(string root)
        {
            ShaderResources.RegisterAll();

            m_root = root;
            _ = RemoveDirectoryRecursive(m_root);
            _ = CreateDirectory(m_root);

            Mount = new NativeFileSystem(m_root);
            Factory = (stream, mode) => new BinarySerializerContext(stream, mode);
            Database = new ContentDatabase(Mount, Factory, "asset");
            Manager = new ResourceManager(Database, null);

            Backend = NullRhi.CreateBackend();
            Device = Backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;

            ShaderCompiler compiler = new ShaderCompiler();
            Compiler = compiler.Initialize().IsOk ? compiler : null;

            Shaders = (Compiler != null)
                ? new ShaderSystem(Compiler, Device)
                : new ShaderSystem(Device);

            // Nothing here reads the bytecode's quality, and optimization is most of what DXC
            // spends its time on.
            Shaders.OptimizationLevel = 0;
            Shader = new ShaderFactory(Shaders);
            Manager.AddFactory(Shader);
        }

        public NativeFileSystem Mount { get; }

        public SerializerFactory Factory { get; }

        public ContentDatabase Database { get; }

        public ResourceManager Manager { get; }

        public IBackend Backend { get; }

        public IDevice Device { get; }

        public ShaderCompiler? Compiler { get; }

        public ShaderSystem Shaders { get; }

        public ShaderFactory Shader { get; }

        /// Authors a shader whose fragment stage depends on a flag, so a variant request is
        /// distinguishable.
        public Guid Cook(string name, string fragment = "")
        {
            Instance instance = Database.RootGroup.CreateInstance(name,
                "Diligent.Shaders.Resource.ShaderSource")!;

            ShaderSource record = new ShaderSource
            {
                Name = name,
                VertexEntryPoint = "main",
                FragmentEntryPoint = "main",

                // The lattice a cook would have found: the fragment branches on SKINNED.
                FragmentVariantMask = (uint)ShaderFlags.Skinned,
                VertexSource = Vertex,
                FragmentSource = (fragment.Length == 0)
                    ? """
                      float4 main() : SV_Target0 {
                      #ifdef SKINNED
                          return float4(1, 0, 0, 1);
                      #else
                          return float4(0, 0, 1, 1);
                      #endif
                      }
                      """
                    : fragment,
            };

            Assert.True(instance.WriteObject(record).IsOk);
            return instance.Id;
        }

        /// The shader system holds GPU modules, so it goes before the device does, which is what
        /// the Beef's field order and destructor did between them.
        public void Dispose()
        {
            Shaders.Dispose();
            Compiler?.Dispose();
            Manager.Dispose();
            Backend.Destroy();
            _ = RemoveDirectoryRecursive(m_root);
        }
    }
}
