using System;
using System.Runtime.InteropServices;
using Diligent.Geometry;
using Diligent.Models;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.ModelImporter.Tests;

/// Attaching authored levels of detail to the mesh they belong to.
[Collection("ModelImporter")]
public sealed class LodChainTests
{
    /// A level joins the SHARED blob and the ONE index buffer, offset past what was already there,
    /// and the coverage ladder halves per level.
    [Fact]
    public void AnAuthoredLevelAppendsIntoTheBasesChain()
    {
        ModelMesh baseMesh = MeshFixture.Row("Part", 0.0f, 4, [0, 1, 2, 0, 2, 3]);

        StaticMeshSource source = new StaticMeshSource();
        MeshConvert.StaticFromModel(baseMesh, source);
        Assert.Single(source.SubStart);

        ModelMesh level = MeshFixture.Row("Part_LOD1", 100.0f, 3, [0, 1, 2]);
        Assert.True(LodChain.AppendFromModel(level, source));

        Assert.Equal(2u, source.LodCount);
        Assert.Single(source.LodStart);
        Assert.Equal(6, source.LodStart[0]);
        Assert.Equal(3, source.LodIndexCount[0]);
        Assert.Equal(7 * Marshal.SizeOf<StaticMeshVertex>(), source.VertexBlob.Count);
        Assert.Equal(9, source.IndexData.Count);

        // Offset past the base's four vertices.
        Assert.Equal(4u, source.IndexData[6]);
        Assert.Equal(2, source.LodCoverage.Count);
        Assert.True(Near(source.LodCoverage[1], 0.25f));

        // The appended vertices really are the level's: its shift carries through.
        ReadOnlySpan<StaticMeshVertex> vertices = Vertices(source);
        Assert.True(Near(vertices[4].Position.X, 100.0f));

        // A second level extends the ladder rather than restarting it.
        ModelMesh second = MeshFixture.Row("Part_LOD2", 200.0f, 3, [0, 2, 1]);
        Assert.True(LodChain.AppendFromModel(second, source));
        Assert.Equal(3u, source.LodCount);
        Assert.True(Near(source.LodCoverage[2], 0.125f));

        // The chain survives the runtime fill: level one draws its own range.
        StaticMesh mesh = new StaticMesh();
        source.FillStatic(mesh);
        Assert.Equal(3u, mesh.LodCount);
        Assert.True(mesh.SubMeshesForLod(1)[0].StartIndex == 6);
        Assert.True(mesh.SubMeshesForLod(1)[0].IndexCount == 3);
    }

    /// The material layout belongs to the chain as a whole, so a level that disagrees about its
    /// submeshes is refused with the base UNTOUCHED: half an appended level would draw one submesh
    /// with another's material.
    [Fact]
    public void AMismatchedLevelIsRefusedAndChangesNothing()
    {
        ModelMesh baseMesh = MeshFixture.Row("Part", 0.0f, 4, [0, 1, 2, 0, 2, 3]);
        StaticMeshSource source = new StaticMeshSource();
        MeshConvert.StaticFromModel(baseMesh, source);

        ModelMesh twoParts = MeshFixture.Row("Part_LOD1", 300.0f, 3, [0, 1, 2, 0, 2, 1]);
        twoParts.AddPart(new ModelMeshPart(0, 3, 0));
        twoParts.AddPart(new ModelMeshPart(3, 3, 1));

        int blobBefore = source.VertexBlob.Count;
        Assert.False(LodChain.AppendFromModel(twoParts, source));
        Assert.Equal(blobBefore, source.VertexBlob.Count);
        Assert.Equal(1u, source.LodCount);
    }

    /// The skinning stream runs PARALLEL to the vertices, so a level's entries have to land beside
    /// its own vertices or every appended vertex would be skinned by the wrong bone.
    [Fact]
    public void ASkinnedLevelAppendsItsSkinningStreamInLockstep()
    {
        ModelMesh baseMesh = MeshFixture.SkinnedTriangle("Part", 0.0f, 7);

        SkinnedMeshSource source = new SkinnedMeshSource();
        MeshConvert.SkinnedFromModel(baseMesh, 2, source);
        Assert.Equal(3 * Marshal.SizeOf<VertexSkinning>(), source.SkinningBlob.Count);

        ModelMesh level = MeshFixture.SkinnedTriangle("Part_LOD1", 50.0f, 9);
        Assert.True(LodChain.AppendFromModel(level, source));

        Assert.Equal(2u, source.LodCount);
        Assert.Equal(6 * Marshal.SizeOf<StaticMeshVertex>(), source.VertexBlob.Count);
        Assert.Equal(6 * Marshal.SizeOf<VertexSkinning>(), source.SkinningBlob.Count);

        ReadOnlySpan<VertexSkinning> skinning =
            MemoryMarshal.Cast<byte, VertexSkinning>(
                CollectionsMarshal.AsSpan(source.SkinningBlob));

        // The base's entries are intact.
        Assert.Equal(7, skinning[2].Joints[0]);

        // The level's follow them.
        Assert.Equal(9, skinning[3].Joints[0]);
        Assert.Equal(3, source.LodStart[0]);
        Assert.Equal(3u, source.IndexData[3]);
    }

    private static bool Near(float a, float b, float tolerance = 0.001f) =>
        Abs(a - b) <= tolerance;

    private static ReadOnlySpan<StaticMeshVertex> Vertices(StaticMeshSource source) =>
        MemoryMarshal.Cast<byte, StaticMeshVertex>(CollectionsMarshal.AsSpan(source.VertexBlob));
}
