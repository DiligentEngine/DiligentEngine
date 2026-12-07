using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.Geometry;

/// The engine's runtime mesh: a static vertex stream, an index buffer, submeshes, bounds, and the
/// geometry operations that work purely on that stream.
///
/// Distinct from an imported model, which is a loaded FILE's representation. This is the
/// canonical, upload ready form the renderer and scene components consume.
public class StaticMesh
{
    private static long s_nextUid;

    /// Lives exactly as long as this mesh, so a cache can hold it weakly (Life) and learn the mesh
    /// is gone without the mesh having to know about the cache.
    private readonly StaticMeshLife m_life = new StaticMeshLife();

    private uint m_contentVersion;

    public string Name = string.Empty;
    public List<StaticMeshVertex> Vertices = [];
    public IndexBuffer Indices = new IndexBuffer(IndexBuffer.Format.U32);
    public List<SubMesh> SubMeshes = [];
    public AABB Bounds = AABB.Empty();

    /// The LOD chain. Level 0 IS SubMeshes, so every consumer written before LOD existed keeps
    /// working untouched. Coarser levels share the ONE vertex buffer and store their own index
    /// ranges inside the ONE index buffer, concatenated after level 0's.
    ///
    /// LodSubMeshes holds levels 1..LodCount-1 flattened as (lod - 1) * SubMeshes.Count +
    /// submesh. LodCoverage[l] is the normalised screen coverage threshold: level l is eligible
    /// while projected coverage is at least LodCoverage[l]. Index 0 is 1.0 by convention and
    /// unused by selection, since level 0 is the fallback when everything else is too coarse. A
    /// one level mesh has LodCount 1 and both lists empty.
    public uint LodCount = 1;
    public List<SubMesh> LodSubMeshes = [];
    public List<float> LodCoverage = [];

    /// Unique per OBJECT, and the key a renderer cache must use.
    ///
    /// Never key such a cache on the reference: a reloaded mesh can be allocated where one has
    /// just been collected, and the new mesh then silently inherits the dead one's GPU geometry.
    public ulong Uid { get; } = (ulong)Interlocked.Increment(ref s_nextUid);

    /// A weak reference that stops resolving when this mesh is collected.
    ///
    /// The Beef's WeakRef over a SharedObject needed Retain and Forget from whoever stored it;
    /// a C# WeakReference needs neither.
    public WeakReference<StaticMeshLife> Life => new WeakReference<StaticMeshLife>(m_life);

    /// Moves whenever the mesh's geometry is rebuilt in place (ContentChanged), so what a renderer
    /// uploaded from it knows to upload again.
    public uint ContentVersion => m_contentVersion;

    public uint VertexCount => (uint)Vertices.Count;

    public uint IndexCount => Indices.Count;

    public static uint VertexStride => (uint)Marshal.SizeOf<StaticMeshVertex>();

