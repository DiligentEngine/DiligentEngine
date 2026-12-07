using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Resource;
using Xunit;

namespace Diligent.Geometry.Resource.Tests;

/// The LOD chain across the cook and build boundary.
///
/// This is the load path that has to survive malformed data: a cooked table that disagrees with
/// its own submesh count must render at level 0 rather than slice past the end of a list.
[Collection(GeometryResourceGlobals.Name)]
public class MeshLodResourceTests
{
    [Fact]
    public void TheLodChainSurvivesTheRoundTrip()
    {
        using MeshFixture fixture = new MeshFixture("scratch_mesh_lod");
        StaticMesh source = BuildChained();

        Guid id = fixture.CookStatic("chained", source);
        Proxy<StaticMesh> proxy = fixture.Manager.Bind<StaticMesh>(id);
        Assert.Equal(ResourceState.Ready, proxy.State);

        StaticMesh built = proxy.Get!;
        Assert.True(built.LodCount == 3, $"got {built.LodCount} levels");
        Assert.Equal(3, built.LodCoverage.Count);
        Assert.Equal(0.5f, built.LodCoverage[1]);
        Assert.Equal(4, built.LodSubMeshes.Count);

        ReadOnlySpan<SubMesh> level1 = built.SubMeshesForLod(1);
        Assert.Equal(2, level1.Length);
        Assert.Equal(6, level1[0].StartIndex);
        Assert.Equal(8, level1[1].StartIndex);

        ReadOnlySpan<SubMesh> level2 = built.SubMeshesForLod(2);
        Assert.Equal(10, level2[0].StartIndex);
        Assert.Equal(11, level2[1].StartIndex);

        // A coarser level mirrors level 0's material and topology, since it never resorts.
        Assert.Equal(built.SubMeshes[1].MaterialIndex, level1[1].MaterialIndex);
        Assert.Equal(built.SubMeshes[0].Primitive, level2[0].Primitive);
    }

    /// A table whose length does not match LodCount times the submesh count is malformed, and
    /// collapses to a single level on load.
    [Fact]
    public void ATableOfTheWrongLengthCollapsesToOneLevel()
    {
        using MeshFixture fixture = new MeshFixture("scratch_mesh_lod_short");

        StaticMeshSource source = OneSubmesh();

        // Claims three levels.
        source.LodCount = 3;
        source.LodCoverage.Add(1.0f);
        source.LodCoverage.Add(0.5f);
        source.LodCoverage.Add(0.25f);

        // But carries only one level's worth.
        source.LodStart.Add(0);
        source.LodIndexCount.Add(1);

        Guid id = fixture.Store("short", "Diligent.Geometry.StaticMeshSource", source);
        Proxy<StaticMesh> proxy = fixture.Manager.Bind<StaticMesh>(id);

        Assert.True(proxy.State == ResourceState.Ready, "malformed LOD data is not a failed load");
        Assert.True(proxy.Get!.LodCount == 1, "it collapsed rather than slicing past the end");
        Assert.Empty(proxy.Get.LodSubMeshes);
        Assert.True(proxy.Get.SubMeshes.Count == 1, "and level 0 is intact");
    }

    /// A range that falls outside the index buffer is malformed however well formed the table's
    /// shape is.
    [Fact]
    public void ARangeOutsideTheIndexBufferCollapsesToOneLevel()
    {
        using MeshFixture fixture = new MeshFixture("scratch_mesh_lod_range");

        StaticMeshSource source = OneSubmesh();
        source.LodCount = 2;
        source.LodCoverage.Add(1.0f);
        source.LodCoverage.Add(0.5f);
        source.LodStart.Add(2);

        // 2 + 99 is well past the three indices there are.
        source.LodIndexCount.Add(99);

        Guid id = fixture.Store("range", "Diligent.Geometry.StaticMeshSource", source);
        Proxy<StaticMesh> proxy = fixture.Manager.Bind<StaticMesh>(id);

        Assert.Equal(ResourceState.Ready, proxy.State);
        Assert.True(proxy.Get!.LodCount == 1, "an out of range level collapsed the chain");
    }

