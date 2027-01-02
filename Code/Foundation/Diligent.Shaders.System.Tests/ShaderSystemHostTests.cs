namespace Diligent.Shaders.System.Tests;

using global::System;
using global::System.Text;
using Diligent.Core.IO;
using Diligent.RHI;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using Path = Diligent.Core.IO.Path;
using ShaderStage = Diligent.Shaders.ShaderStage;

/// The one place that decides between compiling on demand and serving a cooked pack.
public class ShaderSystemHostTests : IClassFixture<NullDeviceFixture>
{
    private readonly NullDeviceFixture m_fixture;

    public ShaderSystemHostTests(NullDeviceFixture fixture) => m_fixture = fixture;

    /// A scratch DATA ROOT: the host reads its corpus from the mount's Shaders folder, the
    /// same layout a checkout and a dist both have, so the fixture builds that rather than
    /// dropping the file at the mount's top level.
    private static string MakeRoot(string name, bool withSource = true)
    {
        string root = $"scratch_host_{name}";
        _ = RemoveDirectoryRecursive(root);
        Assert.True(CreateDirectory(root));

        string shaderDir = Path.Join(root, ShaderSystemHost.ShaderFolder);
        Assert.True(CreateDirectory(shaderDir));

        if (withSource)
        {
            Write(shaderDir, "hosted.ps.hlsl",
                "float4 main() : SV_Target0 { return float4(1, 1, 1, 1); }\n");
        }

        return root;
    }

    private static void Write(string directory, string fileName, string text) =>
        _ = WriteFile(Path.Join(directory, fileName), Encoding.UTF8.GetBytes(text));

    private bool HaveDxc() => m_fixture.Compiler != null;

