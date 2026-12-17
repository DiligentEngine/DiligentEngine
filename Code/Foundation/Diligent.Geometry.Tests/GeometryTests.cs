using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Geometry.Tests;

/// The runtime mesh format: the stream layouts, the index buffer, the geometry operations, and the
/// design point the whole thing turns on, which is that a SkinnedMesh IS a StaticMesh and its
/// static stream is usable anywhere one is expected.
public class GeometryTests
{
    /// These sizes are a contract with the shader, not an implementation detail. The runtime is
    /// free to reorder a struct's fields for packing, so without the sequential layout this is
    /// exactly the kind of thing that changes silently under an unrelated edit and shows up as
    /// garbage geometry.
    [Fact]
    public void TheStreamLayoutsAreTheSizesTheGpuExpects()
    {
        int vertexSize = Marshal.SizeOf<StaticMeshVertex>();
        int skinningSize = Marshal.SizeOf<VertexSkinning>();
        Assert.True(vertexSize == 52,
            string.Create(CultureInfo.InvariantCulture, $"static vertex is {vertexSize}"));
        Assert.True(skinningSize == 24,
            string.Create(CultureInfo.InvariantCulture, $"skinning is {skinningSize}"));
        Assert.Equal(52u, StaticMesh.VertexStride);
        Assert.Equal(24u, SkinnedMesh.SkinningStride);

        // Packed, not SIMD aligned. C# has no alignof, so the alignment is MEASURED: a byte
        // followed by the struct puts it at the struct's alignment, which is 4 for a stream of
        // floats and would be 16 for a SIMD aligned one.
        Assert.Equal(4, (int)Marshal.OffsetOf<VertexAlignProbe>(nameof(VertexAlignProbe.Value)));
        Assert.Equal(4, (int)Marshal.OffsetOf<SkinAlignProbe>(nameof(SkinAlignProbe.Value)));
    }

    /// The fields are where the layout says they are. Sizes alone would still pass if two same
    /// sized fields swapped places, which is precisely what reordering would do.
    [Fact]
    public void TheVertexFieldsSitAtTheDeclaredOffsets()
    {
        Assert.Equal(0, (int)Marshal.OffsetOf<StaticMeshVertex>(nameof(StaticMeshVertex.Position)));
        Assert.Equal(12, (int)Marshal.OffsetOf<StaticMeshVertex>(nameof(StaticMeshVertex.Normal)));
        Assert.Equal(24,
            (int)Marshal.OffsetOf<StaticMeshVertex>(nameof(StaticMeshVertex.TexCoord)));
        Assert.Equal(32, (int)Marshal.OffsetOf<StaticMeshVertex>(nameof(StaticMeshVertex.Color)));
        Assert.Equal(36, (int)Marshal.OffsetOf<StaticMeshVertex>(nameof(StaticMeshVertex.Tangent)));

        Assert.Equal(0, (int)Marshal.OffsetOf<VertexSkinning>(nameof(VertexSkinning.Joints)));
        Assert.Equal(8, (int)Marshal.OffsetOf<VertexSkinning>(nameof(VertexSkinning.Weights)));
    }

    [Fact]
    public void TheIndexBufferStoresAtItsFormatWidth()
    {
        IndexBuffer narrow = new IndexBuffer(IndexBuffer.Format.U16);
        Assert.Equal(2u, narrow.IndexSize);
        narrow.Resize(3);
        narrow.AddTriangle(0, 1, 2);
        Assert.Equal(3u, narrow.Count);
        Assert.Equal(0u, narrow.Get(0));
        Assert.Equal(2u, narrow.Get(2));
        Assert.Equal(6u, narrow.DataSize);
        Assert.False(narrow.RawData.IsEmpty);

        IndexBuffer wide = new IndexBuffer(IndexBuffer.Format.U32);
        Assert.Equal(4u, wide.IndexSize);
        wide.Resize(2);

        // Beyond what 16 bits can hold.
        wide.Set(0, 70000);
        Assert.Equal(70000u, wide.Get(0));
    }

