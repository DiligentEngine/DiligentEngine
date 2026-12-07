using System;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Models.Tests;

/// The importer's model representation, written against what the types are actually for.
public class ModelTests
{
    /// The vertex layouts are a size contract, and the runtime reorders struct fields for packing
    /// without a sequential layout. Offsets as well as sizes, since two same sized fields could
    /// swap and leave the total unchanged.
    [Fact]
    public void TheVertexLayoutsAreTheDeclaredSizes()
    {
        int staticSize = Marshal.SizeOf<ModelVertex>();
        int skinnedSize = Marshal.SizeOf<SkinnedModelVertex>();
        Assert.True(staticSize == 52,
            string.Create(CultureInfo.InvariantCulture, $"static vertex is {staticSize}"));
        Assert.True(skinnedSize == 76,
            string.Create(CultureInfo.InvariantCulture, $"skinned vertex is {skinnedSize}"));

        Assert.Equal(0, (int)Marshal.OffsetOf<ModelVertex>(nameof(ModelVertex.Position)));
        Assert.Equal(12, (int)Marshal.OffsetOf<ModelVertex>(nameof(ModelVertex.Normal)));
        Assert.Equal(24, (int)Marshal.OffsetOf<ModelVertex>(nameof(ModelVertex.TexCoord)));
        Assert.Equal(32, (int)Marshal.OffsetOf<ModelVertex>(nameof(ModelVertex.Color)));
        Assert.Equal(36, (int)Marshal.OffsetOf<ModelVertex>(nameof(ModelVertex.Tangent)));

        // The static half is laid out exactly as ModelVertex, with the skinning on the end.
        Assert.Equal(0,
            (int)Marshal.OffsetOf<SkinnedModelVertex>(nameof(SkinnedModelVertex.Position)));
        Assert.Equal(36,
            (int)Marshal.OffsetOf<SkinnedModelVertex>(nameof(SkinnedModelVertex.Tangent)));
        Assert.Equal(52,
            (int)Marshal.OffsetOf<SkinnedModelVertex>(nameof(SkinnedModelVertex.Joints)));
        Assert.Equal(60,
            (int)Marshal.OffsetOf<SkinnedModelVertex>(nameof(SkinnedModelVertex.Weights)));
    }

    [Fact]
    public void AVertexElementKnowsItsOwnSize()
    {
        Assert.Equal(12,
            new VertexElement(VertexSemantic.Position, VertexElementFormat.Float3, 0).Size);
        Assert.Equal(8,
            new VertexElement(VertexSemantic.TexCoord, VertexElementFormat.Float2, 0).Size);
        Assert.Equal(4,
            new VertexElement(VertexSemantic.Color, VertexElementFormat.Byte4, 0).Size);
        Assert.Equal(8,
            new VertexElement(VertexSemantic.Joints, VertexElementFormat.UShort4, 0).Size);
        Assert.Equal(16,
            new VertexElement(VertexSemantic.Weights, VertexElementFormat.Float4, 0).Size);
        Assert.Equal(4,
            new VertexElement(VertexSemantic.Normal, VertexElementFormat.Float, 0).Size);
        Assert.Equal(4,
            new VertexElement(VertexSemantic.TexCoord, VertexElementFormat.UShort2, 0).Size);

        // The semantic index is what distinguishes a second UV channel from the first.
        VertexElement second = new VertexElement(VertexSemantic.TexCoord,
            VertexElementFormat.Float2, 20, 1);
        Assert.Equal(1, second.SemanticIndex);
        Assert.Equal(20, second.Offset);
    }

