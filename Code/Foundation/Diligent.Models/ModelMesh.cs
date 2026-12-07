using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.Models;

/// A mesh as an importer read it: raw vertex and index bytes, a layout describing them, and the
/// parts that split them by material.
///
/// Deliberately untyped. A model file decides its own vertex layout, so the buffer is bytes plus a
/// VertexElement list rather than an array of some fixed struct. The converter into the engine's
/// runtime mesh is what imposes a layout.
public sealed class ModelMesh
{
    private readonly List<byte> m_vertexData = [];
    private readonly List<byte> m_indexData = [];
    private readonly List<ModelMeshPart> m_parts = [];
    private readonly List<VertexElement> m_vertexElements = [];

    private int m_vertexCount;
    private int m_vertexStride;
    private int m_indexCount;
    private bool m_use32BitIndices;

    public string Name = string.Empty;

    public PrimitiveTopology Topology = PrimitiveTopology.Triangles;
    public AABB Bounds;
    public bool HasNormals;
    public bool HasTangents;

    public int VertexCount => m_vertexCount;

    public int VertexStride => m_vertexStride;

    public int IndexCount => m_indexCount;

    public bool Use32BitIndices => m_use32BitIndices;

    public ReadOnlySpan<ModelMeshPart> Parts => CollectionsMarshal.AsSpan(m_parts);

    public ReadOnlySpan<VertexElement> VertexElements =>
        CollectionsMarshal.AsSpan(m_vertexElements);

    /// The raw bytes, empty when there are none.
    ///
    /// The Beef handed back a `uint8*`, null when empty. A span carries its length, so there is no
    /// null case to check for separately.
    public ReadOnlySpan<byte> VertexData => CollectionsMarshal.AsSpan(m_vertexData);

    public int VertexDataSize => m_vertexCount * m_vertexStride;

    public ReadOnlySpan<byte> IndexData => CollectionsMarshal.AsSpan(m_indexData);

    public int IndexDataSize => m_indexCount * (m_use32BitIndices ? 4 : 2);

    public void AddPart(ModelMeshPart part) => m_parts.Add(part);

    public void AddVertexElement(VertexElement element) => m_vertexElements.Add(element);

    // ---- vertex data ----

    public void AllocateVertices(int count, int stride)
    {
        m_vertexCount = count;
        m_vertexStride = stride;
        m_vertexData.Clear();
        Grow(m_vertexData, count * stride);
    }

    /// Copies bytes into the vertex buffer. Refused rather than truncated when they do not fit: a
    /// partly written vertex buffer draws garbage.
    public bool SetVertexData(ReadOnlySpan<byte> data)
    {
        if ((m_vertexData.Count == 0) || (data.Length > m_vertexData.Count))
        {
            return false;
        }

        data.CopyTo(CollectionsMarshal.AsSpan(m_vertexData));
        return true;
    }

    // ---- index data ----

    public void AllocateIndices(int count, bool use32Bit)
    {
        m_indexCount = count;
        m_use32BitIndices = use32Bit;
        m_indexData.Clear();
        Grow(m_indexData, count * (use32Bit ? 4 : 2));
    }

    /// Copies 16 bit indices in. Refused when the buffer was allocated for 32 bit ones, because
    /// writing them anyway would halve the index count silently.
    public bool SetIndexData(ReadOnlySpan<ushort> indices)
    {
        int bytes = indices.Length * 2;
        if ((m_indexData.Count == 0) || m_use32BitIndices || (bytes > m_indexData.Count))
        {
            return false;
        }

        MemoryMarshal.AsBytes(indices).CopyTo(CollectionsMarshal.AsSpan(m_indexData));
        return true;
    }

    public bool SetIndexData(ReadOnlySpan<uint> indices)
    {
        int bytes = indices.Length * 4;
        if ((m_indexData.Count == 0) || !m_use32BitIndices || (bytes > m_indexData.Count))
        {
            return false;
        }

        MemoryMarshal.AsBytes(indices).CopyTo(CollectionsMarshal.AsSpan(m_indexData));
        return true;
    }

    // ---- skinning helpers ----