    /// With a compiler and a source root, the host compiles on demand.
    ///
    /// This is the DEV FIRST rule: hot reload is the payoff for having a source tree, and
    /// losing it must be a deliberate choice rather than a side effect of a file being
    /// nearby.
    [Fact]
    public void DevelopmentWinsWhenBothAreAvailable()
    {
        IDevice device = m_fixture.RequireDevice();
        if (!HaveDxc())
        {
            Assert.Skip("no DXC runtime");
        }

        string root = MakeRoot("dev");
        try
        {
            using ShaderSystemHost host = new ShaderSystemHost();
            Assert.True(host.Initialize(device, new NativeFileSystem(root)).IsOk);
            Assert.True(host.IsReady);
            Assert.False(host.UsingPack, "a source root means compiling on demand");
            Assert.Equal(0, host.PackVariantCount);

            // The provider was attached, so a shader nothing registered still resolves.
            Assert.True(host.GetVariant("hosted", ShaderStage.Fragment, ShaderFlags.None)
                .IsValid);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    /// Forcing pack mode with no pack present falls back to compiling rather than failing: a
    /// request to use a pack that does not exist should not take the renderer down.
    [Fact]
    public void ForcingPackWithoutOneFallsBackToCompiling()
    {
        IDevice device = m_fixture.RequireDevice();
        if (!HaveDxc())
        {
            Assert.Skip("no DXC runtime");
        }

        string root = MakeRoot("forcepack");
        try
        {
            using ShaderSystemHost host = new ShaderSystemHost();
            Assert.True(host.Initialize(device, new NativeFileSystem(root),
                ShaderPackPolicy.ForcePack).IsOk);
            Assert.True(host.IsReady);
            Assert.False(host.UsingPack, "there was no pack to use");
            Assert.True(host.GetVariant("hosted", ShaderStage.Fragment, ShaderFlags.None)
                .IsValid, "and the shader still resolves");
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    /// With no source root the host is still ready, because explicitly registered shaders
    /// remain a supported configuration, but nothing resolves from files.
    [Fact]
    public void AMissingRootLeavesOnlyRegisteredShaders()
    {
        IDevice device = m_fixture.RequireDevice();
        if (!HaveDxc())
        {
            Assert.Skip("no DXC runtime");
        }

        using ShaderSystemHost host = new ShaderSystemHost();
        Assert.True(host.Initialize(device, new NativeFileSystem("no_such_shader_root"),
            ShaderPackPolicy.ForceDev).IsOk);
        Assert.True(host.IsReady, "a compiler alone is enough to be ready");
        Assert.False(host.UsingPack);
        Assert.False(host.GetVariant("hosted", ShaderStage.Fragment, ShaderFlags.None)
            .IsValid, "but nothing resolves from files");

        host.System!.RegisterSource("inline", ShaderStage.Fragment,
            "float4 main() : SV_Target0 { return 0; }", "main");
        Assert.True(host.GetVariant("inline", ShaderStage.Fragment, ShaderFlags.None)
            .IsValid, "while a registered source still works");
    }

    /// Shutdown is idempotent and leaves nothing ready, which is what a second call during
    /// teardown must not turn into a double free.
    [Fact]
    public void ShutdownIsIdempotent()
    {
        IDevice device = m_fixture.RequireDevice();
        if (!HaveDxc())
        {
            Assert.Skip("no DXC runtime");
        }

        string root = MakeRoot("shutdown");
        try
        {
            using ShaderSystemHost host = new ShaderSystemHost();
            Assert.True(host.Initialize(device, new NativeFileSystem(root)).IsOk);
            Assert.True(host.IsReady);

            host.Shutdown();
            Assert.False(host.IsReady);
            Assert.False(host.GetVariant("hosted", ShaderStage.Fragment, ShaderFlags.None)
                .IsValid);

            host.Shutdown();
            Assert.False(host.IsReady, "a second shutdown changes nothing");
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    /// A dist data root holds ONLY the pack under Shaders/, no .hlsl sources, and an editor
    /// dist ships DXC beside it: the folder's existence must not read as sources present,
    /// which put the shipped editor in development mode over an empty corpus.
    [Fact]
    public void ADistRootWithOnlyThePackEntersPackMode()
    {
        IDevice device = m_fixture.RequireDevice();

        string root = MakeRoot("dist", withSource: false);
        try
        {
            string shaderDir = Path.Join(root, ShaderSystemHost.ShaderFolder);

            CookedShaderPack pack = new CookedShaderPack();
            pack.Add("x", ShaderStage.Vertex, ShaderFlags.None, CookedShaderFormat.SpirV,
                [1]);
            pack.AddEntryPoint("x", ShaderStage.Vertex, "main");
            FileStream output = new FileStream(
                Path.Join(root, ShaderSystemHost.ShaderPackPath), FileMode.Write);
            try
            {
                Assert.True(output.IsValid);
                Assert.True(pack.Write(output).IsOk);
            }
            finally
            {
                output.Dispose();
            }

            using (ShaderSystemHost host = new ShaderSystemHost())
            {
                // Automatic.
                Assert.True(host.Initialize(device, new NativeFileSystem(root)).IsOk);
                Assert.True(host.UsingPack, "a root holding only the pack is a dist");
                Assert.Equal(1, host.PackVariantCount);
            }

            // A stage file beside the pack is a corpus again: development first with a
            // compiler, else the pack still serves.
            Write(shaderDir, "hosted.vs.hlsl",
                "float4 main(uint id : SV_VertexID) : SV_Position { return float4(0, 0, 0, 1); }\n");
            Write(shaderDir, "hosted_common.hlsli", "float HostedZero() { return 0.0; }\n");
            using (ShaderSystemHost host = new ShaderSystemHost())
            {
                Assert.True(host.Initialize(device, new NativeFileSystem(root)).IsOk);
                Assert.Equal(!HaveDxc(), host.UsingPack);
            }

            // A distribution marks itself (Shaders/.pack-first): Automatic then starts from
            // the pack although the sources, and a compiler, are there.
            _ = WriteFile(Path.Join(root, ShaderSystemHost.ShaderPackFirstMarker), []);
            using (ShaderSystemHost host = new ShaderSystemHost())
            {
                Assert.True(host.Initialize(device, new NativeFileSystem(root)).IsOk);
                Assert.True(host.UsingPack, "the marker chooses the pack");
                Assert.Equal(1, host.PackVariantCount);

                // A registered source (a project's custom shader) still compiles with a
                // compiler, and its includes of the engine's .hlsli files resolve from the
                // sources beside the pack.
                if (HaveDxc())
                {
                    host.System!.RegisterSource("custom", ShaderStage.Vertex,
                        "#include \"hosted_common.hlsli\"\n"
                        + "float4 main(uint id : SV_VertexID) : SV_Position { return float4(HostedZero(), 0, 0, 1); }\n",
                        "main");
                    Assert.True(host.GetVariant("custom", ShaderStage.Vertex,
                        ShaderFlags.None).IsValid, "an include resolves beside the pack");
                }
            }
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }
}