    /// The raw static stream for upload, empty when there are no vertices.
    ///
    /// The Beef handed back a `uint8*` over the list's buffer. A byte span is the same window with
    /// its length attached.
    public ReadOnlySpan<byte> VertexData =>
        MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(Vertices));

    public uint VertexDataSize => VertexCount * VertexStride;

    /// Whether this is really a skinned mesh, and its parallel stream if so.
    ///
    /// These exist so a consumer holding a StaticMesh can discover and bind the skinning stream
    /// without asking what type it is.
    public virtual bool IsSkinned => false;

    public virtual ReadOnlySpan<VertexSkinning> SkinningStream => default;

    protected uint TriangleCount =>
        (Indices.Count > 0) ? (Indices.Count / 3) : (VertexCount / 3);

    /// Packs a 0..1 colour to RGBA8 with R in the low byte, matching Unorm8x4.
    public static uint PackColor(Float4 c)
    {
        uint r = (uint)(Clamp(c.X, 0.0f, 1.0f) * 255.0f);
        uint g = (uint)(Clamp(c.Y, 0.0f, 1.0f) * 255.0f);
        uint b = (uint)(Clamp(c.Z, 0.0f, 1.0f) * 255.0f);
        uint a = (uint)(Clamp(c.W, 0.0f, 1.0f) * 255.0f);
        return r | (g << 8) | (b << 16) | (a << 24);
    }

    public static uint PackColor(Color32 c) =>
        c.R | ((uint)c.G << 8) | ((uint)c.B << 16) | ((uint)c.A << 24);

    /// The same maths over raw storage, for an importer holding vertex and index blobs before any
    /// mesh exists.
    public static void GenerateTangents(Span<StaticMeshVertex> vertices, ReadOnlySpan<uint> indices)
    {
        uint triangles = (uint)(indices.Length / 3);
        uint[] corners = indices.ToArray();
        GenerateTangentsImpl(vertices, triangles, (t, c) => corners[(int)((t * 3) + c)]);
    }

    /// Whoever rewrites the vertices, indices or submeshes of a live mesh calls this after.
    public void ContentChanged() => m_contentVersion++;

    /// The mesh's local box in the pose palette (one skinning matrix per joint) gives it, for
    /// culling a posed mesh. False when the mesh cannot tell (a static mesh, a skinned one without
    /// joint bounds), and posed is Bounds then.
    public virtual bool PosedBounds(ReadOnlySpan<Float4x4> palette, out AABB posed)
    {
        posed = Bounds;
        return false;
    }

    /// The submesh table for one LOD level: 0 is SubMeshes, anything else the flattened slice. Out
    /// of range or malformed tables fall back to level 0, because bad data should render coarsely
    /// rather than crash selection.
    public ReadOnlySpan<SubMesh> SubMeshesForLod(uint lod)
    {
        Span<SubMesh> level0 = CollectionsMarshal.AsSpan(SubMeshes);
        if ((lod == 0) || (LodCount <= 1) || (SubMeshes.Count == 0))
        {
            return level0;
        }

        uint level = (lod < LodCount) ? lod : (LodCount - 1);
        int per = SubMeshes.Count;
        int offset = (int)(level - 1) * per;
        if (offset + per > LodSubMeshes.Count)
        {
            return level0;
        }

        return CollectionsMarshal.AsSpan(LodSubMeshes).Slice(offset, per);
    }

    /// Resets to empty IN PLACE, so a hot reload repopulates this same instance and outside
    /// references to it, GPU caches included, stay valid.
    public virtual void ClearForReload()
    {
        Name = string.Empty;
        Vertices.Clear();
        Indices.Clear();
        SubMeshes.Clear();
        Bounds = AABB.Empty();
        LodCount = 1;
        LodSubMeshes.Clear();
        LodCoverage.Clear();
    }

    /// Recomputes Bounds from the static stream.
    ///
    /// The Beef returned `ref AABB` so a caller could read it without a second lookup. The field
    /// is public here, so the box is returned by value and Bounds is the one to read.
    public AABB CalculateBounds()
    {
        if (Vertices.Count == 0)
        {
            Bounds = new AABB(Float3.Zero, Float3.Zero);
            return Bounds;
        }

        Bounds = AABB.Empty();
        foreach (StaticMeshVertex vertex in Vertices)
        {
            Bounds.Expand(vertex.Position);
        }

        return Bounds;
    }

    /// Smooth normals: accumulate each triangle's face normal into the vertices it shares.
    public void GenerateNormals()
    {
        uint triangles = TriangleCount;
        if (triangles == 0)
        {
            return;
        }

        Span<StaticMeshVertex> vertices = CollectionsMarshal.AsSpan(Vertices);
        for (int i = 0; i < vertices.Length; i++)
        {
            vertices[i].Normal = Float3.Zero;
        }

        for (uint t = 0; t < triangles; t++)
        {
            uint i0 = Corner(t, 0);
            uint i1 = Corner(t, 1);
            uint i2 = Corner(t, 2);
            Float3 e1 = vertices[(int)i1].Position - vertices[(int)i0].Position;
            Float3 e2 = vertices[(int)i2].Position - vertices[(int)i0].Position;
            Float3 faceNormal = Cross(e1, e2);
            vertices[(int)i0].Normal += faceNormal;
            vertices[(int)i1].Normal += faceNormal;
            vertices[(int)i2].Normal += faceNormal;
        }

        for (int i = 0; i < vertices.Length; i++)
        {
            vertices[i].Normal = (LengthSquared(vertices[i].Normal) > 0.0001f)
                ? Normalized(vertices[i].Normal)
                : Float3.UnitY;
        }
    }

    /// Tangents for normal mapping.
    ///
    /// Per triangle, UV delta weighted accumulation of BOTH tangent and bitangent, then Gram
    /// Schmidt orthogonalisation against the normal. The bitangent is what determines each
    /// vertex's handedness in Tangent.W: a mirrored UV triangle produces a bitangent opposing
    /// cross(N, T), so the sign flips to -1 there.
    public void GenerateTangents() =>
        GenerateTangentsImpl(CollectionsMarshal.AsSpan(Vertices), TriangleCount, Corner);

    protected static Float3 DefaultTangent(Float3 normal)
    {
        Float3 t = (Abs(normal.Y) < 0.9f)
            ? Cross(normal, Float3.UnitY)
            : Cross(normal, Float3.UnitX);
        return (LengthSquared(t) > 0.0001f) ? Normalized(t) : Float3.UnitX;
    }

    /// The vertex index of corner c of triangle t, indexed or sequential.
    protected uint Corner(uint t, uint c) =>
        (Indices.Count > 0) ? Indices.Get((t * 3) + c) : ((t * 3) + c);

    // CA1517 reads this span as read-only. It is not: the final loop writes
    // `vertices[i].Tangent` through the span's ref returning indexer, which a ReadOnlySpan
    // refuses outright. Writing the tangents back IS what the method is for.
