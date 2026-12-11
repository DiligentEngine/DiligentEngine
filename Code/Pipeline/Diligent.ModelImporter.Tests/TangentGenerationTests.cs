using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Models;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.ModelImporter.Tests;

/// Tangents for a mesh whose format supplied none.
///
/// A model without a tangent stream is common, and leaving the default behind gives every vertex a
/// tangent along +X whatever its texture coordinates say, which lights normal mapped surfaces
/// wrongly everywhere.
[Collection("ModelImporter")]
public sealed class TangentGenerationTests
{
    /// The fixture's U runs along +Y, so a GENERATED tangent points along +Y, and the mapping being
    /// mirrored means its handedness is negative, which also proves the sign is not stuck at the
    /// default.
    [Fact]
    public void AMissingStreamIsGeneratedFromTheTextureCoordinates()
    {
        ModelMesh mesh = MeshFixture.MirroredQuad(false);

        StaticMeshSource source = new StaticMeshSource();
        MeshConvert.StaticFromModel(mesh, source);
        Assert.Equal(4 * Marshal.SizeOf<StaticMeshVertex>(), source.VertexBlob.Count);

        ReadOnlySpan<StaticMeshVertex> vertices = Vertices(source);
        for (int i = 0; i < 4; i++)
        {
            Float4 tangent = vertices[i].Tangent;
            Assert.True(Near(Abs(tangent.Y), 1.0f), $"tangent y was {tangent.Y}");
            Assert.True(Near(tangent.X, 0.0f));
            Assert.True(Near(tangent.Z, 0.0f));
            Assert.True(Near(tangent.W, -1.0f), $"handedness was {tangent.W}");
            Float3 axis = new Float3(tangent.X, tangent.Y, tangent.Z);
            Assert.True(Near(Dot(axis, vertices[i].Normal), 0.0f));
        }
    }

    /// An AUTHORED stream passes through untouched: the author's tangents are the ones the normal
    /// maps were baked against.
    [Fact]
    public void AnAuthoredStreamIsLeftAlone()
    {
        ModelMesh mesh = MeshFixture.MirroredQuad(true, new Float4(0, 0, 1, -1));

        StaticMeshSource source = new StaticMeshSource();
        MeshConvert.StaticFromModel(mesh, source);

        ReadOnlySpan<StaticMeshVertex> vertices = Vertices(source);
        for (int i = 0; i < 4; i++)
        {
            Assert.True(Near(vertices[i].Tangent.Z, 1.0f));
            Assert.True(Near(vertices[i].Tangent.W, -1.0f));
        }
    }

    /// The glTF and FBX loaders declare a tangent element on every mesh and fill (1,0,0,1) when the
    /// file has none, so a converter that asked only whether the element was there never generated
    /// any: every model without authored tangents shaded its normal maps wrong.
    [Fact]
    public void ADeclaredStreamTheSourceNeverFilledIsGeneratedToo()
    {
        ModelMesh mesh = MeshFixture.MirroredQuad(true, new Float4(1, 0, 0, 1));

        // The element is there, filled with the default: the source had none.
        mesh.HasTangents = false;

        StaticMeshSource source = new StaticMeshSource();
        MeshConvert.StaticFromModel(mesh, source);

        ReadOnlySpan<StaticMeshVertex> vertices = Vertices(source);
        for (int i = 0; i < 4; i++)
        {
            Float4 tangent = vertices[i].Tangent;
            Assert.True(Near(Abs(tangent.Y), 1.0f), $"tangent y was {tangent.Y}");
            Assert.True(Near(tangent.W, -1.0f), $"handedness was {tangent.W}");
        }
    }

    private static bool Near(float a, float b, float tolerance = 0.01f) =>
        Abs(a - b) <= tolerance;

    private static ReadOnlySpan<StaticMeshVertex> Vertices(StaticMeshSource source) =>
        MemoryMarshal.Cast<byte, StaticMeshVertex>(CollectionsMarshal.AsSpan(source.VertexBlob));
}
