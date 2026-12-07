using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Models;
using Ufbx;

using static Diligent.Core.Math;
using static Ufbx.UfbxNative;

namespace Diligent.Model.FBX;

/// Meshes: triangulated, deduplicated and indexed out of FBX's per face corner geometry.
public sealed unsafe partial class FbxLoader
{
    // ----------------------------------------------------------------- meshes

    private void LoadMeshes(Diligent.Models.Model model)
    {
        for (int i = 0; i < (int)m_scene->meshes.count; i++)
        {
            ufbx_mesh* source = m_scene->meshes.data[i];
            ModelMesh mesh = new ModelMesh { Name = FromUfbx(source->element.name) };

            BuildMesh(source, mesh);

            mesh.Topology = PrimitiveTopology.Triangles;
            mesh.CalculateBounds();
            m_meshToIndex[source->element.typed_id] = model.AddMesh(mesh);
        }
    }

    /// Triangulates, deduplicates and indexes one FBX mesh.
    ///
    /// FBX stores geometry per FACE CORNER: a cube has twenty four corners for its eight
    /// positions, because each corner carries its own normal. A GPU wants unique vertices and an
    /// index buffer, so every corner is built, compared against what has been built already, and
    /// either reused or appended. That is what collapses the cube back to twenty four (a cube
    /// genuinely needs them, its normals all differ) while a smooth sphere collapses to nearly its
    /// position count.
    private void BuildMesh(ufbx_mesh* source, ModelMesh mesh)
    {
        bool isSkinned = source->skin_deformers.count > 0;
        ufbx_skin_deformer* skin = isSkinned ? source->skin_deformers.data[0] : null;

        // Normals are always present because the load asked ufbx to generate any that were
        // missing, which is cheaper and more correct than doing it here.
        bool hasNormals = source->vertex_normal.exists != 0;
        bool hasUv = (source->uv_sets.count > 0)
            && (source->uv_sets.data[0].vertex_uv.exists != 0);
        bool hasTangent = (source->uv_sets.count > 0)
            && (source->uv_sets.data[0].vertex_tangent.exists != 0);

        // Either the modern per set colours or the legacy single set: an older file has only the
        // latter.
        bool hasColor = ((source->color_sets.count > 0)
                && (source->color_sets.data[0].vertex_color.exists != 0))
            || (source->vertex_color.exists != 0);

        mesh.HasNormals = hasNormals;
        mesh.HasTangents = hasTangent;

        // The same layout the glTF loader builds, so one shader serves both.
        VertexLayout layout = default;
        layout.PositionOffset = layout.Stride;
        layout.Stride += sizeof(Float3);
        mesh.AddVertexElement(new VertexElement(VertexSemantic.Position, VertexElementFormat.Float3,
            layout.PositionOffset));

        layout.NormalOffset = layout.Stride;
        layout.Stride += sizeof(Float3);
        mesh.AddVertexElement(new VertexElement(VertexSemantic.Normal, VertexElementFormat.Float3,
            layout.NormalOffset));

        layout.TexCoordOffset = layout.Stride;
        layout.Stride += sizeof(Float2);
        mesh.AddVertexElement(new VertexElement(VertexSemantic.TexCoord,
            VertexElementFormat.Float2, layout.TexCoordOffset));

        layout.ColorOffset = layout.Stride;
        layout.Stride += sizeof(uint);
        mesh.AddVertexElement(new VertexElement(VertexSemantic.Color, VertexElementFormat.Byte4,
            layout.ColorOffset));

        layout.TangentOffset = layout.Stride;
        layout.Stride += sizeof(Float4);
        mesh.AddVertexElement(new VertexElement(VertexSemantic.Tangent,
            VertexElementFormat.Float4, layout.TangentOffset));

        if (isSkinned)
        {
            layout.JointsOffset = layout.Stride;
            layout.Stride += sizeof(ushort) * 4;
            mesh.AddVertexElement(new VertexElement(VertexSemantic.Joints,
                VertexElementFormat.UShort4, layout.JointsOffset));

            layout.WeightsOffset = layout.Stride;
            layout.Stride += sizeof(Float4);
            mesh.AddVertexElement(new VertexElement(VertexSemantic.Weights,
                VertexElementFormat.Float4, layout.WeightsOffset));
        }

        layout.IsSkinned = isSkinned;
        layout.HasUv = hasUv;
        layout.HasTangent = hasTangent;
        layout.HasColor = hasColor;

        List<byte> vertexBytes = [];
        List<uint> indices = [];

        // Hash to the vertices that hashed there. The bytes are then compared for real, so a
        // collision costs a comparison rather than silently welding two different vertices into
        // one, which shows up as a pulled seam nobody can trace.
        Dictionary<ulong, List<int>> buckets = [];

        // ufbx triangulates into a caller supplied buffer, sized for the worst face in the mesh.
        int maxTriangleIndices = (int)source->max_face_triangles * 3;
        uint[] triangleIndices = new uint[maxTriangleIndices > 0 ? maxTriangleIndices : 3];

        if (source->material_parts.count > 0)
        {
            // One part per material, which is what lets a mesh be drawn in several calls with
            // different materials.
            for (int p = 0; p < (int)source->material_parts.count; p++)
            {
                ufbx_mesh_part* part = &source->material_parts.data[p];
                int indexStart = indices.Count;
                int indexCount = 0;

                int materialIndex = -1;
                if (part->index < (uint)source->materials.count)
                {
                    ufbx_material* material = source->materials.data[part->index];
                    if ((material is not null)
                        && m_materialToIndex.TryGetValue(material->element.typed_id,
                            out int found))
                    {
                        materialIndex = found;
                    }
                }

                for (int f = 0; f < (int)part->face_indices.count; f++)
                {
                    ufbx_face face = source->faces.data[part->face_indices.data[f]];
                    indexCount += EmitFace(source, face, skin, layout, triangleIndices,
                        vertexBytes, indices, buckets);
                }

                if (indexCount > 0)
                {
                    mesh.AddPart(new ModelMeshPart(indexStart, indexCount, materialIndex));
                }
            }
        }
        else
        {
            // No material at all: one part covering everything, with no material index.
            int indexCount = 0;
            for (int f = 0; f < (int)source->faces.count; f++)
            {
                indexCount += EmitFace(source, source->faces.data[f], skin, layout,
                    triangleIndices, vertexBytes, indices, buckets);
            }

            if (indexCount > 0)
            {
                mesh.AddPart(new ModelMeshPart(0, indexCount, -1));
            }
        }

        int vertexCount = vertexBytes.Count / layout.Stride;
        if (vertexCount > 0)
        {
            mesh.AllocateVertices(vertexCount, layout.Stride);
            _ = mesh.SetVertexData(CollectionsMarshal.AsSpan(vertexBytes));
        }

        int totalIndices = indices.Count;
        if (totalIndices > 0)
        {
            // Widened on either count: a mesh can have few vertices and many indices, or the
            // other way round.
            bool use32Bit = (totalIndices > 65535) || (vertexCount > 65535);
            mesh.AllocateIndices(totalIndices, use32Bit);
            if (use32Bit)
            {
                _ = mesh.SetIndexData(CollectionsMarshal.AsSpan(indices));
            }
            else
            {
                ushort[] narrow = new ushort[totalIndices];
                for (int i = 0; i < totalIndices; i++)
                {
                    narrow[i] = (ushort)indices[i];
                }

                _ = mesh.SetIndexData(narrow);
            }
        }
    }