#pragma warning disable CA1517 // Use ReadOnlySpan for a parameter that is only read
    private static void GenerateTangentsImpl(Span<StaticMeshVertex> vertices, uint triangles,
        Func<uint, uint, uint> corner)
#pragma warning restore CA1517
    {
        if (triangles == 0)
        {
            return;
        }

        Float3[] tangents = new Float3[vertices.Length];
        Float3[] bitangents = new Float3[vertices.Length];

        for (uint t = 0; t < triangles; t++)
        {
            int i0 = (int)corner(t, 0);
            int i1 = (int)corner(t, 1);
            int i2 = (int)corner(t, 2);
            Float3 dp1 = vertices[i1].Position - vertices[i0].Position;
            Float3 dp2 = vertices[i2].Position - vertices[i0].Position;
            Float2 du1 = vertices[i1].TexCoord - vertices[i0].TexCoord;
            Float2 du2 = vertices[i2].TexCoord - vertices[i0].TexCoord;
            float denom = (du1.X * du2.Y) - (du2.X * du1.Y);

            Float3 tangent = Float3.Zero;
            Float3 bitangent = Float3.Zero;

            // A degenerate UV triangle has no tangent frame to derive; leaving it at zero lets the
            // per vertex fallback below pick something usable.
            if (Abs(denom) > 0.0001f)
            {
                float r = 1.0f / denom;
                tangent = ((dp1 * du2.Y) - (dp2 * du1.Y)) * r;
                bitangent = ((dp2 * du1.X) - (dp1 * du2.X)) * r;
            }

            tangents[i0] += tangent;
            tangents[i1] += tangent;
            tangents[i2] += tangent;
            bitangents[i0] += bitangent;
            bitangents[i1] += bitangent;
            bitangents[i2] += bitangent;
        }

        for (int i = 0; i < vertices.Length; i++)
        {
            Float3 t = tangents[i];
            Float3 normal = vertices[i].Normal;
            if (LengthSquared(t) > 0.0001f)
            {
                t -= normal * Dot(normal, t);
                t = (LengthSquared(t) > 0.0001f) ? Normalized(t) : DefaultTangent(normal);
            }
            else
            {
                t = DefaultTangent(normal);
            }

            float handedness = (Dot(Cross(normal, t), bitangents[i]) < 0.0f) ? -1.0f : 1.0f;
            vertices[i].Tangent = new Float4(t.X, t.Y, t.Z, handedness);
        }
    }
}
