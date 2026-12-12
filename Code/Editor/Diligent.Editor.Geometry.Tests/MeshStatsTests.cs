using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core.IO;
using Diligent.Geometry;
using Xunit;
using static Diligent.Xml.Serialization.XmlFormat;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Geometry.Tests;

/// The mesh page's stat lines and its preview material preference.
///
/// THE BEEF ALSO HAD A CASE for a preferences file written before the page moved from Editor.Scene,
/// which its registration rescued with two type renames. Decision 5's clean break means no payload
/// of the Beef's reads here, so the renames are gone and so is the case.
public class MeshStatsTests
{
    [Fact]
    public void StatLinesReportCountsBoundsSkinningAndPerSubmeshRows()
    {
        StaticMesh cube = Primitives.Cube(2.0f);
        List<string> lines = [];
        MeshStats.Lines(cube, lines);

        Assert.True(lines.Count >= (6 + cube.SubMeshes.Count));
        Assert.True(HasPrefix(lines, "Name:"));
        Assert.True(HasPrefix(lines, "Vertices:"));
        Assert.True(HasPrefix(lines, "Indices:"));
        Assert.True(HasPrefix(lines, "Submeshes:"));
        Assert.True(HasPrefix(lines, "Bounds:"));
        Assert.True(HasPrefix(lines, "Skinned: no"));
        Assert.Contains("Bounds: 2.000 x 2.000 x 2.000", lines);

        int submeshRows = 0;
        foreach (string line in lines)
        {
            if (line.StartsWith("  [", StringComparison.Ordinal))
            {
                submeshRows++;
            }
        }

        Assert.Equal(cube.SubMeshes.Count, submeshRows);
        Assert.True(submeshRows >= 1);
    }

    [Fact]
    public void StatLineCountsMatchTheMeshGeometry()
    {
        StaticMesh sphere = Primitives.Sphere(0.5f, 16, 12);
        Assert.True(sphere.VertexCount > 0);
        Assert.True(sphere.IndexCount > 0);

        List<string> lines = [];
        MeshStats.Lines(sphere, lines);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture,
            $"Vertices: {sphere.VertexCount}"), lines);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture,
            $"Indices: {sphere.IndexCount}"), lines);
    }

    [Fact]
    public void StatLinesReportTheLodChain()
    {
        StaticMesh cube = Primitives.Cube(1.0f);
        cube.LodCount = 2;
        cube.LodSubMeshes.Add(new SubMesh(0, 12, 0, PrimitiveType.Triangles));
        cube.LodCoverage.Add(1.0f);
        cube.LodCoverage.Add(0.25f);

        List<string> lines = [];
        MeshStats.Lines(cube, lines);
        Assert.Contains("LOD levels: 2", lines);

        // Cube: 36 indices, 12 triangles; the second level's 12 indices, 4.
        Assert.Contains("  LOD 0: 12 triangles", lines);
        Assert.Contains("  LOD 1: 4 triangles  |  below 0.250 coverage", lines);

        // A one level mesh has no LOD section at all.
        StaticMesh plain = Primitives.Cube(1.0f);
        List<string> plainLines = [];
        MeshStats.Lines(plain, plainLines);
        Assert.False(HasPrefix(plainLines, "LOD"));
    }

    [Fact]
    public void AStatLineSplitsIntoItsNameAndValue()
    {
        MeshStats.Split("Vertices: 1200", out string name, out string value);
        Assert.Equal("Vertices", name);
        Assert.Equal("1200", value);

        MeshStats.Split("  [2] material 1  |  90 indices", out name, out value);
        Assert.Equal("Submesh 2", name);
        Assert.Equal("material 1  |  90 indices", value);

        MeshStats.Split("Cooked", out name, out value);
        Assert.Equal("Cooked", name);
        Assert.Equal(string.Empty, value);
    }

    [Fact]
    public void ThePreviewMaterialRoundTripsThroughTheSettingsStore()
    {
        GeometryEditorSerializables.Register();
        Guid meshA = new Guid(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2);
        Guid meshB = new Guid(3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 4);
        Guid mat = new Guid(5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 6);

        SettingsStore store = new SettingsStore();
        Assert.Equal(Guid.Empty, MeshPreviewPrefs.Load(store, meshA));
        Assert.True(MeshPreviewPrefs.Save(store, meshA, mat));
        Assert.True(MeshPreviewPrefs.Save(store, meshB, Guid.Empty));
        Assert.False(MeshPreviewPrefs.Save(store, Guid.Empty, mat));
        Assert.False(MeshPreviewPrefs.Save(null, meshA, mat));
        Assert.Equal(mat, MeshPreviewPrefs.Load(store, meshA));
        Assert.Equal(Guid.Empty, MeshPreviewPrefs.Load(store, meshB));

        // Back to the default updates in place.
        Assert.True(MeshPreviewPrefs.Save(store, meshA, Guid.Empty));
        Assert.Equal(2, store.Section<MeshPreviewSettings>().Prefs.Count);
        Assert.Equal(Guid.Empty, MeshPreviewPrefs.Load(store, meshA));
        Assert.True(MeshPreviewPrefs.Save(store, meshA, mat));

        Diligent.Core.Serialization.SerializerFactory factory = XmlSerializerFactory();
        MemoryStream buffer = new MemoryStream();
        Assert.True(store.Save(buffer, factory).IsOk);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        SettingsStore loaded = new SettingsStore();
        Assert.True(loaded.Load(buffer, factory).IsOk);
        Assert.Equal(mat, MeshPreviewPrefs.Load(loaded, meshA));
    }

    private static bool HasPrefix(List<string> lines, string prefix)
    {
        foreach (string line in lines)
        {
            if (line.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
