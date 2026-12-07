using System;
using System.Globalization;
using Xunit;

namespace Diligent.Geometry.Tests;

/// The LOD chain. The selection path is exactly where malformed data arrives: a cooked mesh whose
/// LOD table does not match its submesh count has to render coarsely rather than index past the
/// end of an array.
public class MeshLodTests
{
    /// Level 0 IS SubMeshes, which is what lets every consumer written before LOD existed keep
    /// working untouched.
    [Fact]
    public void LevelZeroIsTheSubmeshList()
    {
        StaticMesh mesh = Build(2, 3);

        ReadOnlySpan<SubMesh> level0 = mesh.SubMeshesForLod(0);
        Assert.Equal(2, level0.Length);
        Assert.Equal(0, level0[0].StartIndex);
        Assert.Equal(10, level0[1].StartIndex);
    }

    [Fact]
    public void AOneLevelMeshAnswersLevelZeroForEveryRequest()
    {
        StaticMesh mesh = Build(2, 1);

        // A one level chain stores no extra levels.
        Assert.Empty(mesh.LodSubMeshes);
        for (uint lod = 0; lod < 4; lod++)
        {
            ReadOnlySpan<SubMesh> table = mesh.SubMeshesForLod(lod);
            Assert.Equal(2, table.Length);
            Assert.True(table[0].StartIndex == 0, string.Create(CultureInfo.InvariantCulture,
                $"lod {lod} fell back to level 0"));
        }
    }

    [Fact]
    public void EachLevelReturnsItsOwnSlice()
    {
        StaticMesh mesh = Build(2, 3);

        ReadOnlySpan<SubMesh> level1 = mesh.SubMeshesForLod(1);
        Assert.Equal(2, level1.Length);
        Assert.Equal(1000, level1[0].StartIndex);
        Assert.Equal(1010, level1[1].StartIndex);

        ReadOnlySpan<SubMesh> level2 = mesh.SubMeshesForLod(2);
        Assert.Equal(2, level2.Length);
        Assert.Equal(2000, level2[0].StartIndex);
        Assert.Equal(2010, level2[1].StartIndex);
    }

    /// A level past the end of the chain clamps to the coarsest one rather than reading past the
    /// table.
    [Fact]
    public void ALevelBeyondTheChainClampsToTheCoarsest()
    {
        StaticMesh mesh = Build(2, 3);

        int coarsestLength = mesh.SubMeshesForLod(2).Length;
        int coarsestStart = mesh.SubMeshesForLod(2)[0].StartIndex;
        for (uint lod = 3; lod < 8; lod++)
        {
            ReadOnlySpan<SubMesh> table = mesh.SubMeshesForLod(lod);
            Assert.Equal(coarsestLength, table.Length);
            Assert.True(table[0].StartIndex == coarsestStart,
                string.Create(CultureInfo.InvariantCulture, $"lod {lod} clamped"));
        }
    }

    /// A table that does not match the submesh count is malformed data, and malformed data renders
    /// at level 0 rather than slicing past the end of the list.
    [Fact]
    public void AMalformedTableFallsBackToLevelZero()
    {
        StaticMesh mesh = Build(2, 3);

        // LodCount claims three levels, so the table should hold 2 levels x 2 submeshes. Drop one
        // entry and the slice for level 2 no longer fits.
        mesh.LodSubMeshes.RemoveAt(mesh.LodSubMeshes.Count - 1);

        ReadOnlySpan<SubMesh> level2 = mesh.SubMeshesForLod(2);
        Assert.Equal(2, level2.Length);

        // Fell back to level 0 rather than running off the end.
        Assert.Equal(0, level2[0].StartIndex);
    }

    /// A mesh claiming LOD levels while having no submeshes at all has nothing to slice.
    [Fact]
    public void AMeshWithNoSubmeshesHasNothingToSelect()
    {
        StaticMesh mesh = new StaticMesh
        {
            LodCount = 3,
        };

        mesh.LodCoverage.Add(1.0f);
        mesh.LodCoverage.Add(0.5f);
        mesh.LodCoverage.Add(0.25f);

        for (uint lod = 0; lod < 4; lod++)
        {
            Assert.True(mesh.SubMeshesForLod(lod).Length == 0,
                string.Create(CultureInfo.InvariantCulture, $"lod {lod}"));
        }
    }

    /// Clearing for reload drops the chain back to a single level, so a reloaded mesh does not
    /// keep selecting against the table the previous contents left behind.
    [Fact]
    public void ClearForReloadDropsTheChain()
    {
        StaticMesh mesh = Build(2, 3);

        mesh.ClearForReload();

        Assert.Equal(1u, mesh.LodCount);
        Assert.Empty(mesh.LodSubMeshes);
        Assert.Empty(mesh.LodCoverage);
        Assert.Equal(0, mesh.SubMeshesForLod(2).Length);
    }

    /// Builds a mesh with submeshes submeshes at level 0 and levels LOD levels total.
    private static StaticMesh Build(int submeshes, uint levels)
    {
        StaticMesh mesh = new StaticMesh();
        for (int s = 0; s < submeshes; s++)
        {
            mesh.SubMeshes.Add(new SubMesh(s * 10, 10, s, PrimitiveType.Triangles));
        }

        mesh.LodCount = levels;
        mesh.LodCoverage.Add(1.0f);
        for (uint level = 1; level < levels; level++)
        {
            mesh.LodCoverage.Add(1.0f / (level + 1));
            for (int s = 0; s < submeshes; s++)
            {
                mesh.LodSubMeshes.Add(new SubMesh((int)(1000 * level) + (s * 10), 5, s,
                    PrimitiveType.Triangles));
            }
        }

        return mesh;
    }
}
