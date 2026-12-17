using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.Geometry;

/// Procedural primitive meshes, for debug shapes, placeholders and tests.
///
/// Each returns a fully formed StaticMesh: static stream, 32 bit indices, one submesh, generated
/// tangents and bounds. The Beef said THE CALLER OWNS what comes back and deletes it; here the
/// collector does, so a caller simply drops it.
public static class Primitives
{
    private const uint White = 0xFFFFFFFF;

    /// A quad in the XY plane facing +Z, two triangles.
    public static StaticMesh Quad(float width = 1.0f, float height = 1.0f)
    {
        StaticMesh mesh = new StaticMesh();
        float hw = width * 0.5f;
        float hh = height * 0.5f;

        mesh.Vertices.Add(new StaticMeshVertex(new Float3(-hw, -hh, 0), new Float3(0, 0, 1),
            new Float2(0, 1), White, new Float3(1, 0, 0)));
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(hw, -hh, 0), new Float3(0, 0, 1),
            new Float2(1, 1), White, new Float3(1, 0, 0)));
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(hw, hh, 0), new Float3(0, 0, 1),
            new Float2(1, 0), White, new Float3(1, 0, 0)));
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(-hw, hh, 0), new Float3(0, 0, 1),
            new Float2(0, 0), White, new Float3(1, 0, 0)));

        mesh.Indices.Resize(6);
        foreach (uint i in (uint[])[0, 1, 2, 0, 2, 3])
        {
            mesh.Indices.Add(i);
        }

        Finish(mesh);
        return mesh;
    }

    /// An axis aligned cube of edge size, 24 vertices so each face keeps a hard normal.
    public static StaticMesh Cube(float size = 1.0f)
    {
        StaticMesh mesh = new StaticMesh();
        float h = size * 0.5f;

        // 6 faces x 2 triangles x 3 indices.
        mesh.Indices.Resize(36);
        AddFace(mesh, new Float3(-h, -h, h), new Float3(1, 0, 0), new Float3(0, 1, 0),
            new Float3(0, 0, 1), size);
        AddFace(mesh, new Float3(h, -h, -h), new Float3(-1, 0, 0), new Float3(0, 1, 0),
            new Float3(0, 0, -1), size);
        AddFace(mesh, new Float3(h, -h, h), new Float3(0, 0, -1), new Float3(0, 1, 0),
            new Float3(1, 0, 0), size);
        AddFace(mesh, new Float3(-h, -h, -h), new Float3(0, 0, 1), new Float3(0, 1, 0),
            new Float3(-1, 0, 0), size);
        AddFace(mesh, new Float3(-h, h, h), new Float3(1, 0, 0), new Float3(0, 0, -1),
            new Float3(0, 1, 0), size);
        AddFace(mesh, new Float3(-h, -h, -h), new Float3(1, 0, 0), new Float3(0, 0, 1),
            new Float3(0, -1, 0), size);

        Finish(mesh);
        return mesh;
    }

    /// A subdivided grid in the XZ plane.
    public static StaticMesh Plane(float width = 1.0f, float depth = 1.0f, uint xSegments = 1,
        uint zSegments = 1)
    {
        StaticMesh mesh = new StaticMesh();
        uint xs = (xSegments < 1) ? 1u : xSegments;
        uint zs = (zSegments < 1) ? 1u : zSegments;

        for (uint z = 0; z <= zs; z++)
        {
            for (uint x = 0; x <= xs; x++)
            {
                float u = (float)x / xs;
                float v = (float)z / zs;
                mesh.Vertices.Add(new StaticMeshVertex(
                    new Float3((u - 0.5f) * width, 0.0f, (v - 0.5f) * depth),
                    new Float3(0, 1, 0), new Float2(u, v), White, new Float3(1, 0, 0)));
            }
        }

        mesh.Indices.Resize(xs * zs * 6);
        uint rowStride = xs + 1;
        for (uint z = 0; z < zs; z++)
        {
            for (uint x = 0; x < xs; x++)
            {
                uint i0 = (z * rowStride) + x;
                uint i1 = i0 + 1;
                uint i2 = i0 + rowStride;
                uint i3 = i2 + 1;
                mesh.Indices.AddTriangle(i0, i2, i1);
                mesh.Indices.AddTriangle(i1, i2, i3);
            }
        }

        Finish(mesh);
        return mesh;
    }

    /// A UV sphere with segments longitudes and rings latitudes.
    public static StaticMesh Sphere(float radius = 0.5f, uint segments = 32, uint rings = 16)
    {
        StaticMesh mesh = new StaticMesh();
        uint seg = (segments < 3) ? 3u : segments;
        uint rng = (rings < 2) ? 2u : rings;

        for (uint r = 0; r <= rng; r++)
        {
            float v = (float)r / rng;

            // Pole to pole.
            float phi = v * Pi;
            float sinPhi = Sin(phi);
            float cosPhi = Cos(phi);
            for (uint s = 0; s <= seg; s++)
            {
                float u = (float)s / seg;
                float theta = u * TwoPi;
                Float3 n = new Float3(Cos(theta) * sinPhi, cosPhi, Sin(theta) * sinPhi);
                mesh.Vertices.Add(new StaticMeshVertex(n * radius, n, new Float2(u, v), White,
                    new Float3(1, 0, 0)));
            }
        }

        // Two triangles a quad, and one in the rings at the poles, where a quad's pole edge has no
        // length.
        mesh.Indices.Resize(seg * (rng - 1) * 6);
        uint sphereRowStride = seg + 1;
        for (uint r = 0; r < rng; r++)
        {
            for (uint s = 0; s < seg; s++)
            {
                uint i0 = (r * sphereRowStride) + s;
                uint i1 = i0 + 1;
                uint i2 = i0 + sphereRowStride;
                uint i3 = i2 + 1;

                // Counter clockwise seen from OUTSIDE. Getting the last two swapped reverses the
                // front face inward, and back face culling then hides the entire outer shell,
                // which is a confusing thing to debug from a screenshot.
                if (r != 0)
                {
                    mesh.Indices.AddTriangle(i0, i1, i2);
                }
                if (r != rng - 1)
                {
                    mesh.Indices.AddTriangle(i1, i3, i2);
                }
            }
        }

        Finish(mesh);
        return mesh;
    }

    /// A capped cylinder about the Y axis. The caps carry hard axial normals on their own vertex
    /// rings; the side wall carries radial normals with a duplicated seam column so the UVs run
    /// 0..1 without wrapping.
    public static StaticMesh Cylinder(float radius = 0.5f, float height = 1.0f,
        uint segments = 32)
    {
        StaticMesh mesh = new StaticMesh();
        uint seg = (segments < 3) ? 3u : segments;
        float hh = height * 0.5f;

        uint topCenter = mesh.VertexCount;
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(0, hh, 0), new Float3(0, 1, 0),
            new Float2(0.5f, 0.5f), White, new Float3(1, 0, 0)));
        uint topRing = mesh.VertexCount;
        for (uint i = 0; i < seg; i++)
        {
            float a = TwoPi * i / seg;
            float x = Cos(a) * radius;
            float z = Sin(a) * radius;
            mesh.Vertices.Add(new StaticMeshVertex(new Float3(x, hh, z), new Float3(0, 1, 0),
                new Float2((x / radius * 0.5f) + 0.5f, (z / radius * 0.5f) + 0.5f), White,
                new Float3(1, 0, 0)));
        }

        uint bottomCenter = mesh.VertexCount;
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(0, -hh, 0), new Float3(0, -1, 0),
            new Float2(0.5f, 0.5f), White, new Float3(1, 0, 0)));
        uint bottomRing = mesh.VertexCount;
        for (uint i = 0; i < seg; i++)
        {
            float a = TwoPi * i / seg;
            float x = Cos(a) * radius;
            float z = Sin(a) * radius;
            mesh.Vertices.Add(new StaticMeshVertex(new Float3(x, -hh, z), new Float3(0, -1, 0),
                new Float2((x / radius * 0.5f) + 0.5f, (z / radius * 0.5f) + 0.5f), White,
                new Float3(1, 0, 0)));
        }

        uint sideStart = mesh.VertexCount;
        for (uint i = 0; i <= seg; i++)
        {
            float u = (float)i / seg;
            float a = TwoPi * u;
            float x = Cos(a) * radius;
            float z = Sin(a) * radius;
            Float3 n = Normalized(new Float3(x, 0, z));
            mesh.Vertices.Add(new StaticMeshVertex(new Float3(x, hh, z), n, new Float2(u, 0),
                White, new Float3(1, 0, 0)));
            mesh.Vertices.Add(new StaticMeshVertex(new Float3(x, -hh, z), n, new Float2(u, 1),
                White, new Float3(1, 0, 0)));
        }

        mesh.Indices.Resize((seg * 3 * 2) + (seg * 6));

        // Top cap, counter clockwise from above.
        for (uint i = 0; i < seg; i++)
        {
            mesh.Indices.AddTriangle(topCenter, topRing + ((i + 1) % seg), topRing + i);
        }

        // Bottom cap, counter clockwise from below.
        for (uint i = 0; i < seg; i++)
        {
            mesh.Indices.AddTriangle(bottomCenter, bottomRing + i, bottomRing + ((i + 1) % seg));
        }

        for (uint i = 0; i < seg; i++)
        {
            uint topLeft = sideStart + (i * 2);
            uint bottomLeft = topLeft + 1;
            uint topRight = topLeft + 2;
            uint bottomRight = topRight + 1;
            mesh.Indices.AddTriangle(topLeft, topRight, bottomLeft);
            mesh.Indices.AddTriangle(topRight, bottomRight, bottomLeft);
        }

        Finish(mesh);
        return mesh;
    }

    /// A cone about the Y axis with its apex at +Y. The sides get slanted normals; the base gets
    /// its own flat normal ring.
    public static StaticMesh Cone(float radius = 0.5f, float height = 1.0f, uint segments = 32)
    {
        StaticMesh mesh = new StaticMesh();
        uint seg = (segments < 3) ? 3u : segments;
        float hh = height * 0.5f;

        mesh.Vertices.Add(new StaticMeshVertex(new Float3(0, hh, 0), new Float3(0, 1, 0),
            new Float2(0.5f, 0), White, new Float3(1, 0, 0)));
        for (uint i = 0; i < seg; i++)
        {
            float a = TwoPi * i / seg;
            float x = Cos(a) * radius;
            float z = Sin(a) * radius;
            Float3 n = Normalized(new Float3(x, radius, z));
            mesh.Vertices.Add(new StaticMeshVertex(new Float3(x, -hh, z), n,
                new Float2((float)i / seg, 1), White, new Float3(1, 0, 0)));
        }

        uint baseCenter = mesh.VertexCount;
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(0, -hh, 0), new Float3(0, -1, 0),
            new Float2(0.5f, 0.5f), White, new Float3(1, 0, 0)));
        for (uint i = 0; i < seg; i++)
        {
            float a = TwoPi * i / seg;
            float x = Cos(a) * radius;
            float z = Sin(a) * radius;
            mesh.Vertices.Add(new StaticMeshVertex(new Float3(x, -hh, z), new Float3(0, -1, 0),
                new Float2((x / radius * 0.5f) + 0.5f, (z / radius * 0.5f) + 0.5f), White,
                new Float3(1, 0, 0)));
        }

        mesh.Indices.Resize(seg * 6);

        // Sides.
        for (uint i = 0; i < seg; i++)
        {
            mesh.Indices.AddTriangle(0, 1 + ((i + 1) % seg), 1 + i);
        }

        // Base.
        for (uint i = 0; i < seg; i++)
        {
            mesh.Indices.AddTriangle(baseCenter, baseCenter + 1 + i,
                baseCenter + 1 + ((i + 1) % seg));
        }

        Finish(mesh);
        return mesh;
    }

    /// A torus about the Y axis, with the same outward winding as Sphere.
    public static StaticMesh Torus(float radius = 1.0f, float tubeRadius = 0.3f,
        uint segments = 32, uint tubeSegments = 16)
    {
        StaticMesh mesh = new StaticMesh();
        uint seg = (segments < 3) ? 3u : segments;
        uint tseg = (tubeSegments < 3) ? 3u : tubeSegments;

        for (uint i = 0; i <= seg; i++)
        {
            float u = (float)i / seg;
            float theta = u * TwoPi;
            float ct = Cos(theta);
            float st = Sin(theta);
            for (uint j = 0; j <= tseg; j++)
            {
                float v = (float)j / tseg;
                float phi = v * TwoPi;
                float cp = Cos(phi);
                float sp = Sin(phi);
                Float3 position = new Float3((radius + (tubeRadius * cp)) * ct, tubeRadius * sp,
                    (radius + (tubeRadius * cp)) * st);
                Float3 center = new Float3(radius * ct, 0, radius * st);
                mesh.Vertices.Add(new StaticMeshVertex(position, Normalized(position - center),
                    new Float2(u, v), White, new Float3(1, 0, 0)));
            }
        }

        mesh.Indices.Resize(seg * tseg * 6);
        uint rowStride = tseg + 1;
        for (uint i = 0; i < seg; i++)
        {
            for (uint j = 0; j < tseg; j++)
            {
                uint a = (i * rowStride) + j;
                uint b = a + 1;
                uint c = a + rowStride;
                uint d = c + 1;
                mesh.Indices.AddTriangle(a, b, c);
                mesh.Indices.AddTriangle(b, d, c);
            }
        }

        Finish(mesh);
        return mesh;
    }

    /// Adds a quad face, four vertices and two triangles, anchored at origin and spanning size
    /// along the unit edges. The caller sizes the index buffer first; these append through its
    /// cursor.
    private static void AddFace(StaticMesh mesh, Float3 origin, Float3 eu, Float3 ev, Float3 n,
        float size)
    {
        uint start = mesh.VertexCount;
        Float3 u = eu * size;
        Float3 v = ev * size;

        mesh.Vertices.Add(new StaticMeshVertex(origin, n, new Float2(0, 1), White,
            new Float3(1, 0, 0)));
        mesh.Vertices.Add(new StaticMeshVertex(origin + u, n, new Float2(1, 1), White,
            new Float3(1, 0, 0)));
        mesh.Vertices.Add(new StaticMeshVertex(origin + u + v, n, new Float2(1, 0), White,
            new Float3(1, 0, 0)));
        mesh.Vertices.Add(new StaticMeshVertex(origin + v, n, new Float2(0, 0), White,
            new Float3(1, 0, 0)));

        mesh.Indices.AddTriangle(start, start + 1, start + 2);
        mesh.Indices.AddTriangle(start, start + 2, start + 3);
    }

    private static void Finish(StaticMesh mesh)
    {
        mesh.GenerateTangents();
        _ = mesh.CalculateBounds();
        mesh.SubMeshes.Add(new SubMesh(0, (int)mesh.IndexCount, 0, PrimitiveType.Triangles));
    }
}