    /// Out of range access is dropped rather than trapping, and an empty buffer hands back an
    /// empty span rather than a window onto nothing. A malformed mesh should render wrong, not
    /// take the process down.
    [Fact]
    public void TheIndexBufferIsSafeAtItsEdges()
    {
        IndexBuffer indices = new IndexBuffer(IndexBuffer.Format.U32);

        // Empty means nothing to hand out, and reading nothing reads zero.
        Assert.True(indices.RawData.IsEmpty);
        Assert.Equal(0u, indices.Get(0));

        // No storage yet, so this goes nowhere.
        indices.Set(0, 5);
        Assert.Equal(0u, indices.Count);

        indices.Resize(2);

        // One more than there is room for.
        indices.AddTriangle(1, 2, 3);
        Assert.Equal(1u, indices.Get(0));
        Assert.Equal(2u, indices.Get(1));

        // The third had nowhere to go, and the count did not grow to fit it.
        Assert.Equal(0u, indices.Get(2));
        Assert.Equal(2u, indices.Count);

        indices.Clear();
        Assert.Equal(0u, indices.Count);
        Assert.True(indices.RawData.IsEmpty);
    }

    /// Resize rewinds the append cursor, which is what lets a builder size the buffer once and
    /// then stream into it.
    [Fact]
    public void ResizeRewindsTheAppendCursor()
    {
        IndexBuffer indices = new IndexBuffer(IndexBuffer.Format.U32);
        indices.Resize(3);
        indices.AddTriangle(7, 8, 9);
        Assert.Equal(7u, indices.Get(0));

        indices.Resize(3);
        indices.AddTriangle(1, 2, 3);

        // The second fill started from the beginning.
        Assert.Equal(1u, indices.Get(0));
        Assert.Equal(3u, indices.Get(2));
    }

    [Fact]
    public void AQuadGetsNormalsTangentsAndBounds()
    {
        StaticMesh mesh = Primitives.Quad(2.0f, 2.0f);

        Assert.Equal(4u, mesh.VertexCount);
        Assert.Equal(6u, mesh.IndexCount);
        Assert.Single(mesh.SubMeshes);

        mesh.GenerateNormals();
        foreach (StaticMeshVertex vertex in mesh.Vertices)
        {
            // The quad faces +Z, the tangent xyz is unit length, and the handedness is plus or
            // minus one.
            Assert.True(Near(vertex.Normal.Z, 1.0f));
            Float3 tangent = new Float3(vertex.Tangent.X, vertex.Tangent.Y, vertex.Tangent.Z);
            Assert.True(Near(LengthSquared(tangent), 1.0f));
            Assert.True(Near(Abs(vertex.Tangent.W), 1.0f));
        }

        _ = mesh.CalculateBounds();
        Assert.True(Near(mesh.Bounds.Min.X, -1.0f));
        Assert.True(Near(mesh.Bounds.Max.Y, 1.0f));
        Assert.Equal(4u * 52u, mesh.VertexDataSize);
        Assert.False(mesh.VertexData.IsEmpty);
    }

    /// The substitutability the class hierarchy exists for: a skinned mesh handed to something
    /// expecting a static one works, and that something can still discover and reach the skinning
    /// stream without knowing the concrete type.
    [Fact]
    public void ASkinnedMeshIsUsableWhereAStaticOneIsExpected()
    {
        SkinnedMesh skinned = new SkinnedMesh
        {
            SkeletonIndex = 3,
        };

        skinned.Vertices.Add(new StaticMeshVertex(new Float3(0, 0, 0), new Float3(0, 1, 0),
            new Float2(0, 0), 0xFFFFFFFF, new Float3(1, 0, 0)));
        skinned.Vertices.Add(new StaticMeshVertex(new Float3(1, 0, 0), new Float3(0, 1, 0),
            new Float2(1, 0), 0xFFFFFFFF, new Float3(1, 0, 0)));
        skinned.Vertices.Add(new StaticMeshVertex(new Float3(0, 1, 0), new Float3(0, 1, 0),
            new Float2(0, 1), 0xFFFFFFFF, new Float3(1, 0, 0)));

        VertexSkinning influence = VertexSkinning.Create();
        influence.Joints[0] = 2;
        influence.Weights = new Float4(1, 0, 0, 0);
        for (int i = 0; i < 3; i++)
        {
            skinned.Skinning.Add(influence);
        }

        // Held as the base type, which is how a renderer holds it.
        StaticMesh asStatic = skinned;
        _ = asStatic.CalculateBounds();
        Assert.Equal(3u, asStatic.VertexCount);
        Assert.True(Near(asStatic.Bounds.Max.X, 1.0f));

        // It can say what it really is.
        Assert.True(asStatic.IsSkinned);
        Assert.Equal(3, asStatic.SkinningStream.Length);
        Assert.Equal(2, asStatic.SkinningStream[0].Joints[0]);

        SkinnedMesh? down = asStatic as SkinnedMesh;
        Assert.NotNull(down);
        Assert.Equal(3, down.SkeletonIndex);
        Assert.Equal(3u * 24u, down.SkinningDataSize);

        StaticMesh plain = new StaticMesh();
        Assert.False(plain.IsSkinned);
        Assert.Equal(0, plain.SkinningStream.Length);
        Assert.Null(plain as SkinnedMesh);
    }

