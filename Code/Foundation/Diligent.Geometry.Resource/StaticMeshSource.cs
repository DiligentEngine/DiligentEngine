using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core.Serialization;

namespace Diligent.Geometry;

/// A cooked static mesh: the raw vertex stream, 32 bit indices, and the submesh table as PARALLEL
/// ARRAYS.
///
/// Parallel arrays rather than a list of SubMesh so every field is a list of primitives, which the
/// counted array path already describes. Bounds are not stored: they are derivable from the
/// vertices, and a stored copy is one more thing that can disagree with the data it came from.
///
/// No migrations: no payload was ever written in an older shape, and migration code for data that
/// never existed is untestable by construction. This is version 1 of a fresh format.
[Serialized(1)]
public partial class StaticMeshSource
{
    public string Name = string.Empty;

    /// Raw StaticMeshVertex bytes.
    public List<byte> VertexBlob = [];
    public List<uint> IndexData = [];

    public List<int> SubStart = [];
    public List<int> SubCount = [];
    public List<int> SubMaterial = [];

    /// PrimitiveType per submesh.
    public List<byte> SubPrimitive = [];

    /// The LOD chain: levels 1..LodCount-1 as flattened per submesh index ranges into the SAME
    /// IndexData over the SAME VertexBlob, plus one coverage threshold per level.
    public uint LodCount = 1;
    public List<int> LodStart = [];
    public List<int> LodIndexCount = [];
    public List<float> LodCoverage = [];

    /// Captures a mesh into this source, for cooking.
    ///
    /// The Beef memcpy'd the vertex stream into a byte list. `VertexData` is already a span of
    /// bytes over the typed list here, so the capture is an ordinary span copy with no pointer and
    /// no size to get wrong.
    public static void FromMesh(StaticMesh mesh, StaticMeshSource outSource)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(outSource);

        outSource.Name = mesh.Name;

        outSource.VertexBlob.Clear();
        outSource.VertexBlob.AddRange(mesh.VertexData);

        outSource.IndexData.Clear();
        outSource.IndexData.EnsureCapacity((int)mesh.IndexCount);
        for (uint i = 0; i < mesh.IndexCount; i++)
        {
            outSource.IndexData.Add(mesh.Indices.Get(i));
        }

        outSource.SubStart.Clear();
        outSource.SubCount.Clear();
        outSource.SubMaterial.Clear();
        outSource.SubPrimitive.Clear();
        foreach (SubMesh submesh in mesh.SubMeshes)
        {
            outSource.SubStart.Add(submesh.StartIndex);
            outSource.SubCount.Add(submesh.IndexCount);
            outSource.SubMaterial.Add(submesh.MaterialIndex);
            outSource.SubPrimitive.Add((byte)submesh.Primitive);
        }

        outSource.LodCount = (mesh.LodCount > 0) ? mesh.LodCount : 1;
        outSource.LodStart.Clear();
        outSource.LodIndexCount.Clear();
        foreach (SubMesh submesh in mesh.LodSubMeshes)
        {
            outSource.LodStart.Add(submesh.StartIndex);
            outSource.LodIndexCount.Add(submesh.IndexCount);
        }

