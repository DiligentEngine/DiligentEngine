using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Models;

namespace Diligent.ModelImporter;

/// A loaded model's mesh into the cooked geometry sources.
///
/// The loaders always produce INDEXED geometry, a non indexed primitive getting sequential indices
/// at load, so there is no other path here.
internal static class MeshConvert
{
    /// The model's indices, whichever width they arrived in, as the thirty two bit ones a cooked
    /// source stores.
    public static void CopyIndices(ModelMesh mesh, List<uint> outIndices)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(outIndices);

        outIndices.Clear();

        int count = mesh.IndexCount;
        ReadOnlySpan<byte> data = mesh.IndexData;
        if (data.IsEmpty || (count <= 0))
        {
            return;
        }

        outIndices.EnsureCapacity(count);
        if (mesh.Use32BitIndices)
        {
            ReadOnlySpan<uint> source = MemoryMarshal.Cast<byte, uint>(data);
            for (int i = 0; i < count; i++)
            {
                outIndices.Add(source[i]);
            }
        }
        else
        {
            ReadOnlySpan<ushort> source = MemoryMarshal.Cast<byte, ushort>(data);
            for (int i = 0; i < count; i++)
            {
                outIndices.Add(source[i]);
            }
        }
    }

    /// The model wide material indices ONE mesh's parts use, in first appearance order.
    ///
    /// A cooked submesh's material index is a position in THIS list, a per mesh slot, never the
    /// model wide index, so the entity binds only the materials the mesh draws. A large model shares
    /// one material table across thousands of nodes: without the remap every one of them carries
    /// the whole table to reach the one or two materials it needs.
    public static void CollectMaterialSlots(ModelMesh mesh, List<int> outSlots)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(outSlots);

        outSlots.Clear();
        foreach (ModelMeshPart part in mesh.Parts)
        {
            if (part.MaterialIndex < 0)
            {
                // A part with no material claims no slot.
                continue;
            }

            if (!outSlots.Contains(part.MaterialIndex))
            {
                outSlots.Add(part.MaterialIndex);
            }
        }
    }

    /// The model's parts as submesh ranges. A mesh with NO explicit parts becomes one submesh over
    /// the whole index buffer, which is what an unpartitioned mesh means.
    public static void CopyParts(ModelMesh mesh, StaticMeshSource outSource)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(outSource);

        outSource.SubStart.Clear();
        outSource.SubCount.Clear();
        outSource.SubMaterial.Clear();
        outSource.SubPrimitive.Clear();

        ReadOnlySpan<ModelMeshPart> parts = mesh.Parts;
        if (parts.IsEmpty)
        {
            outSource.SubStart.Add(0);
            outSource.SubCount.Add(mesh.IndexCount);
            outSource.SubMaterial.Add(-1);
            outSource.SubPrimitive.Add((byte)PrimitiveType.Triangles);
            return;
        }

        List<int> slots = [];
        CollectMaterialSlots(mesh, slots);
        for (int i = 0; i < parts.Length; i++)
        {
            outSource.SubStart.Add(parts[i].IndexStart);
            outSource.SubCount.Add(parts[i].IndexCount);

            // The per mesh slot, minus one for a part with no material.
            outSource.SubMaterial.Add(slots.IndexOf(parts[i].MaterialIndex));
            outSource.SubPrimitive.Add((byte)PrimitiveType.Triangles);
        }
    }

    /// Fills a static source from a model mesh's streams.
    public static void StaticFromModel(ModelMesh mesh, StaticMeshSource outSource)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(outSource);

        outSource.Name = mesh.Name;

        ReadOnlySpan<VertexElement> elements = mesh.VertexElements;
        VertexElement? positionElement =
            ModelVertexRead.FindElement(elements, VertexSemantic.Position);
        VertexElement? normalElement =
            ModelVertexRead.FindElement(elements, VertexSemantic.Normal);
        VertexElement? texCoordElement =
            ModelVertexRead.FindElement(elements, VertexSemantic.TexCoord);
        VertexElement? colorElement = ModelVertexRead.FindElement(elements, VertexSemantic.Color);
        VertexElement? tangentElement =
            ModelVertexRead.FindElement(elements, VertexSemantic.Tangent);

        int count = mesh.VertexCount;
        int stride = mesh.VertexStride;
        ReadOnlySpan<byte> bytes = mesh.VertexData;

        outSource.VertexBlob.Clear();
        CollectionsMarshal.SetCount(outSource.VertexBlob,
            count * Marshal.SizeOf<StaticMeshVertex>());
        Span<StaticMeshVertex> destination =
            MemoryMarshal.Cast<byte, StaticMeshVertex>(
                CollectionsMarshal.AsSpan(outSource.VertexBlob));

        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> vertex = bytes[(i * stride)..];
            StaticMeshVertex converted = default;
            converted.Position =
                ModelVertexRead.ReadVec3(vertex, positionElement, new Float3(0, 0, 0));
            converted.Normal =
                ModelVertexRead.ReadVec3(vertex, normalElement, new Float3(0, 1, 0));
            converted.TexCoord =
                ModelVertexRead.ReadVec2(vertex, texCoordElement, new Float2(0, 0));
            converted.Color = ModelVertexRead.ReadU32(vertex, colorElement, 0xFFFFFFFF);

            // The fourth component is the tangent basis's handedness.
            converted.Tangent =
                ModelVertexRead.ReadVec4(vertex, tangentElement, new Float4(1, 0, 0, 1));
            destination[i] = converted;
        }

        CopyIndices(mesh, outSource.IndexData);
        CopyParts(mesh, outSource);

        // NO authored tangents, which plenty of models ship without: they are generated here, or
        // every vertex keeps the default and the tangent basis is wrong across the whole mesh, so a
        // normal mapped material shades wrong everywhere. Asked of the mesh, not its layout: the
        // glTF and FBX loaders always declare a tangent element, filled with the default when the
        // source had none.
        if (((tangentElement == null) || !mesh.HasTangents) && (normalElement != null)
            && (texCoordElement != null) && (outSource.IndexData.Count != 0))
        {
            StaticMesh.GenerateTangents(destination,
                CollectionsMarshal.AsSpan(outSource.IndexData));
        }
    }

    /// Fills a skinned source: the static streams above, plus the parallel skinning one and the
    /// skeleton it belongs to.
    public static void SkinnedFromModel(ModelMesh mesh, int skeletonIndex,
        SkinnedMeshSource outSource)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(outSource);

        StaticFromModel(mesh, outSource);
        outSource.SkeletonIndex = skeletonIndex;

        ReadOnlySpan<VertexElement> elements = mesh.VertexElements;
        VertexElement? jointsElement =
            ModelVertexRead.FindElement(elements, VertexSemantic.Joints);
        VertexElement? weightsElement =
            ModelVertexRead.FindElement(elements, VertexSemantic.Weights);

        int count = mesh.VertexCount;
        int stride = mesh.VertexStride;
        ReadOnlySpan<byte> bytes = mesh.VertexData;

        outSource.SkinningBlob.Clear();
        CollectionsMarshal.SetCount(outSource.SkinningBlob,
            count * Marshal.SizeOf<VertexSkinning>());
        Span<VertexSkinning> destination =
            MemoryMarshal.Cast<byte, VertexSkinning>(
                CollectionsMarshal.AsSpan(outSource.SkinningBlob));

        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> vertex = bytes[(i * stride)..];
            VertexSkinning skinning = default;
            if (jointsElement != null)
            {
                skinning.Joints = ModelVertexRead.ReadJoints(vertex, jointsElement);
            }

            // A vertex with no weights belongs wholly to its first joint.
            skinning.Weights =
                ModelVertexRead.ReadVec4(vertex, weightsElement, new Float4(1, 0, 0, 0));
            destination[i] = skinning;
        }
    }
}