    /// A mesh is untyped bytes plus a layout, so the offset lookup is how anything finds a
    /// position or a joint index.
    [Fact]
    public void AMeshFindsItsElementsBySemantic()
    {
        ModelMesh mesh = new ModelMesh();
        mesh.AddVertexElement(new VertexElement(VertexSemantic.Position,
            VertexElementFormat.Float3, 0));
        mesh.AddVertexElement(new VertexElement(VertexSemantic.Normal,
            VertexElementFormat.Float3, 12));
        mesh.AddVertexElement(new VertexElement(VertexSemantic.TexCoord,
            VertexElementFormat.Float2, 24));

        Assert.Equal(0, mesh.OffsetOf(VertexSemantic.Position));
        Assert.Equal(12, mesh.OffsetOf(VertexSemantic.Normal));
        Assert.Equal(24, mesh.OffsetOf(VertexSemantic.TexCoord));

        // A semantic the layout does not have.
        Assert.Equal(-1, mesh.OffsetOf(VertexSemantic.Joints));
    }

    [Fact]
    public void VertexAndIndexBuffersAreSizedByTheirAllocation()
    {
        ModelMesh mesh = BuildTriangle();

        Assert.Equal(3, mesh.VertexCount);
        Assert.Equal(12, mesh.VertexStride);
        Assert.Equal(36, mesh.VertexDataSize);
        Assert.False(mesh.VertexData.IsEmpty);

        Assert.Equal(3, mesh.IndexCount);
        Assert.False(mesh.Use32BitIndices);

        // Three sixteen bit indices.
        Assert.Equal(6, mesh.IndexDataSize);

        // Nothing allocated means nothing to hand out.
        ModelMesh empty = new ModelMesh();
        Assert.True(empty.VertexData.IsEmpty);
        Assert.True(empty.IndexData.IsEmpty);
    }

    /// Index data of the wrong width is REFUSED. Writing it anyway would put sixteen bit values
    /// into a buffer read as thirty two bit ones, which draws a mesh that is half there.
    [Fact]
    public void IndexDataOfTheWrongWidthIsRefused()
    {
        ModelMesh mesh = new ModelMesh();

        // Thirty two bit.
        mesh.AllocateIndices(4, true);

        ushort[] narrow = [0, 1, 2, 3];
        Assert.False(mesh.SetIndexData(narrow.AsSpan()));

        uint[] wide = [0, 1, 2, 3];
        Assert.True(mesh.SetIndexData(wide.AsSpan()));

        ModelMesh narrowMesh = new ModelMesh();
        narrowMesh.AllocateIndices(4, false);
        Assert.False(narrowMesh.SetIndexData(wide.AsSpan()));
    }

    /// More data than the buffer holds is refused rather than truncated: a partly written vertex
    /// buffer draws garbage, which is worse than not drawing.
    [Fact]
    public void OversizedVertexDataIsRefused()
    {
        ModelMesh mesh = new ModelMesh();
        mesh.AllocateVertices(2, 12);

        // Three vertices into room for two.
        byte[] tooMuch = new byte[36];
        Assert.False(mesh.SetVertexData(tooMuch));

        byte[] fits = new byte[24];
        Assert.True(mesh.SetVertexData(fits));
    }

    [Fact]
    public void MeshBoundsComeFromThePositions()
    {
        ModelMesh mesh = BuildTriangle();

        mesh.CalculateBounds();
        Assert.True(Near(mesh.Bounds.Min.X, 0.0f));
        Assert.True(Near(mesh.Bounds.Max.X, 2.0f));
        Assert.True(Near(mesh.Bounds.Max.Y, 4.0f));
        Assert.True(Near(mesh.Bounds.Min.Z, 0.0f));
    }

    /// A mesh with no position element has no bounds to compute, and must say so rather than
    /// reading whatever sits at offset zero.
    [Fact]
    public void AMeshWithoutPositionsHasEmptyBounds()
    {
        ModelMesh mesh = new ModelMesh();
        mesh.AddVertexElement(new VertexElement(VertexSemantic.Color,
            VertexElementFormat.Byte4, 0));
        mesh.AllocateVertices(4, 4);
        mesh.CalculateBounds();

        Assert.Equal(Float3.Zero, mesh.Bounds.Min);
        Assert.Equal(Float3.Zero, mesh.Bounds.Max);

        ModelMesh empty = new ModelMesh();
        empty.CalculateBounds();
        Assert.Equal(Float3.Zero, empty.Bounds.Min);
    }