    /// Triangulates one face and appends its vertices. Returns how many indices it added.
    private int EmitFace(ufbx_mesh* source, ufbx_face face, ufbx_skin_deformer* skin,
        VertexLayout layout, uint[] triangleIndices, List<byte> vertexBytes, List<uint> indices,
        Dictionary<ulong, List<int>> buckets)
    {
        uint triangleCount;
        fixed (uint* first = triangleIndices)
        {
            triangleCount = ufbx_triangulate_face(first, (nuint)triangleIndices.Length, source,
                face);
        }

        int emitted = 0;
        for (uint i = 0; i < triangleCount * 3; i++)
        {
            int corner = (int)triangleIndices[(int)i];
            indices.Add((uint)AddVertex(source, corner, skin, layout, vertexBytes, buckets));
            emitted++;
        }

        return emitted;
    }

    // ---------------------------------------------------------------- vertices

    /// Builds the vertex for one face corner and returns its index, reusing an identical one
    /// already built.
    private int AddVertex(ufbx_mesh* source, int corner, ufbx_skin_deformer* skin,
        VertexLayout layout, List<byte> vertexBytes, Dictionary<ulong, List<int>> buckets)
    {
        ufbx_vec3 position = ReadVec3(source->vertex_position, corner);
        ufbx_vec3 normal = (source->vertex_normal.exists != 0)
            ? ReadVec3(source->vertex_normal, corner)
            : new ufbx_vec3 { x = 0, y = 1, z = 0 };

        float u = 0.0f;
        float v = 0.0f;
        if (layout.HasUv)
        {
            ufbx_vec2 uv = ReadVec2(source->uv_sets.data[0].vertex_uv, corner);
            u = (float)uv.x;

            // FBX puts V zero at the BOTTOM; glTF and the renderer put it at the top. Not
            // flipping shows as every texture upside down.
            v = 1.0f - (float)uv.y;
        }

        Float4 tangent = new Float4(1, 0, 0, 1);
        if (layout.HasTangent)
        {
            ufbx_vec3 t = ReadVec3(source->uv_sets.data[0].vertex_tangent, corner);
            tangent = new Float4((float)t.x, (float)t.y, (float)t.z, 1.0f);

            // The fourth component is TBN handedness, worked out from ufbx's bitangent: mirrored
            // UVs give a bitangent that opposes the cross product, and without the sign the normal
            // map lights inverted on the mirrored half of a model.
            if (source->uv_sets.data[0].vertex_bitangent.exists != 0)
            {
                ufbx_vec3 b = ReadVec3(source->uv_sets.data[0].vertex_bitangent, corner);
                Float3 n = new Float3((float)normal.x, (float)normal.y, (float)normal.z);
                Float3 tv = new Float3(tangent.X, tangent.Y, tangent.Z);
                Float3 bv = new Float3((float)b.x, (float)b.y, (float)b.z);
                if (Dot(Cross(n, tv), bv) < 0.0f)
                {
                    tangent.W = -1.0f;
                }
            }
        }

        Float4 color = new Float4(1, 1, 1, 1);
        if (layout.HasColor)
        {
            if ((source->color_sets.count > 0)
                && (source->color_sets.data[0].vertex_color.exists != 0))
            {
                ufbx_vec4 c = ReadVec4(source->color_sets.data[0].vertex_color, corner);
                color = new Float4((float)c.x, (float)c.y, (float)c.z, (float)c.w);
            }
            else if (source->vertex_color.exists != 0)
            {
                ufbx_vec4 c = ReadVec4(source->vertex_color, corner);
                color = new Float4((float)c.x, (float)c.y, (float)c.z, (float)c.w);
            }
        }

        ushort* joints = stackalloc ushort[4] { 0, 0, 0, 0 };
        float* weights = stackalloc float[4] { 0, 0, 0, 0 };
        if (layout.IsSkinned && (skin is not null))
        {
            // Skinning is per VERTEX, not per corner: several corners of one position share its
            // weights.
            int vertexIndex = (int)source->vertex_indices.data[corner];
            ReadSkinWeights(skin, vertexIndex, joints, weights);
        }

        // Built into a scratch buffer first, so the bytes can be compared against what is already
        // there before deciding whether to keep them.
        Span<byte> candidate = stackalloc byte[layout.Stride];
        fixed (byte* vertex = candidate)
        {
            *(Float3*)(vertex + layout.PositionOffset) =
                new Float3((float)position.x, (float)position.y, (float)position.z);
            *(Float3*)(vertex + layout.NormalOffset) =
                new Float3((float)normal.x, (float)normal.y, (float)normal.z);
            *(Float2*)(vertex + layout.TexCoordOffset) = new Float2(u, v);

            uint r = (uint)Clamp(color.X * 255.0f, 0.0f, 255.0f);
            uint g = (uint)Clamp(color.Y * 255.0f, 0.0f, 255.0f);
            uint b = (uint)Clamp(color.Z * 255.0f, 0.0f, 255.0f);
            uint a = (uint)Clamp(color.W * 255.0f, 0.0f, 255.0f);
            *(uint*)(vertex + layout.ColorOffset) = r | (g << 8) | (b << 16) | (a << 24);

            *(Float4*)(vertex + layout.TangentOffset) = tangent;

            if (layout.IsSkinned)
            {
                ushort* jointsDestination = (ushort*)(vertex + layout.JointsOffset);
                for (int i = 0; i < 4; i++)
                {
                    jointsDestination[i] = joints[i];
                }

                *(Float4*)(vertex + layout.WeightsOffset) =
                    new Float4(weights[0], weights[1], weights[2], weights[3]);
            }
        }

        // Compared by BYTES, not by hash.
        //
        // Keying on the hash alone welds two genuinely different vertices whenever their hashes
        // collide. That is rare and, when it happens, shows up as a pulled seam that no amount of
        // staring at the source file explains. Hashing to a bucket and then comparing costs one
        // comparison and cannot do that. The loader was keyed on the hash alone once, and the seam
        // is how it was found.
        ulong hash = Hashing.HashBytes(candidate);
        Span<byte> built = CollectionsMarshal.AsSpan(vertexBytes);
        if (buckets.TryGetValue(hash, out List<int>? existing))
        {
            foreach (int index in existing)
            {
                Span<byte> other = built.Slice(index * layout.Stride, layout.Stride);
                if (candidate.SequenceEqual(other))
                {
                    return index;
                }
            }
        }

        int newIndex = vertexBytes.Count / layout.Stride;
        for (int i = 0; i < candidate.Length; i++)
        {
            vertexBytes.Add(candidate[i]);
        }

        if (!buckets.TryGetValue(hash, out List<int>? bucket))
        {
            bucket = [];
            buckets[hash] = bucket;
        }

        bucket.Add(newIndex);
        return newIndex;
    }

