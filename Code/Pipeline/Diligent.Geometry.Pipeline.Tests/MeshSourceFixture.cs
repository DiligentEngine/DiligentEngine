using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Geometry.Pipeline.Tests;

/// Mesh sources built by hand, and the comparisons the optimiser cases need.
///
/// Everything the pass does is a REORDER, so an assertion has to compare what cannot change, which
/// is the triangle set as POSITIONS: index values are free to be remapped, geometry and winding are
/// not.
internal static class MeshSourceFixture
{
    private static int Stride => Marshal.SizeOf<StaticMeshVertex>();

    /// A deliberately cache hostile grid: triangles emitted COLUMN major over a ROW major vertex
    /// layout, so consecutive triangles jump a whole row apart.
    ///
    /// The worst case the optimiser has to visibly improve, which a friendly fixture could not show.
    public static void HostileGrid(uint n, StaticMeshSource outSource)
    {
        uint side = n + 1;
        List<StaticMeshVertex> vertices = [];
        for (uint z = 0; z < side; z++)
        {
            for (uint x = 0; x < side; x++)
            {
                vertices.Add(new StaticMeshVertex
                {
                    Position = new Float3(x, 0.0f, z),
                    TexCoord = new Float2(x, z),
                });
            }
        }

        SetVertices(outSource, vertices);

        outSource.IndexData.Clear();
        for (uint x = 0; x < n; x++)
        {
            for (uint z = 0; z < n; z++)
            {
                uint a = (z * side) + x;
                uint b = (z * side) + x + 1;
                uint c = ((z + 1) * side) + x;
                uint d = ((z + 1) * side) + x + 1;
                outSource.IndexData.AddRange([a, c, b, b, c, d]);
            }
        }

        ClearSubmeshes(outSource);
        AddSubmesh(outSource, 0, outSource.IndexData.Count, 0, PrimitiveType.Triangles);
    }

    /// A two level fan over five shared vertices: three triangles at the base, one at the level,
    /// concatenated into the one index buffer.
    public static void TwoLevelFan(StaticMeshSource outSource)
    {
        List<StaticMeshVertex> vertices = [];
        for (uint i = 0; i < 5; i++)
        {
            vertices.Add(new StaticMeshVertex
            {
                Position = new Float3(i, i % 2, 0.0f),
            });
        }

        SetVertices(outSource, vertices);

        outSource.IndexData.Clear();
        outSource.IndexData.AddRange([0, 1, 2, 0, 2, 3, 0, 3, 4]);
        outSource.IndexData.AddRange([0, 1, 4]);

        ClearSubmeshes(outSource);
        AddSubmesh(outSource, 0, 9, 7, PrimitiveType.Triangles);

        outSource.LodCount = 2;
        outSource.LodStart.Clear();
        outSource.LodIndexCount.Clear();
        outSource.LodCoverage.Clear();
        outSource.LodStart.Add(9);
        outSource.LodIndexCount.Add(3);
        outSource.LodCoverage.Add(1.0f);
        outSource.LodCoverage.Add(0.25f);
    }

    public static void SetVertices(StaticMeshSource source, List<StaticMeshVertex> vertices)
    {
        source.VertexBlob.Clear();
        source.VertexBlob.AddRange(MemoryMarshal.AsBytes<StaticMeshVertex>(
            CollectionsMarshal.AsSpan(vertices)));
    }

    public static void SetSkinning(SkinnedMeshSource source, List<VertexSkinning> skinning)
    {
        source.SkinningBlob.Clear();
        source.SkinningBlob.AddRange(MemoryMarshal.AsBytes<VertexSkinning>(
            CollectionsMarshal.AsSpan(skinning)));
    }

    public static void ClearSubmeshes(StaticMeshSource source)
    {
        source.SubStart.Clear();
        source.SubCount.Clear();
        source.SubMaterial.Clear();
        source.SubPrimitive.Clear();
    }

    public static void AddSubmesh(StaticMeshSource source, int start, int count, int material,
        PrimitiveType primitive)
    {
        source.SubStart.Add(start);
        source.SubCount.Add(count);
        source.SubMaterial.Add(material);
        source.SubPrimitive.Add((byte)primitive);
    }

    public static Float3 PositionOf(StaticMeshSource source, uint index) =>
        MemoryMarshal.Cast<byte, StaticMeshVertex>(
            CollectionsMarshal.AsSpan(source.VertexBlob))[(int)index].Position;

    /// The triangles of a range as sorted position triples, each rotated so its smallest corner
    /// leads.
    ///
    /// Rotation PRESERVES winding, so two sets that compare equal describe the same surface facing
    /// the same way, whatever order the optimiser put them in.
    public static List<Float3[]> TriangleSet(StaticMeshSource source, int start, int count)
    {
        List<Float3[]> triangles = [];
        for (int i = 0; (i + 2) < count; i += 3)
        {
            Float3[] triangle =
            [
                PositionOf(source, source.IndexData[start + i]),
                PositionOf(source, source.IndexData[start + i + 1]),
                PositionOf(source, source.IndexData[start + i + 2]),
            ];
            while (Less(triangle[1], triangle[0]) || Less(triangle[2], triangle[0]))
            {
                Float3 first = triangle[0];
                triangle[0] = triangle[1];
                triangle[1] = triangle[2];
                triangle[2] = first;
            }

            triangles.Add(triangle);
        }

        triangles.Sort((l, r) =>
        {
            for (int c = 0; c < 3; c++)
            {
                if (l[c] != r[c])
                {
                    return Less(l[c], r[c]) ? -1 : 1;
                }
            }

            return 0;
        });
        return triangles;
    }

    /// The triangle set of one submesh.
    public static List<Float3[]> SubmeshTriangles(StaticMeshSource source, int submesh) =>
        TriangleSet(source, source.SubStart[submesh], source.SubCount[submesh]);

    public static bool SameTriangles(List<Float3[]> a, List<Float3[]> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            for (int c = 0; c < 3; c++)
            {
                if (a[i][c] != b[i][c])
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool Less(Float3 l, Float3 r)
    {
        if (l.X != r.X)
        {
            return l.X < r.X;
        }

        if (l.Y != r.Y)
        {
            return l.Y < r.Y;
        }

        return l.Z < r.Z;
    }
}
