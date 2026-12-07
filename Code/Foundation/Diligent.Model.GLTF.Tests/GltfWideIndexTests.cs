using System.Collections.Generic;
using System.IO;
using Diligent.Core;
using Diligent.Models;
using Xunit;

using static Diligent.Core.Math;
using static Diligent.Model.GLTF.Tests.GltfFixtures;

namespace Diligent.Model.GLTF.Tests;

/// The wide index path, and the external buffer path.
///
/// A mesh crosses into 32 bit indices on the TOTAL across its primitives, not on any one of them,
/// so the fixture uses two primitives of three vertices with thirty three thousand indices each:
/// the counts cross the threshold while the buffer stays small.
///
/// The buffer is a real file beside the document rather than a data URI, which is how a normal
/// glTF export ships and is otherwise not exercised.
public sealed unsafe class GltfWideIndexTests
{
    private const int VertexCount = 3;
    private const int IndexCount = 33000;

    /// Positions for both primitives, then both index runs, matching the byte offsets the document
    /// declares.
    private static void WriteBuffer(string path)
    {
        List<byte> bytes = [];

        void AppendFloat(float value)
        {
            byte* raw = (byte*)&value;
            for (int i = 0; i < 4; i++)
            {
                bytes.Add(raw[i]);
            }
        }

        // Primitive A at the origin, primitive B shifted along X so the two are still telling
        // apart once merged.
        for (int primitive = 0; primitive < 2; primitive++)
        {
            float shift = primitive * 10.0f;
            AppendFloat(shift + 0);
            AppendFloat(0);
            AppendFloat(0);
            AppendFloat(shift + 1);
            AppendFloat(0);
            AppendFloat(0);
            AppendFloat(shift + 0);
            AppendFloat(1);
            AppendFloat(0);
        }

        for (int run = 0; run < 2; run++)
        {
            for (int i = 0; i < IndexCount; i++)
            {
                ushort index = (ushort)(i % VertexCount);
                bytes.Add((byte)(index & 0xFF));
                bytes.Add((byte)(index >> 8));
            }
        }

        File.WriteAllBytes(path, bytes.ToArray());
    }

    [Fact]
    public void ManyIndicesWidenToThirtyTwoBitAndStillRemap()
    {
        const string DocumentPath = "scratch_gltf_wide.gltf";
        const string BufferPath = "scratch_gltf_wide.bin";
        File.WriteAllText(DocumentPath, WideDocument);
        WriteBuffer(BufferPath);
        try
        {
            Diligent.Models.Model model = new Diligent.Models.Model();
            using GltfLoader loader = new GltfLoader();
            Assert.Equal(ModelLoadResult.Ok, loader.Load(DocumentPath, model));

            Assert.Equal(1, model.Meshes.Length);
            ModelMesh mesh = model.Meshes[0];
            Assert.Equal(VertexCount * 2, mesh.VertexCount);
            Assert.Equal(IndexCount * 2, mesh.IndexCount);
            Assert.True(mesh.Use32BitIndices,
                "sixty six thousand indices do not fit in sixteen bits");
            Assert.Equal(2, mesh.Parts.Length);
            Assert.Equal(IndexCount, mesh.Parts[1].IndexStart);

            fixed (byte* indexBytes = mesh.IndexData)
            {
                uint* indices = (uint*)indexBytes;

                // The first primitive is not shifted.
                Assert.Equal(0u, indices[0]);
                Assert.Equal(1u, indices[1]);
                Assert.Equal(2u, indices[2]);

                // The second is shifted by where its vertices landed, on the WIDE path.
                Assert.Equal(3u, indices[IndexCount + 0]);
                Assert.Equal(4u, indices[IndexCount + 1]);
                Assert.Equal(5u, indices[IndexCount + 2]);

                // Every index is inside the merged vertex buffer, which is what a remap that went
                // wrong would break.
                for (int i = 0; i < IndexCount * 2; i++)
                {
                    Assert.True(indices[i] < (uint)mesh.VertexCount, $"index {i} out of range");
                }
            }

            // And the second primitive's vertices really are the shifted ones.
            fixed (byte* vertexBytes = mesh.VertexData)
            {
                Float3 fourth = *(Float3*)(vertexBytes + (3 * mesh.VertexStride));
                Assert.True(Abs(fourth.X - 10.0f) < 0.001f, $"got {fourth.X}");
            }
        }
        finally
        {
            File.Delete(DocumentPath);
            File.Delete(BufferPath);
        }
    }
}