    /// Every mesh gets its own id. A renderer caches GPU geometry against this, and never against
    /// the reference: a reloaded mesh can land where one has just been collected and silently
    /// inherit the dead one's buffers.
    [Fact]
    public void EveryMeshGetsItsOwnId()
    {
        StaticMesh first = new StaticMesh();
        StaticMesh second = new StaticMesh();
        SkinnedMesh skinned = new SkinnedMesh();

        Assert.NotEqual(second.Uid, first.Uid);
        Assert.NotEqual(skinned.Uid, second.Uid);
        Assert.NotEqual(skinned.Uid, first.Uid);
    }

    [Fact]
    public void TheCubeSphereAndPlaneAreWellFormed()
    {
        StaticMesh cube = Primitives.Cube(2.0f);

        // Four vertices per face, so the normals stay hard.
        Assert.Equal(24u, cube.VertexCount);
        Assert.Equal(36u, cube.IndexCount);
        Assert.True(Near(cube.Bounds.Min.X, -1.0f));
        Assert.True(Near(cube.Bounds.Max.Z, 1.0f));

        StaticMesh sphere = Primitives.Sphere(1.0f, 16, 8);

        // One triangle a segment in each ring at a pole, two in the others.
        Assert.Equal(16u * 7u * 6u, sphere.IndexCount);
        foreach (StaticMeshVertex vertex in sphere.Vertices)
        {
            // Every point sits on the radius.
            Assert.True(Near(Length(vertex.Position), 1.0f, 0.01f));
        }

        StaticMesh plane = Primitives.Plane(4.0f, 4.0f, 2, 2);

        // Three by three grid of corners.
        Assert.Equal(9u, plane.VertexCount);
        Assert.Equal(2u * 2u * 6u, plane.IndexCount);
    }

    [Fact]
    public void TheCylinderConeAndTorusAreWellFormed()
    {
        StaticMesh cylinder = Primitives.Cylinder(0.5f, 2.0f, 16);
        Assert.Equal((uint)(1 + 16 + 1 + 16 + ((16 + 1) * 2)), cylinder.VertexCount);
        Assert.Equal((uint)((16 * 3 * 2) + (16 * 6)), cylinder.IndexCount);
        Assert.True(Near(cylinder.Bounds.Min.Y, -1.0f));
        Assert.True(Near(cylinder.Bounds.Max.Y, 1.0f));
        Assert.True(Near(cylinder.Bounds.Max.X, 0.5f));
        foreach (StaticMeshVertex vertex in cylinder.Vertices)
        {
            float radial = Length(new Float3(vertex.Position.X, 0.0f, vertex.Position.Z));

            // Nothing outside the wall radius, and every vertex is on a cap plane.
            Assert.True(radial < 0.5f + 0.001f);
            Assert.True(Near(Abs(vertex.Position.Y), 1.0f));
        }

        StaticMesh cone = Primitives.Cone(0.5f, 1.0f, 16);
        Assert.Equal((uint)(1 + 16 + 1 + 16), cone.VertexCount);
        Assert.Equal(16u * 6u, cone.IndexCount);
        Assert.True(Near(cone.Bounds.Max.Y, 0.5f));
        Assert.True(Near(cone.Bounds.Min.Y, -0.5f));

        StaticMesh torus = Primitives.Torus(1.0f, 0.25f, 16, 8);
        Assert.Equal((uint)((16 + 1) * (8 + 1)), torus.VertexCount);
        Assert.Equal(16u * 8u * 6u, torus.IndexCount);
        foreach (StaticMeshVertex vertex in torus.Vertices)
        {
            Float3 onRing = Normalized(new Float3(vertex.Position.X, 0.0f, vertex.Position.Z));

            // Every point is a tube radius from its ring centre.
            Assert.True(Near(Length(vertex.Position - (onRing * 1.0f)), 0.25f, 0.01f));
        }
    }