    [Fact]
    public void ScalingPositionsRewritesTheVertexBuffer()
    {
        ModelMesh mesh = BuildTriangle();

        mesh.ScalePositions(new Float3(2.0f, 0.5f, 1.0f));
        mesh.CalculateBounds();

        // Doubled in X, halved in Y.
        Assert.True(Near(mesh.Bounds.Max.X, 4.0f));
        Assert.True(Near(mesh.Bounds.Max.Y, 2.0f));

        ReadOnlySpan<Float3> positions = MemoryMarshal.Cast<byte, Float3>(mesh.VertexData);
        Assert.True(Near(positions[1].X, 4.0f));
        Assert.True(Near(positions[2].Y, 2.0f));
    }

    /// Position is found by SEMANTIC, not assumed to be first. Every other mesh here puts it at
    /// offset zero, which cannot tell a semantic lookup apart from a hardcoded zero.
    [Fact]
    public void PositionIsFoundWhereverTheLayoutPutsIt()
    {
        ModelMesh mesh = new ModelMesh();

        // Colour first, position second: a layout a real file can easily produce.
        mesh.AddVertexElement(new VertexElement(VertexSemantic.Color,
            VertexElementFormat.Byte4, 0));
        mesh.AddVertexElement(new VertexElement(VertexSemantic.Position,
            VertexElementFormat.Float3, 4));
        mesh.AllocateVertices(2, 16);
        Assert.Equal(4, mesh.OffsetOf(VertexSemantic.Position));

        byte[] bytes = new byte[32];
        MemoryMarshal.Write(bytes.AsSpan(4), new Float3(1, 2, 3));
        MemoryMarshal.Write(bytes.AsSpan(16 + 4), new Float3(4, 6, 8));
        Assert.True(mesh.SetVertexData(bytes));

        mesh.CalculateBounds();
        Assert.True(mesh.Bounds.Min.X == 1.0f, string.Create(CultureInfo.InvariantCulture,
            $"bounds read from offset {mesh.OffsetOf(VertexSemantic.Position)}"));
        Assert.Equal(8.0f, mesh.Bounds.Max.Z);

        mesh.ScalePositions(new Float3(2, 1, 1));
        Float3 scaled = MemoryMarshal.Read<Float3>(mesh.VertexData[4..]);

        // The position at offset four was the one scaled, and the colour bytes were left alone.
        Assert.Equal(2.0f, scaled.X);
        Assert.Equal(0, mesh.VertexData[0]);
    }

    /// Uniform skinning widens every vertex and appends the two elements describing the new bytes,
    /// so the layout still describes the buffer.
    [Fact]
    public void UniformSkinningWidensEveryVertex()
    {
        ModelMesh mesh = BuildTriangle();

        mesh.AddUniformSkinning(7);

        Assert.True(mesh.VertexStride == 36, string.Create(CultureInfo.InvariantCulture,
            $"stride is {mesh.VertexStride}, expected 12 plus 24"));
        Assert.Equal(108, mesh.VertexDataSize);
        Assert.Equal(12, mesh.OffsetOf(VertexSemantic.Joints));
        Assert.Equal(20, mesh.OffsetOf(VertexSemantic.Weights));

        for (int i = 0; i < mesh.VertexCount; i++)
        {
            ReadOnlySpan<ushort> joints = MemoryMarshal.Cast<byte, ushort>(
                mesh.VertexData.Slice((i * 36) + 12, 8));
            Assert.True(joints[0] == 7,
                string.Create(CultureInfo.InvariantCulture, $"vertex {i} joint"));
            Assert.Equal(0, joints[1]);
            Assert.Equal(0, joints[2]);
            Assert.Equal(0, joints[3]);

            ReadOnlySpan<float> weights = MemoryMarshal.Cast<byte, float>(
                mesh.VertexData.Slice((i * 36) + 20, 16));

            // Fully weighted to the one joint.
            Assert.Equal(1.0f, weights[0]);
            Assert.Equal(0.0f, weights[1]);
            Assert.Equal(0.0f, weights[2]);
            Assert.Equal(0.0f, weights[3]);
        }

        // The positions came through the widening unchanged.
        Assert.True(Near(MemoryMarshal.Read<Float3>(mesh.VertexData).X, 0.0f));

        // The second vertex is at the new stride.
        Assert.True(Near(MemoryMarshal.Read<Float3>(mesh.VertexData[36..]).X, 2.0f));
    }

