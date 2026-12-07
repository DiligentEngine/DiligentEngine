using System;
using System.IO;
using Diligent.Models;
using Xunit;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Model.FBX.Tests;

/// Finding the image a model points at.
///
/// Content is authored on machines whose separator is the BACKSLASH, and the recorded relative
/// name keeps it, so on a POSIX host every path join built from that name names a file that cannot
/// exist. The absolute name ufbx resolves is what lands then, and without it a whole model imports
/// untextured: one scene's 405 textures all missed.
public sealed class FbxTexturePathTests
{
    [Fact]
    public void ABackslashRelativePathStillFindsItsTexture()
    {
        using BackslashFixture fixture = new BackslashFixture("backslash_texture");
        Diligent.Models.Model model = new Diligent.Models.Model();
        using FbxLoader loader = new FbxLoader();
        Assert.Equal(ModelLoadResult.Ok, loader.Load(fixture.ModelPath, model));

        Assert.Equal(1, model.Textures.Length);
        ModelTexture texture = model.Textures[0];

        // Resolved: a DDS records its path rather than decoding, so SourceFile is the proof.
        Assert.NotEqual(string.Empty, texture.SourceFile);
        Assert.EndsWith("brick.dds", texture.SourceFile, StringComparison.Ordinal);
        Assert.NotEqual(string.Empty, texture.Uri);
    }

    /// A model whose material points at a texture through a BACKSLASH separated relative path,
    /// with the file itself in a subdirectory beside the model.
    private sealed class BackslashFixture : IDisposable
    {
        public BackslashFixture(string name)
        {
            Dir = Path.Join(Directory.GetCurrentDirectory(), $"scratch_fbx_{name}");
            _ = RemoveDirectoryRecursive(Dir);
            _ = CreateDirectory(Dir);
            string textureDir = Path.Join(Dir, "Textures");
            _ = CreateDirectory(textureDir);

            // A DDS is taken by its magic without decoding, so four bytes and a header's worth of
            // zeroes is a file the loader accepts.
            byte[] dds = new byte[128];
            dds[0] = (byte)'D';
            dds[1] = (byte)'D';
            dds[2] = (byte)'S';
            dds[3] = (byte)' ';
            File.WriteAllBytes(Path.Join(textureDir, "brick.dds"), dds);

            // The material names the texture the way a Windows authored file does.
            File.WriteAllText(Path.Join(Dir, "brick.mtl"), """
                newmtl brick
                Kd 1.0 1.0 1.0
                map_Kd Textures\brick.dds
                """);

            ModelPath = Path.Join(Dir, "cube.obj");
            File.WriteAllText(ModelPath, """
                mtllib brick.mtl
                v 0 0 0
                v 1 0 0
                v 0 1 0
                vt 0 0
                vt 1 0
                vt 0 1
                usemtl brick
                f 1/1 2/2 3/3
                """);
        }

        public string Dir { get; }

        public string ModelPath { get; }

        public void Dispose() => RemoveDirectoryRecursive(Dir);
    }
}