    /// A degenerate parameter is clamped to something buildable rather than producing an empty or
    /// malformed mesh: a primitive is often a placeholder, and a placeholder that crashes is worse
    /// than a coarse one.
    [Fact]
    public void DegenerateSegmentCountsAreClampedNotHonoured()
    {
        StaticMesh sphere = Primitives.Sphere(1.0f, 0, 0);

        // Clamped to three segments and two rings.
        Assert.Equal(3u * 1u * 6u, sphere.IndexCount);

        StaticMesh cylinder = Primitives.Cylinder(0.5f, 1.0f, 1);
        Assert.True(cylinder.VertexCount > 0);
        Assert.Equal((uint)((3 * 3 * 2) + (3 * 6)), cylinder.IndexCount);

        StaticMesh plane = Primitives.Plane(1.0f, 1.0f, 0, 0);

        // Clamped to a single quad.
        Assert.Equal(4u, plane.VertexCount);
        Assert.Equal(6u, plane.IndexCount);
    }

    [Fact]
    public void ClearForReloadEmptiesBothStreamsInPlace()
    {
        SkinnedMesh mesh = new SkinnedMesh();
        ulong uid = mesh.Uid;
        mesh.Vertices.Add(StaticMeshVertex.Create());
        mesh.Skinning.Add(VertexSkinning.Create());
        mesh.SkeletonIndex = 5;
        mesh.Name = "before";

        mesh.ClearForReload();

        Assert.Equal(0u, mesh.VertexCount);
        Assert.Equal(0, mesh.SkinningStream.Length);
        Assert.Equal(-1, mesh.SkeletonIndex);
        Assert.Empty(mesh.Name);
        Assert.Equal(1u, mesh.LodCount);

        // In place is the whole point: the object outside references point at is the same object,
        // so a GPU cache keyed on the id still finds it.
        Assert.Equal(uid, mesh.Uid);
    }

    /// Mirrored UVs flip the handedness. Without it, a normal map lights the mirrored half of a
    /// model inside out, which is a subtle enough artefact to ship by accident.
    [Fact]
    public void MirroredUvsProduceNegativeHandedness()
    {
        StaticMesh mesh = new StaticMesh();
        mesh.Indices.Resize(6);

        AddTriangle(mesh, 0.0f, false);
        AddTriangle(mesh, 2.0f, true);
        mesh.SubMeshes.Add(new SubMesh(0, 6, 0, PrimitiveType.Triangles));

        mesh.GenerateTangents();

        for (int i = 0; i < 3; i++)
        {
            Assert.True(mesh.Vertices[i].Tangent.W == 1.0f, string.Create(
                CultureInfo.InvariantCulture, $"vertex {i} should be right handed"));
        }

        for (int i = 3; i < 6; i++)
        {
            Assert.True(mesh.Vertices[i].Tangent.W == -1.0f, string.Create(
                CultureInfo.InvariantCulture, $"vertex {i} should be left handed"));
        }

        // And the mirrored tangent genuinely points the other way.
        Assert.True(Near(mesh.Vertices[0].Tangent.X, 1.0f));
        Assert.True(Near(mesh.Vertices[3].Tangent.X, -1.0f));
    }