    /// The four heaviest influences on a vertex, normalised.
    ///
    /// A vertex can be bound to more bones than the four a GPU skin has room for, so the strongest
    /// four are kept and renormalised. Dropping the rest without renormalising would shrink the
    /// vertex toward the origin, because the weights would no longer sum to one.
    private static void ReadSkinWeights(ufbx_skin_deformer* skin, int vertexIndex, ushort* joints,
        float* weights)
    {
        if (vertexIndex >= (int)skin->vertices.count)
        {
            return;
        }

        ufbx_skin_vertex* skinVertex = &skin->vertices.data[vertexIndex];
        int available = (int)skinVertex->num_weights;
        if (available == 0)
        {
            return;
        }

        // Bounded: an exporter can bind a vertex to a great many bones, and only the heaviest few
        // can matter once four are kept.
        int considered = System.Math.Min(available, MaxConsideredWeights);
        ushort* candidateJoints = stackalloc ushort[MaxConsideredWeights];
        float* candidateWeights = stackalloc float[MaxConsideredWeights];

        for (int w = 0; w < considered; w++)
        {
            ufbx_skin_weight* entry = &skin->weights.data[skinVertex->weight_begin + (uint)w];

            // The CLUSTER index is the joint index: a skin's clusters are its joints, in the order
            // the skin lists them, which is the order LoadSkins records.
            candidateJoints[w] = (ushort)entry->cluster_index;
            candidateWeights[w] = (float)entry->weight;
        }

        // A partial selection sort: only the top four are needed, so the rest is not worth
        // ordering.
        int keep = System.Math.Min(considered, 4);
        for (int a = 0; a < keep; a++)
        {
            int heaviest = a;
            for (int b = a + 1; b < considered; b++)
            {
                if (candidateWeights[b] > candidateWeights[heaviest])
                {
                    heaviest = b;
                }
            }

            if (heaviest != a)
            {
                (candidateJoints[a], candidateJoints[heaviest]) =
                    (candidateJoints[heaviest], candidateJoints[a]);
                (candidateWeights[a], candidateWeights[heaviest]) =
                    (candidateWeights[heaviest], candidateWeights[a]);
            }

            joints[a] = candidateJoints[a];
            weights[a] = candidateWeights[a];
        }

        float sum = weights[0] + weights[1] + weights[2] + weights[3];
        if (sum > 0)
        {
            float inverse = 1.0f / sum;
            for (int i = 0; i < 4; i++)
            {
                weights[i] *= inverse;
            }
        }
    }
}