        outSource.LodCoverage.Clear();
        outSource.LodCoverage.AddRange(mesh.LodCoverage);
    }

    /// Populates a mesh from this source, recomputing bounds.
    public void FillStatic(StaticMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);

        mesh.Name = Name;

        // The blob REINTERPRETED rather than copied byte by byte: MemoryMarshal.Cast is the
        // framework's own name for what the Beef's memcpy between a byte buffer and a typed one
        // amounted to, and it cannot disagree with itself about the stride.
        ReadOnlySpan<StaticMeshVertex> vertices =
            MemoryMarshal.Cast<byte, StaticMeshVertex>(CollectionsMarshal.AsSpan(VertexBlob));
        mesh.Vertices.Clear();
        mesh.Vertices.AddRange(vertices);

        mesh.Indices.Resize((uint)IndexData.Count);
        for (int i = 0; i < IndexData.Count; i++)
        {
            mesh.Indices.Set((uint)i, IndexData[i]);
        }

        // The parallel tables are read defensively: a short one means the payload disagrees with
        // itself, and a submesh with a default material renders wrong where a read past the end
        // would not render at all.
        mesh.SubMeshes.Clear();
        for (int i = 0; i < SubStart.Count; i++)
        {
            int count = (i < SubCount.Count) ? SubCount[i] : 0;
            int material = (i < SubMaterial.Count) ? SubMaterial[i] : 0;
            byte primitive = (i < SubPrimitive.Count) ? SubPrimitive[i] : (byte)0;
            mesh.SubMeshes.Add(new SubMesh(SubStart[i], count, material,
                (PrimitiveType)primitive));
        }

        FillLodChain(mesh);
        _ = mesh.CalculateBounds();
    }

    /// The LOD chain, VALIDATED. A table whose slice length does not match the submesh count, or
    /// whose ranges fall outside the index buffer, collapses to a single level: bad data renders at
    /// level 0 rather than crashing selection. Coarser levels mirror level 0's material and
    /// topology, since a coarser level never resorts its submeshes.
    private void FillLodChain(StaticMesh mesh)
    {
        mesh.LodCount = 1;
        mesh.LodSubMeshes.Clear();
        mesh.LodCoverage.Clear();

        int per = SubStart.Count;
        if ((LodCount <= 1) || (per == 0))
        {
            return;
        }

        if ((LodStart.Count != (int)(LodCount - 1) * per)
            || (LodIndexCount.Count != LodStart.Count)
            || (LodCoverage.Count != (int)LodCount))
        {
            return;
        }

        for (int i = 0; i < LodStart.Count; i++)
        {
            long start = LodStart[i];
            long count = LodIndexCount[i];
            if ((start < 0) || (count < 0) || (start + count > IndexData.Count))
            {
                return;
            }
        }

        mesh.LodCount = LodCount;
        mesh.LodCoverage.AddRange(LodCoverage);

        for (int i = 0; i < LodStart.Count; i++)
        {
            int submesh = i % per;
            mesh.LodSubMeshes.Add(new SubMesh(LodStart[i], LodIndexCount[i],
                mesh.SubMeshes[submesh].MaterialIndex, mesh.SubMeshes[submesh].Primitive));
        }
    }
}

/// A cooked skinned mesh: the static cooked data, the parallel skinning stream, and the skeleton
/// reference.
///
/// IS-A StaticMeshSource, mirroring the mesh hierarchy, so the static half is described and filled
/// in one place. The generated body carries the inherited fields, so the wire shape is the static
/// fields followed by these.
[Serialized(1)]
public sealed partial class SkinnedMeshSource : StaticMeshSource
{
    /// Raw VertexSkinning bytes, one per static vertex.
    public List<byte> SkinningBlob = [];
    public int SkeletonIndex = -1;

    /// Whether the skinning stream really is parallel to the static one.
    ///
    /// The invariant is one influence per vertex, and it is worth checking rather than assuming: a
    /// payload that fails it has been read at the wrong offset, and the symptom of using it anyway
    /// is a mesh that animates into garbage while every status says the load succeeded. The build
    /// fails instead, so the asset gets re-imported.
    public bool HasParallelSkinningStream =>
        SkinningBlob.Count == (VertexBlob.Count / Marshal.SizeOf<StaticMeshVertex>())
            * Marshal.SizeOf<VertexSkinning>();

    public static void FromMesh(SkinnedMesh mesh, SkinnedMeshSource outSource)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(outSource);

        FromMesh((StaticMesh)mesh, outSource);

        outSource.SkinningBlob.Clear();
        outSource.SkinningBlob.AddRange(mesh.SkinningData);

        outSource.SkeletonIndex = mesh.SkeletonIndex;
    }

    public void FillSkinned(SkinnedMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);

        FillStatic(mesh);

        ReadOnlySpan<VertexSkinning> skinning =
            MemoryMarshal.Cast<byte, VertexSkinning>(CollectionsMarshal.AsSpan(SkinningBlob));
        mesh.Skinning.Clear();
        mesh.Skinning.AddRange(skinning);

        // Derived at load, as the bounds are.
        mesh.CalculateJointBounds();

        mesh.SkeletonIndex = SkeletonIndex;
    }
}