    /// Turns a non skinned mesh into a skinned one by binding every vertex to one joint at full
    /// weight.
    ///
    /// For a model whose mesh is rigid but which has to travel through the skinned path anyway,
    /// such as a prop parented to a hand. Widens every vertex by 24 bytes.
    ///
    /// Does nothing to a mesh that already has joints: it would double the skinning data and leave
    /// the second copy unread.
    public void AddUniformSkinning(int jointIndex)
    {
        foreach (VertexElement element in m_vertexElements)
        {
            if (element.Semantic == VertexSemantic.Joints)
            {
                return;
            }
        }

        if ((m_vertexData.Count == 0) || (m_vertexCount == 0))
        {
            return;
        }

        int oldStride = m_vertexStride;

        // uint16[4] joints, then Float4 weights.
        int newStride = oldStride + 24;

        byte[] widened = new byte[m_vertexCount * newStride];
        ReadOnlySpan<byte> source = CollectionsMarshal.AsSpan(m_vertexData);

        for (int i = 0; i < m_vertexCount; i++)
        {
            int from = i * oldStride;
            int to = i * newStride;

            source.Slice(from, oldStride).CopyTo(widened.AsSpan(to));

            Span<ushort> joints = MemoryMarshal.Cast<byte, ushort>(
                widened.AsSpan(to + oldStride, 8));
            joints[0] = (ushort)jointIndex;
            joints[1] = 0;
            joints[2] = 0;
            joints[3] = 0;

            Span<float> weights = MemoryMarshal.Cast<byte, float>(
                widened.AsSpan(to + oldStride + 8, 16));
            weights[0] = 1.0f;
            weights[1] = 0.0f;
            weights[2] = 0.0f;
            weights[3] = 0.0f;
        }

        m_vertexData.Clear();
        m_vertexData.AddRange(widened);
        m_vertexStride = newStride;

        m_vertexElements.Add(new VertexElement(VertexSemantic.Joints,
            VertexElementFormat.UShort4, oldStride));
        m_vertexElements.Add(new VertexElement(VertexSemantic.Weights,
            VertexElementFormat.Float4, oldStride + 8));
    }

    /// Scales every vertex position, for a file authored in different units.
    public void ScalePositions(Float3 scale)
    {
        int offset = OffsetOf(VertexSemantic.Position);
        if ((offset < 0) || (m_vertexData.Count == 0))
        {
            return;
        }

        Span<byte> bytes = CollectionsMarshal.AsSpan(m_vertexData);
        for (int i = 0; i < m_vertexCount; i++)
        {
            Span<Float3> position = MemoryMarshal.Cast<byte, Float3>(
                bytes.Slice((i * m_vertexStride) + offset, 12));
            position[0].X *= scale.X;
            position[0].Y *= scale.Y;
            position[0].Z *= scale.Z;
        }
    }

    /// Rewrites joint indices through a mapping, where remap[old] is the new index.
    ///
    /// Needed whenever a skeleton is rebuilt or merged: the vertices still name the old joints,
    /// and left alone they would animate to whatever now sits at those indices.
    public void RemapJointIndices(ReadOnlySpan<int> remap)
    {
        int offset = OffsetOf(VertexSemantic.Joints);
        if ((offset < 0) || (m_vertexData.Count == 0))
        {
            return;
        }

        Span<byte> bytes = CollectionsMarshal.AsSpan(m_vertexData);
        for (int i = 0; i < m_vertexCount; i++)
        {
            Span<ushort> joints = MemoryMarshal.Cast<byte, ushort>(
                bytes.Slice((i * m_vertexStride) + offset, 8));
            for (int j = 0; j < 4; j++)
            {
                int old = joints[j];

                // An index outside the mapping is left alone rather than remapped to nothing: the
                // vertex keeps pointing where it did, which is wrong in a way someone can see
                // instead of silently binding to joint zero.
                if ((old >= 0) && (old < remap.Length))
                {
                    joints[j] = (ushort)remap[old];
                }
            }
        }
    }

    /// Recomputes the bounds from the position element.
    public void CalculateBounds()
    {
        int offset = OffsetOf(VertexSemantic.Position);
        if ((m_vertexData.Count == 0) || (m_vertexCount == 0) || (offset < 0))
        {
            Bounds = new AABB(Float3.Zero, Float3.Zero);
            return;
        }

        Float3 min = new Float3(FloatMax, FloatMax, FloatMax);
        Float3 max = new Float3(-FloatMax, -FloatMax, -FloatMax);

        ReadOnlySpan<byte> bytes = CollectionsMarshal.AsSpan(m_vertexData);
        for (int i = 0; i < m_vertexCount; i++)
        {
            Float3 position = MemoryMarshal.Read<Float3>(
                bytes.Slice((i * m_vertexStride) + offset, 12));
            min = Min(min, position);
            max = Max(max, position);
        }

        Bounds = new AABB(min, max);
    }

    /// The byte offset of a semantic within a vertex, or -1 when the layout has none.
    public int OffsetOf(VertexSemantic semantic)
    {
        foreach (VertexElement element in m_vertexElements)
        {
            if (element.Semantic == semantic)
            {
                return element.Offset;
            }
        }

        return -1;
    }

    /// The Beef's `List.Resize`, which grows a list to a count of zeroed elements. A C# capacity
    /// is not a count, so the elements have to be added.
    private static void Grow(List<byte> list, int count)
    {
        list.Capacity = count;
        for (int i = list.Count; i < count; i++)
        {
            list.Add(0);
        }
    }
}
