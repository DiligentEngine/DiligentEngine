using Cgltf;
using Diligent.Core;
using Diligent.Models;

using static Cgltf.CgltfNative;
using static Diligent.Core.Math;

namespace Diligent.Model.GLTF;

/// Meshes: one glTF mesh's primitives merged into one ModelMesh.
public sealed unsafe partial class GltfLoader
{
    // ----------------------------------------------------------------- meshes

    private void LoadMeshes(Diligent.Models.Model model)
    {
        for (nuint i = 0; i < m_data->meshes_count; i++)
        {
            cgltf_mesh* source = &m_data->meshes[i];
            ModelMesh mesh = new ModelMesh();

            if (source->name is not null)
            {
                mesh.Name = FromCString(source->name);
            }

            if (source->primitives_count > 0)
            {
                LoadMeshPrimitives(source, mesh);
            }

            mesh.CalculateBounds();
            _ = model.AddMesh(mesh);
        }
    }

    /// Merges every primitive of one glTF mesh into a single ModelMesh.
    ///
    /// One vertex and index buffer with a part per primitive, rather than a mesh each: a primitive
    /// is a material change, not a separate object, and merging them means one buffer binding for
    /// the whole mesh.
    ///
    /// The vertex layout is fixed and taken from the FIRST primitive. glTF allows the primitives
    /// of a mesh to differ, but in practice they do not, and one layout is what lets them share a
    /// buffer at all.
    ///
    /// The Beef wrote through the mesh's own vertex and index storage. C#'s ModelMesh hands out
    /// only read-only views and copies through SetVertexData and SetIndexData, so the buffers are
    /// built here and copied in once at the end.
    private void LoadMeshPrimitives(cgltf_mesh* source, ModelMesh mesh)
    {
        cgltf_primitive* firstPrimitive = &source->primitives[0];

        bool isSkinned = false;
        bool hasNormals = false;
        bool hasTangents = false;
        for (nuint a = 0; a < firstPrimitive->attributes_count; a++)
        {
            cgltf_attribute* attribute = &firstPrimitive->attributes[a];
            if ((attribute->type == cgltf_attribute_type.cgltf_attribute_type_joints)
                && (attribute->index == 0))
            {
                isSkinned = true;
            }

            if (attribute->type == cgltf_attribute_type.cgltf_attribute_type_normal)
            {
                hasNormals = true;
            }

            if (attribute->type == cgltf_attribute_type.cgltf_attribute_type_tangent)
            {
                hasTangents = true;
            }
        }

        mesh.HasNormals = hasNormals;
        mesh.HasTangents = hasTangents;

        // Every vertex carries a full set of slots whether the file supplies them or not, so one
        // shader works across every model rather than one per attribute combination. The missing
        // ones are filled with neutral defaults below.
        int stride = 0;

        int positionOffset = stride;
        stride += sizeof(Float3);
        mesh.AddVertexElement(new VertexElement(VertexSemantic.Position, VertexElementFormat.Float3,
            positionOffset));

        int normalOffset = stride;
        stride += sizeof(Float3);
        mesh.AddVertexElement(new VertexElement(VertexSemantic.Normal, VertexElementFormat.Float3,
            normalOffset));

        int texCoordOffset = stride;
        stride += sizeof(Float2);
        mesh.AddVertexElement(new VertexElement(VertexSemantic.TexCoord, VertexElementFormat.Float2,
            texCoordOffset));

        int colorOffset = stride;
        stride += sizeof(uint);
        mesh.AddVertexElement(new VertexElement(VertexSemantic.Color, VertexElementFormat.Byte4,
            colorOffset));

        int tangentOffset = stride;
        stride += sizeof(Float4);
        mesh.AddVertexElement(new VertexElement(VertexSemantic.Tangent, VertexElementFormat.Float4,
            tangentOffset));

        int jointsOffset = 0;
        int weightsOffset = 0;
        if (isSkinned)
        {
            jointsOffset = stride;
            stride += sizeof(ushort) * 4;
            mesh.AddVertexElement(new VertexElement(VertexSemantic.Joints, VertexElementFormat.UShort4,
                jointsOffset));

            weightsOffset = stride;
            stride += sizeof(Float4);
            mesh.AddVertexElement(new VertexElement(VertexSemantic.Weights, VertexElementFormat.Float4,
                weightsOffset));
        }

        int totalVertexCount = 0;
        int totalIndexCount = 0;
        for (nuint p = 0; p < source->primitives_count; p++)
        {
            cgltf_primitive* primitive = &source->primitives[p];
            int positionCount = PositionCount(primitive);
            totalVertexCount += positionCount;

            // A primitive with no index accessor gets sequential indices generated for it, so it
            // costs one index per vertex. glTF permits non indexed geometry; rendering it here
            // does not.
            totalIndexCount += (primitive->indices is not null)
                ? (int)primitive->indices->count
                : positionCount;
        }

        if (totalVertexCount == 0)
        {
            return;
        }

        // Indices are widened for the whole mesh, not per primitive, because they all share one
        // buffer and a later primitive's remapped indices can exceed the short range even when its
        // own do not.
        bool use32Bit = (totalIndexCount > 65535) || (totalVertexCount > 65535);
        mesh.AllocateVertices(totalVertexCount, stride);
        mesh.AllocateIndices(totalIndexCount, use32Bit);

        byte[] vertexBuffer = new byte[totalVertexCount * stride];
        uint[] wideIndices = use32Bit ? new uint[totalIndexCount] : [];
        ushort[] shortIndices = use32Bit ? [] : new ushort[totalIndexCount];

        int vertexOffset = 0;
        int indexOffset = 0;

        // One scratch buffer for the whole mesh: a stackalloc inside either loop would grow
        // the frame by every iteration.
        float* scratch = stackalloc float[4];
        uint* jointScratch = stackalloc uint[4];

        fixed (byte* vertexData = vertexBuffer)
        {
            for (nuint p = 0; p < source->primitives_count; p++)
            {
                cgltf_primitive* primitive = &source->primitives[p];

                cgltf_accessor* positions = null;
                cgltf_accessor* normals = null;
                cgltf_accessor* texCoords = null;
                cgltf_accessor* colors = null;
                cgltf_accessor* tangents = null;
                cgltf_accessor* joints = null;
                cgltf_accessor* weights = null;

                for (nuint a = 0; a < primitive->attributes_count; a++)
                {
                    cgltf_attribute* attribute = &primitive->attributes[a];
                    switch (attribute->type)
                    {
                        case cgltf_attribute_type.cgltf_attribute_type_position:
                            positions = attribute->data;
                            break;

                        case cgltf_attribute_type.cgltf_attribute_type_normal:
                            normals = attribute->data;
                            break;

                        // Only the first set of each, because the layout above has one slot.
                        case cgltf_attribute_type.cgltf_attribute_type_texcoord:
                            if (attribute->index == 0)
                            {
                                texCoords = attribute->data;
                            }

                            break;

                        case cgltf_attribute_type.cgltf_attribute_type_color:
                            if (attribute->index == 0)
                            {
                                colors = attribute->data;
                            }

                            break;

                        case cgltf_attribute_type.cgltf_attribute_type_tangent:
                            tangents = attribute->data;
                            break;

                        case cgltf_attribute_type.cgltf_attribute_type_joints:
                            if (attribute->index == 0)
                            {
                                joints = attribute->data;
                            }

                            break;

                        case cgltf_attribute_type.cgltf_attribute_type_weights:
                            if (attribute->index == 0)
                            {
                                weights = attribute->data;
                            }

                            break;

                        default:
                            break;
                    }
                }

                // No positions is not geometry at all, so the primitive is skipped rather than
                // filled with zeroes.
                if (positions is null)
                {
                    continue;
                }

                int primitiveVertexCount = (int)positions->count;

                for (int v = 0; v < primitiveVertexCount; v++)
                {
                    byte* vertex = vertexData + ((vertexOffset + v) * stride);

                    float* position = scratch;
                    _ = cgltf_accessor_read_float(positions, (nuint)v, position, 3);
                    *(Float3*)(vertex + positionOffset) =
                        new Float3(position[0], position[1], position[2]);

                    if (normals is not null)
                    {
                        float* normal = scratch;
                        _ = cgltf_accessor_read_float(normals, (nuint)v, normal, 3);
                        *(Float3*)(vertex + normalOffset) =
                            new Float3(normal[0], normal[1], normal[2]);
                    }
                    else
                    {
                        // Up, which at least lights consistently rather than turning the mesh
                        // black.
                        *(Float3*)(vertex + normalOffset) = new Float3(0, 1, 0);
                    }

                    if (texCoords is not null)
                    {
                        float* uv = scratch;
                        _ = cgltf_accessor_read_float(texCoords, (nuint)v, uv, 2);
                        *(Float2*)(vertex + texCoordOffset) = new Float2(uv[0], uv[1]);
                    }

                    if (colors is not null)
                    {
                        float* color = scratch;
                        _ = cgltf_accessor_read_float(colors, (nuint)v, color, 4);
                        uint r = (uint)Clamp(color[0] * 255.0f, 0.0f, 255.0f);
                        uint g = (uint)Clamp(color[1] * 255.0f, 0.0f, 255.0f);
                        uint b = (uint)Clamp(color[2] * 255.0f, 0.0f, 255.0f);
                        uint a = (uint)Clamp(color[3] * 255.0f, 0.0f, 255.0f);
                        *(uint*)(vertex + colorOffset) = r | (g << 8) | (b << 16) | (a << 24);
                    }
                    else
                    {
                        // Opaque white, so a shader can multiply by the vertex colour
                        // unconditionally.
                        *(uint*)(vertex + colorOffset) = 0xFFFFFFFF;
                    }

                    if (tangents is not null)
                    {
                        float* tangent = scratch;
                        _ = cgltf_accessor_read_float(tangents, (nuint)v, tangent, 4);

                        // The fourth component is TBN handedness, not a coordinate: mirrored UVs
                        // make it negative, and normalising it to exactly plus or minus one keeps
                        // the bitangent cross product from being scaled by it.
                        *(Float4*)(vertex + tangentOffset) = new Float4(tangent[0], tangent[1],
                            tangent[2], (tangent[3] < 0.0f) ? -1.0f : 1.0f);
                    }
                    else
                    {
                        *(Float4*)(vertex + tangentOffset) = new Float4(1, 0, 0, 1);
                    }

                    if (isSkinned && (joints is not null) && (weights is not null))
                    {
                        uint* jointIndices = jointScratch;
                        _ = cgltf_accessor_read_uint(joints, (nuint)v, jointIndices, 4);
                        ushort* jointsDestination = (ushort*)(vertex + jointsOffset);
                        jointsDestination[0] = (ushort)jointIndices[0];
                        jointsDestination[1] = (ushort)jointIndices[1];
                        jointsDestination[2] = (ushort)jointIndices[2];
                        jointsDestination[3] = (ushort)jointIndices[3];

                        float* jointWeights = scratch;
                        _ = cgltf_accessor_read_float(weights, (nuint)v, jointWeights, 4);
                        *(Float4*)(vertex + weightsOffset) = new Float4(jointWeights[0],
                            jointWeights[1], jointWeights[2], jointWeights[3]);
                    }
                }

                // Indices are shifted by where this primitive's vertices landed in the shared
                // buffer, which is what merging costs.
                int primitiveIndexCount;
                if (primitive->indices is not null)
                {
                    primitiveIndexCount = (int)primitive->indices->count;
                    for (int i = 0; i < primitiveIndexCount; i++)
                    {
                        uint index = (uint)cgltf_accessor_read_index(primitive->indices, (nuint)i)
                            + (uint)vertexOffset;
                        if (use32Bit)
                        {
                            wideIndices[indexOffset + i] = index;
                        }
                        else
                        {
                            shortIndices[indexOffset + i] = (ushort)index;
                        }
                    }
                }
                else
                {
                    primitiveIndexCount = primitiveVertexCount;
                    for (int i = 0; i < primitiveIndexCount; i++)
                    {
                        if (use32Bit)
                        {
                            wideIndices[indexOffset + i] = (uint)(vertexOffset + i);
                        }
                        else
                        {
                            shortIndices[indexOffset + i] = (ushort)(vertexOffset + i);
                        }
                    }
                }

                int materialIndex = -1;
                if (primitive->material is not null)
                {
                    materialIndex = (int)cgltf_material_index(m_data, primitive->material);
                }

                if (primitiveIndexCount > 0)
                {
                    mesh.AddPart(new ModelMeshPart(indexOffset, primitiveIndexCount,
                        materialIndex));
                }

                vertexOffset += primitiveVertexCount;
                indexOffset += primitiveIndexCount;
            }
        }

        _ = mesh.SetVertexData(vertexBuffer);
        if (use32Bit)
        {
            _ = mesh.SetIndexData(wideIndices);
        }
        else
        {
            _ = mesh.SetIndexData(shortIndices);
        }

        // One topology for the merged mesh, taken from the first primitive, for the same reason as
        // the layout.
        mesh.Topology = firstPrimitive->type switch
        {
            cgltf_primitive_type.cgltf_primitive_type_triangles => PrimitiveTopology.Triangles,
            cgltf_primitive_type.cgltf_primitive_type_triangle_strip =>
                PrimitiveTopology.TriangleStrip,
            cgltf_primitive_type.cgltf_primitive_type_lines => PrimitiveTopology.Lines,
            cgltf_primitive_type.cgltf_primitive_type_line_strip => PrimitiveTopology.LineStrip,
            cgltf_primitive_type.cgltf_primitive_type_points => PrimitiveTopology.Points,
            _ => PrimitiveTopology.Triangles,
        };
    }

    /// How many vertices a primitive has, which is the count of its position accessor.
    private static int PositionCount(cgltf_primitive* primitive)
    {
        for (nuint a = 0; a < primitive->attributes_count; a++)
        {
            if (primitive->attributes[a].type
                == cgltf_attribute_type.cgltf_attribute_type_position)
            {
                return (int)primitive->attributes[a].data->count;
            }
        }

        return 0;
    }
}
