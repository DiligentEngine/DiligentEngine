using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Models;
using Xunit;

namespace Diligent.ModelImporter.Tests;

/// Model meshes built by hand.
///
/// Hand built rather than loaded from a file: what the import cases measure is the CONVERSION, and a
/// fixture that states its own vertex count, its own submesh table and its own names is one whose
/// expectations can be read off the case itself.
internal static class MeshFixture
{
    /// Position, normal and texture coordinate, which is the layout a format without tangents hands
    /// over.
    public const int PlainStride = 12 + 12 + 8;

    /// The same with an authored tangent on the end.
    public const int TangentStride = PlainStride + 16;

    /// The plain layout plus the skinning pair.
    public const int SkinnedStride = PlainStride + 8 + 16;

    /// A row of vertices along X, shifted so a level's own vertices are recognisable in the blob
    /// after it was appended to a base.
    public static ModelMesh Row(string name, float xShift, int vertexCount,
        ReadOnlySpan<uint> indices)
    {
        ModelMesh mesh = new ModelMesh
        {
            Name = name,
        };
        AddPlainElements(mesh);

        List<byte> bytes = [];
        for (int i = 0; i < vertexCount; i++)
        {
            VertexBytes.Append(bytes, new Float3(xShift + i, 0, 0));
            VertexBytes.Append(bytes, new Float3(0, 0, 1));
            VertexBytes.Append(bytes, new Float2(0, 0));
        }

        mesh.AllocateVertices(vertexCount, PlainStride);
        Assert.True(mesh.SetVertexData(CollectionsMarshal.AsSpan(bytes)));
        SetIndices(mesh, indices);
        return mesh;
    }

    /// A quad in the XY plane whose normal is +Z and whose U runs along +Y.
    ///
    /// The mapping is deliberately MIRRORED, so a generated tangent cannot be confused with the
    /// default one a missing stream would leave behind: it must point along +Y, and its handedness
    /// must come out negative.
    public static ModelMesh MirroredQuad(bool withAuthoredTangent) =>
        MirroredQuad(withAuthoredTangent, new Float4(1, 0, 0, 1));

    /// <inheritdoc cref="MirroredQuad(bool)" path="/summary"/>
    ///
    /// The Beef defaulted the tangent to its `.()`, which a C# Float4 parameter cannot, so the one
    /// argument overload stands in for it.
    public static ModelMesh MirroredQuad(bool withAuthoredTangent, Float4 authoredTangent)
    {
        ModelMesh mesh = new ModelMesh
        {
            Name = "quad",
        };
        AddPlainElements(mesh);
        if (withAuthoredTangent)
        {
            mesh.AddVertexElement(new VertexElement(VertexSemantic.Tangent,
                VertexElementFormat.Float4, 32));

            // As a loader says of a source that has them.
            mesh.HasTangents = true;
        }

        ReadOnlySpan<Float3> positions =
        [
            new Float3(0, 0, 0), new Float3(1, 0, 0), new Float3(1, 1, 0), new Float3(0, 1, 0),
        ];
        ReadOnlySpan<Float2> uvs =
        [
            new Float2(0, 0), new Float2(0, 1), new Float2(1, 1), new Float2(1, 0),
        ];

        List<byte> bytes = [];
        for (int i = 0; i < 4; i++)
        {
            VertexBytes.Append(bytes, positions[i]);
            VertexBytes.Append(bytes, new Float3(0, 0, 1));
            VertexBytes.Append(bytes, uvs[i]);
            if (withAuthoredTangent)
            {
                VertexBytes.Append(bytes, authoredTangent);
            }
        }

        mesh.AllocateVertices(4, withAuthoredTangent ? TangentStride : PlainStride);
        Assert.True(mesh.SetVertexData(CollectionsMarshal.AsSpan(bytes)));
        SetIndices(mesh, [0, 1, 2, 0, 2, 3]);
        return mesh;
    }

    /// A triangle bound entirely to one joint, so the skinning stream's contents identify which mesh
    /// each entry came from.
    public static ModelMesh SkinnedTriangle(string name, float xShift, ushort joint)
    {
        ModelMesh mesh = new ModelMesh
        {
            Name = name,
        };
        AddPlainElements(mesh);
        mesh.AddVertexElement(new VertexElement(VertexSemantic.Joints,
            VertexElementFormat.UShort4, 32));
        mesh.AddVertexElement(new VertexElement(VertexSemantic.Weights,
            VertexElementFormat.Float4, 40));

        List<byte> bytes = [];
        for (int i = 0; i < 3; i++)
        {
            VertexBytes.Append(bytes, new Float3(xShift + i, 0, 0));
            VertexBytes.Append(bytes, new Float3(0, 0, 1));
            VertexBytes.Append(bytes, new Float2(0, 0));
            VertexBytes.AppendJoints(bytes, joint);
            VertexBytes.Append(bytes, new Float4(1, 0, 0, 0));
        }

        mesh.AllocateVertices(3, SkinnedStride);
        Assert.True(mesh.SetVertexData(CollectionsMarshal.AsSpan(bytes)));
        SetIndices(mesh, [0, 1, 2]);
        return mesh;
    }

    /// A flat image of one value, which is what a format supplying metalness and roughness
    /// separately hands over.
    public static ModelTexture Gray(byte value, string name = "", string uri = "")
    {
        ModelTexture texture = new ModelTexture
        {
            Name = name,
            Uri = uri,
            Width = 2,
            Height = 2,
        };

        List<byte> pixels = [];
        for (int i = 0; i < 4; i++)
        {
            pixels.Add(value);
            pixels.Add(value);
            pixels.Add(value);
            pixels.Add(255);
        }

        texture.SetData(CollectionsMarshal.AsSpan(pixels));
        return texture;
    }

    private static void AddPlainElements(ModelMesh mesh)
    {
        mesh.AddVertexElement(new VertexElement(VertexSemantic.Position,
            VertexElementFormat.Float3, 0));
        mesh.AddVertexElement(new VertexElement(VertexSemantic.Normal,
            VertexElementFormat.Float3, 12));
        mesh.AddVertexElement(new VertexElement(VertexSemantic.TexCoord,
            VertexElementFormat.Float2, 24));
    }

    private static void SetIndices(ModelMesh mesh, ReadOnlySpan<uint> indices)
    {
        mesh.AllocateIndices(indices.Length, true);
        Assert.True(mesh.SetIndexData(indices));
    }
}