    /// Normals are smoothed across shared vertices, so a shared vertex ends up with the average of
    /// the faces meeting there rather than the last one written.
    [Fact]
    public void NormalsAreSmoothedAcrossSharedVertices()
    {
        StaticMesh mesh = new StaticMesh();

        // Two triangles meeting along an edge, folded 90 degrees about it.
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(0, 0, 0), Float3.Zero, new Float2(0, 0),
            0xFFFFFFFF, new Float3(1, 0, 0)));
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(1, 0, 0), Float3.Zero, new Float2(1, 0),
            0xFFFFFFFF, new Float3(1, 0, 0)));
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(0, 1, 0), Float3.Zero, new Float2(0, 1),
            0xFFFFFFFF, new Float3(1, 0, 0)));
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(0, 0, 1), Float3.Zero, new Float2(1, 1),
            0xFFFFFFFF, new Float3(1, 0, 0)));
        mesh.Indices.Resize(6);
        mesh.Indices.AddTriangle(0, 1, 2);
        mesh.Indices.AddTriangle(0, 3, 1);

        mesh.GenerateNormals();

        foreach (StaticMeshVertex vertex in mesh.Vertices)
        {
            // Every normal comes out unit length.
            Assert.True(Near(LengthSquared(vertex.Normal), 1.0f));
        }

        // Vertices 0 and 1 are on the shared edge, so they average both faces and end up pointing
        // between them; 2 and 3 belong to one face each.
        Float3 shared = mesh.Vertices[0].Normal;
        Float3 single = mesh.Vertices[2].Normal;

        // A shared vertex is not just the last face written, and it leans towards both faces.
        Assert.False(NearlyEqual(shared, single));
        Assert.True(shared.Y > 0.0f);
        Assert.True(shared.Z > 0.0f);
    }

    /// A mesh with no indices is treated as sequential triples, which is what an unindexed import
    /// produces.
    [Fact]
    public void AnUnindexedMeshIsTreatedAsSequentialTriangles()
    {
        StaticMesh mesh = new StaticMesh();
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(0, 0, 0), new Float3(0, 0, 1),
            new Float2(0, 0), 0xFFFFFFFF, new Float3(1, 0, 0)));
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(1, 0, 0), new Float3(0, 0, 1),
            new Float2(1, 0), 0xFFFFFFFF, new Float3(1, 0, 0)));
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(0, 1, 0), new Float3(0, 0, 1),
            new Float2(0, 1), 0xFFFFFFFF, new Float3(1, 0, 0)));
        Assert.Equal(0u, mesh.IndexCount);

        mesh.GenerateTangents();
        foreach (StaticMeshVertex vertex in mesh.Vertices)
        {
            Float3 tangent = new Float3(vertex.Tangent.X, vertex.Tangent.Y, vertex.Tangent.Z);

            // The triangle was found without indices.
            Assert.True(Near(LengthSquared(tangent), 1.0f));
        }
    }

    /// The tangent is orthogonalised against the normal. A raw UV derived tangent is not
    /// perpendicular to it in general, and a TBN built from a skewed basis lights a normal map
    /// subtly wrong everywhere rather than obviously wrong somewhere.
    [Fact]
    public void TangentsAreOrthogonalToTheirNormal()
    {
        StaticMesh mesh = new StaticMesh();

        // A triangle in the XZ plane, but with normals leaned into X so the UV derived tangent,
        // which runs along X, is nowhere near perpendicular to them.
        Float3 leaned = Normalized(new Float3(1, 1, 0));
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(0, 0, 0), leaned, new Float2(0, 0),
            0xFFFFFFFF, new Float3(1, 0, 0)));
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(1, 0, 0), leaned, new Float2(1, 0),
            0xFFFFFFFF, new Float3(1, 0, 0)));
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(0, 0, 1), leaned, new Float2(0, 1),
            0xFFFFFFFF, new Float3(1, 0, 0)));
        mesh.Indices.Resize(3);
        mesh.Indices.AddTriangle(0, 1, 2);

        mesh.GenerateTangents();

        foreach (StaticMeshVertex vertex in mesh.Vertices)
        {
            Float3 tangent = new Float3(vertex.Tangent.X, vertex.Tangent.Y, vertex.Tangent.Z);

            // Still unit length.
            Assert.True(Near(LengthSquared(tangent), 1.0f));
            Assert.True(Near(Dot(tangent, vertex.Normal), 0.0f), string.Create(
                CultureInfo.InvariantCulture,
                $"tangent is not perpendicular to the normal: {Dot(tangent, vertex.Normal)}"));
        }
    }

    /// Every sphere triangle winds counter clockwise seen from OUTSIDE, so its geometric face
    /// normal points away from the centre, and has an area: the rings at the poles have one triangle
    /// a segment, not a second one collapsed onto the pole.
    ///
    /// Worth testing directly because getting it backwards is invisible in every other
    /// measurement: the vertices are still on the radius, the counts are still right, and the only
    /// symptom is that back face culling hides the entire shell.
    [Fact]
    public void SphereTrianglesFaceOutward()
    {
        StaticMesh sphere = Primitives.Sphere(1.0f, 12, 6);

        uint triangles = sphere.IndexCount / 3;
        Assert.True(triangles > 0);

        for (uint t = 0; t < triangles; t++)
        {
            Float3 p0 = sphere.Vertices[(int)sphere.Indices.Get((t * 3) + 0)].Position;
            Float3 p1 = sphere.Vertices[(int)sphere.Indices.Get((t * 3) + 1)].Position;
            Float3 p2 = sphere.Vertices[(int)sphere.Indices.Get((t * 3) + 2)].Position;

            Float3 faceNormal = Cross(p1 - p0, p2 - p0);
            Float3 centroid = (p0 + p1 + p2) * (1.0f / 3.0f);

            Assert.True(LengthSquared(faceNormal) > 0.000001f, string.Create(
                CultureInfo.InvariantCulture,
                $"triangle {t} has no area"));
            Assert.True(Dot(faceNormal, centroid) > 0.0f, string.Create(
                CultureInfo.InvariantCulture,
                $"triangle {t} winds inward, so culling would hide it"));
        }
    }

    /// Across EVERY primitive: a triangle's winding agrees with the shading normals of its own
    /// vertices.
    ///
    /// This is the invariant the per shape winding rules add up to, and it holds without knowing
    /// anything about the shape. The sphere test above derives outwardness from the geometry
    /// instead, so the two do not share an assumption: if the normals and the winding were
    /// consistently wrong together, that one still catches it.
    [Fact]
    public void EveryPrimitiveWindsToAgreeWithItsNormals()
    {
        List<StaticMesh> meshes =
        [
            Primitives.Quad(2.0f, 2.0f),
            Primitives.Cube(2.0f),
            Primitives.Plane(4.0f, 4.0f, 3, 3),
            Primitives.Sphere(1.0f, 12, 6),
            Primitives.Cylinder(0.5f, 2.0f, 12),
            Primitives.Cone(0.5f, 1.0f, 12),
            Primitives.Torus(1.0f, 0.25f, 12, 8),
        ];

        foreach (StaticMesh mesh in meshes)
        {
            uint triangles = mesh.IndexCount / 3;
            Assert.True(triangles > 0);

            for (uint t = 0; t < triangles; t++)
            {
                uint i0 = mesh.Indices.Get((t * 3) + 0);
                uint i1 = mesh.Indices.Get((t * 3) + 1);
                uint i2 = mesh.Indices.Get((t * 3) + 2);
                Float3 p0 = mesh.Vertices[(int)i0].Position;
                Float3 p1 = mesh.Vertices[(int)i1].Position;
                Float3 p2 = mesh.Vertices[(int)i2].Position;

                Float3 faceNormal = Cross(p1 - p0, p2 - p0);

                // A pole or seam triangle can be degenerate, and a degenerate triangle has no
                // winding to be wrong about.
                if (LengthSquared(faceNormal) <= 0.000001f)
                {
                    continue;
                }

                Float3 shading = mesh.Vertices[(int)i0].Normal + mesh.Vertices[(int)i1].Normal
                    + mesh.Vertices[(int)i2].Normal;
                Assert.True(Dot(faceNormal, shading) > 0.0f, string.Create(
                    CultureInfo.InvariantCulture,
                    $"triangle {t} is wound against its own normals"));
            }
        }
    }

    [Fact]
    public void PackedColoursPutRedInTheLowByte()
    {
        Assert.Equal(0xFF0000FFu, StaticMesh.PackColor(new Float4(1, 0, 0, 1)));
        Assert.Equal(0xFF00FF00u, StaticMesh.PackColor(new Float4(0, 1, 0, 1)));
        Assert.Equal(0xFFFF0000u, StaticMesh.PackColor(new Float4(0, 0, 1, 1)));
        Assert.Equal(0xFFFFFFFFu, StaticMesh.PackColor(new Float4(1, 1, 1, 1)));

        // Out of range channels clamp rather than wrapping around to something unrelated.
        Assert.Equal(0xFF0000FFu, StaticMesh.PackColor(new Float4(2, -1, 0, 1)));
    }

    /// A skinned mesh's posed box follows its joints and holds every skinned vertex, where the
    /// bind pose box stays put.
    [Fact]
    public void PosedBoundsFollowTheJointsAndHoldEverySkinnedVertex()
    {
        // Three vertices along x: one moved by joint 0, one by joint 2, one shared half and half
        // (joint 1 moves nothing).
        SkinnedMesh mesh = new SkinnedMesh();
        for (int i = 0; i < 3; i++)
        {
            mesh.Vertices.Add(new StaticMeshVertex(new Float3(i - 1.0f, 0, 0),
                new Float3(0, 1, 0), new Float2(0, 0), 0xFFFFFFFF, new Float3(1, 0, 0)));
        }

        VertexSkinning left = VertexSkinning.Create();
        VertexSkinning middle = VertexSkinning.Create();
        middle.Joints[1] = 2;
        middle.Weights = new Float4(0.5f, 0.5f, 0, 0);
        VertexSkinning right = VertexSkinning.Create();
        right.Joints[0] = 2;
        mesh.Skinning.Add(left);
        mesh.Skinning.Add(middle);
        mesh.Skinning.Add(right);
        _ = mesh.CalculateBounds();
        mesh.CalculateJointBounds();
        Assert.Equal(3, mesh.JointBounds.Count);
        Assert.True(Near(mesh.JointBounds[0].Max.X, 0.0f));

        // Joint 1 moves nothing.
        Assert.False(mesh.JointBounds[1].IsValid());
        Assert.True(Near(mesh.JointBounds[2].Min.X, 0.0f));

        // Joint 2 raised ten up: the box reaches it, where the bind pose box stays at y 0.
        Float4x4[] palette =
        [
            Float4x4.Identity(),
            Float4x4.Identity(),
            Float4x4.Translation(new Float3(0, 10, 0)),
        ];

        Assert.True(mesh.PosedBounds(palette, out AABB posed));
        Assert.True(Near(posed.Max.Y, 10.0f));
        Assert.True(Near(posed.Min.Y, 0.0f));
        Assert.True(Near(posed.Min.X, -1.0f));
        Assert.True(Near(posed.Max.X, 1.0f));
        Assert.True(Near(mesh.Bounds.Max.Y, 0.0f));

        // Every vertex, skinned as the shader does, lies in the box (the shared one at y 5).
        for (int i = 0; i < mesh.Vertices.Count; i++)
        {
            VertexSkinning skin = mesh.Skinning[i];
            Float3 skinned = new Float3(0, 0, 0);
            for (int k = 0; k < 4; k++)
            {
                skinned += TransformPoint(mesh.Vertices[i].Position, palette[skin.Joints[k]])
                    * skin.Weights[k];
            }

            Assert.True(posed.Contains(skinned), string.Create(CultureInfo.InvariantCulture,
                $"vertex {i} is outside the posed box"));
        }

        // A palette shorter than the joints cannot bound the pose; a static mesh never can.
        Assert.False(mesh.PosedBounds(palette.AsSpan(0, 2), out _));
        StaticMesh plain = new StaticMesh();
        Assert.False(plain.PosedBounds(palette, out _));

        // Streams of different lengths give no joint bounds.
        mesh.Skinning.RemoveAt(mesh.Skinning.Count - 1);
        mesh.CalculateJointBounds();
        Assert.Empty(mesh.JointBounds);
    }

    internal static bool Near(float a, float b, float epsilon = 0.001f) => Abs(a - b) <= epsilon;

    private static void AddTriangle(StaticMesh mesh, float xBase, bool mirrored)
    {
        uint start = mesh.VertexCount;
        float u0 = mirrored ? 1.0f : 0.0f;
        float u1 = mirrored ? 0.0f : 1.0f;
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(xBase, 0, 0), new Float3(0, 0, 1),
            new Float2(u0, 0), 0xFFFFFFFF, new Float3(1, 0, 0)));
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(xBase + 1.0f, 0, 0),
            new Float3(0, 0, 1), new Float2(u1, 0), 0xFFFFFFFF, new Float3(1, 0, 0)));
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(xBase, 1, 0), new Float3(0, 0, 1),
            new Float2(u0, 1), 0xFFFFFFFF, new Float3(1, 0, 0)));
        mesh.Indices.AddTriangle(start, start + 1, start + 2);
    }

    /// A byte then the struct: the offset of Value IS the struct's alignment requirement, which is
    /// how the packing assertion is measured without an alignof operator.
    [StructLayout(LayoutKind.Sequential)]
    private struct VertexAlignProbe
    {
        public byte Pad;
        public StaticMeshVertex Value;
    }

    /// <inheritdoc cref="VertexAlignProbe"/>
    [StructLayout(LayoutKind.Sequential)]
    private struct SkinAlignProbe
    {
        public byte Pad;
        public VertexSkinning Value;
    }
}