    /// Applying it twice would double the skinning data and leave the second copy unread, so a
    /// mesh that already has joints is left alone.
    [Fact]
    public void UniformSkinningIsNotAppliedTwice()
    {
        ModelMesh mesh = BuildTriangle();

        mesh.AddUniformSkinning(1);
        int stride = mesh.VertexStride;
        int elements = mesh.VertexElements.Length;

        mesh.AddUniformSkinning(2);

        // It did not widen again, and the original joint was kept.
        Assert.Equal(stride, mesh.VertexStride);
        Assert.Equal(elements, mesh.VertexElements.Length);
        Assert.Equal(1, MemoryMarshal.Cast<byte, ushort>(mesh.VertexData.Slice(12, 8))[0]);
    }

    [Fact]
    public void JointIndicesAreRemappedThroughTheMapping()
    {
        ModelMesh mesh = BuildTriangle();
        mesh.AddUniformSkinning(1);

        // Joint 1 becomes joint 5.
        int[] remap = [9, 5, 9];
        mesh.RemapJointIndices(remap);

        for (int i = 0; i < mesh.VertexCount; i++)
        {
            ReadOnlySpan<ushort> joints = MemoryMarshal.Cast<byte, ushort>(
                mesh.VertexData.Slice((i * 36) + 12, 8));
            Assert.True(joints[0] == 5, string.Create(CultureInfo.InvariantCulture,
                $"vertex {i} was not remapped"));

            // The unused slots map through zero as well.
            Assert.Equal(9, joints[1]);
        }
    }

    /// An index outside the mapping keeps its value rather than being remapped to nothing. It
    /// stays wrong somewhere visible instead of silently binding to joint zero.
    [Fact]
    public void AJointOutsideTheMappingIsLeftAlone()
    {
        ModelMesh mesh = BuildTriangle();
        mesh.AddUniformSkinning(40);

        int[] remap = [0, 1];
        mesh.RemapJointIndices(remap);

        // Joint 40 is past the end of a two entry mapping.
        Assert.Equal(40, MemoryMarshal.Cast<byte, ushort>(mesh.VertexData.Slice(12, 8))[0]);
    }

    /// Remapping a mesh with no joints does nothing, rather than rewriting whatever sits where
    /// joints would have been.
    [Fact]
    public void RemappingAMeshWithoutJointsDoesNothing()
    {
        ModelMesh mesh = BuildTriangle();

        int[] remap = [1, 1];
        mesh.RemapJointIndices(remap);

        // The vertex data is untouched.
        ReadOnlySpan<Float3> positions = MemoryMarshal.Cast<byte, Float3>(mesh.VertexData);
        Assert.True(Near(positions[1].X, 2.0f));
    }

    internal static bool Near(float a, float b, float tolerance = 0.0001f) =>
        Abs(a - b) <= tolerance;

    private static ModelMesh BuildTriangle()
    {
        ModelMesh mesh = new ModelMesh();
        mesh.AddVertexElement(new VertexElement(VertexSemantic.Position,
            VertexElementFormat.Float3, 0));
        mesh.AllocateVertices(3, 12);

        Float3[] positions = [new Float3(0, 0, 0), new Float3(2, 0, 0), new Float3(0, 4, 0)];
        Assert.True(mesh.SetVertexData(MemoryMarshal.AsBytes(positions.AsSpan())));

        mesh.AllocateIndices(3, false);
        ushort[] indices = [0, 1, 2];
        Assert.True(mesh.SetIndexData(indices.AsSpan()));
        return mesh;
    }
}