    /// A coverage list that does not have one entry per level is malformed too: selection reads
    /// coverage per level, so a short list would read past it.
    [Fact]
    public void AMismatchedCoverageListCollapsesToOneLevel()
    {
        using MeshFixture fixture = new MeshFixture("scratch_mesh_lod_coverage");

        StaticMeshSource source = OneSubmesh();
        source.LodCount = 2;

        // One entry for two levels.
        source.LodCoverage.Add(1.0f);
        source.LodStart.Add(0);
        source.LodIndexCount.Add(1);

        Guid id = fixture.Store("coverage", "Diligent.Geometry.StaticMeshSource", source);
        Proxy<StaticMesh> proxy = fixture.Manager.Bind<StaticMesh>(id);

        Assert.Equal(ResourceState.Ready, proxy.State);
        Assert.Equal(1u, proxy.Get!.LodCount);
        Assert.Empty(proxy.Get.LodCoverage);
    }

    /// A one level mesh cooks and loads with empty tables rather than a degenerate chain.
    [Fact]
    public void AOneLevelMeshStaysOneLevel()
    {
        using MeshFixture fixture = new MeshFixture("scratch_mesh_lod_single");
        StaticMesh plain = Primitives.Quad(1.0f, 1.0f);

        Guid id = fixture.CookStatic("quad", plain);
        Proxy<StaticMesh> proxy = fixture.Manager.Bind<StaticMesh>(id);

        Assert.Equal(1u, proxy.Get!.LodCount);
        Assert.Empty(proxy.Get.LodSubMeshes);
        Assert.Empty(proxy.Get.LodCoverage);
        Assert.True(proxy.Get.SubMeshesForLod(1).Length == 1, "falls back to level 0");
    }

    /// A two submesh, three level mesh with the levels packed into one index buffer.
    private static StaticMesh BuildChained()
    {
        StaticMesh mesh = new StaticMesh();
        for (int i = 0; i < 8; i++)
        {
            mesh.Vertices.Add(new StaticMeshVertex(new Float3(i, 0, 0), new Float3(0, 1, 0),
                new Float2(0, 0), 0xFFFFFFFF, new Float3(1, 0, 0)));
        }

        // 12 indices: level 0 takes 0..5, level 1 takes 6..9, level 2 takes 10..11.
        mesh.Indices.Resize(12);
        for (uint i = 0; i < 12; i++)
        {
            mesh.Indices.Set(i, i % 8);
        }

        mesh.SubMeshes.Add(new SubMesh(0, 3, 0, PrimitiveType.Triangles));
        mesh.SubMeshes.Add(new SubMesh(3, 3, 1, PrimitiveType.Triangles));

        mesh.LodCount = 3;
        mesh.LodCoverage.Add(1.0f);
        mesh.LodCoverage.Add(0.5f);
        mesh.LodCoverage.Add(0.25f);

        // Level 1, both submeshes, then level 2.
        mesh.LodSubMeshes.Add(new SubMesh(6, 2, 0, PrimitiveType.Triangles));
        mesh.LodSubMeshes.Add(new SubMesh(8, 2, 1, PrimitiveType.Triangles));
        mesh.LodSubMeshes.Add(new SubMesh(10, 1, 0, PrimitiveType.Triangles));
        mesh.LodSubMeshes.Add(new SubMesh(11, 1, 1, PrimitiveType.Triangles));
        return mesh;
    }

    /// Two vertices, three indices and one submesh: the well formed level 0 each malformed LOD
    /// table below hangs off.
    private static StaticMeshSource OneSubmesh()
    {
        StaticMeshSource source = new StaticMeshSource();
        for (int i = 0; i < 2 * Marshal.SizeOf<StaticMeshVertex>(); i++)
        {
            source.VertexBlob.Add(0);
        }

        source.IndexData.Add(0);
        source.IndexData.Add(1);
        source.IndexData.Add(0);
        source.SubStart.Add(0);
        source.SubCount.Add(3);
        source.SubMaterial.Add(0);
        source.SubPrimitive.Add(0);
        return source;
    }
}
