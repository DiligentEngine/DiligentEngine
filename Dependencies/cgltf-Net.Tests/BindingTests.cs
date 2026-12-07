using System;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;

using static Cgltf.CgltfNative;

namespace Cgltf.Tests;

/// Drives the binding against the real cgltf, on a glTF document the test writes itself.
///
/// This binding is almost all STRUCT LAYOUT: the parser hands back one `cgltf_data` and
/// everything else is read by walking it, so a field out of place is not an error anywhere. It is
/// a mesh with the wrong material, or a transform read out of a weights pointer, and it looks
/// plausible all the way to the screen.
///
/// So the document below carries DISTINCTIVE values in every field the suite reads: 0.25 and
/// 0.7 rather than 0 and 1, a translation of (1,2,3) rather than the origin, an alpha mode that
/// is not the default. A misaligned struct then reads a number that is in the document but in
/// the wrong place, which an assertion on a distinctive value catches and an assertion on zero
/// would not.
public unsafe class BindingTests
{
    /// Three positions and three indices, which is the smallest thing glTF calls a mesh.
    private static readonly float[] Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f];
    private static readonly ushort[] Indices = [0, 1, 2];

    /// A document whose every read field holds a value nothing else holds.
    private static byte[] Document()
    {
        byte[] buffer = new byte[(Positions.Length * 4) + (Indices.Length * 2)];
        Buffer.BlockCopy(Positions, 0, buffer, 0, Positions.Length * 4);
        Buffer.BlockCopy(Indices, 0, buffer, Positions.Length * 4, Indices.Length * 2);

        string base64 = Convert.ToBase64String(buffer);
        string json = $$"""
        {
          "asset": { "version": "2.0", "generator": "cgltf.Net binding test" },
          "scene": 0,
          "scenes": [ { "name": "TheScene", "nodes": [ 0, 1 ] } ],
          "nodes": [
            { "name": "Triangle", "mesh": 0, "translation": [ 1, 2, 3 ], "scale": [ 2, 2, 2 ] },
            { "name": "Eye", "camera": 0 }
          ],
          "cameras": [
            {
              "name": "ThePerspective",
              "type": "perspective",
              "perspective": { "yfov": 0.75, "znear": 0.125, "zfar": 256, "aspectRatio": 1.5 }
            }
          ],
          "meshes": [
            {
              "name": "TheMesh",
              "primitives": [
                { "attributes": { "POSITION": 0 }, "indices": 1, "material": 0, "mode": 4 }
              ]
            }
          ],
          "materials": [
            {
              "name": "TheMaterial",
              "pbrMetallicRoughness": {
                "baseColorFactor": [ 0.125, 0.25, 0.5, 0.75 ],
                "metallicFactor": 0.375,
                "roughnessFactor": 0.625
              },
              "emissiveFactor": [ 0.0625, 0.1875, 0.3125 ],
              "alphaMode": "MASK",
              "alphaCutoff": 0.875,
              "doubleSided": true
            }
          ],
          "accessors": [
            {
              "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3",
              "min": [ 0, 0, 0 ], "max": [ 1, 1, 0 ]
            },
            { "bufferView": 1, "componentType": 5123, "count": 3, "type": "SCALAR" }
          ],
          "bufferViews": [
            { "buffer": 0, "byteOffset": 0, "byteLength": {{Positions.Length * 4}} },
            { "buffer": 0, "byteOffset": {{Positions.Length * 4}}, "byteLength": {{Indices.Length * 2}} }
          ],
          "buffers": [
            {
              "byteLength": {{buffer.Length}},
              "uri": "data:application/octet-stream;base64,{{base64}}"
            }
          ]
        }
        """;

        return Encoding.UTF8.GetBytes(json);
    }

    /// Parses the document and loads its buffers, which is the whole entry path.
    private sealed class Parsed : IDisposable
    {
        public Parsed()
        {
            byte[] json = Document();
            cgltf_options options = default;
            cgltf_data* data = null;

            fixed (byte* bytes = json)
            {
                cgltf_result result = cgltf_parse(&options, bytes, (nuint)json.Length, &data);
                Assert.Equal(cgltf_result.cgltf_result_success, result);
            }

            Assert.True(data != null);
            Data = data;

            // The buffer is a base64 data URI, so no path is needed.
            Assert.Equal(cgltf_result.cgltf_result_success,
                cgltf_load_buffers(&options, data, null));
            Assert.Equal(cgltf_result.cgltf_result_success, cgltf_validate(data));
        }

        public cgltf_data* Data { get; private set; }

        public void Dispose()
        {
            if (Data != null)
            {
                cgltf_free(Data);
                Data = null;
            }
        }
    }

    /// The pure arithmetic helpers, which need no document and whose answers are exact. If these
    /// are wrong the enums do not line up with the library's.
    [Fact]
    public void TheSizeHelpersAgreeWithTheEnums()
    {
        Assert.Equal((nuint)1, cgltf_num_components(cgltf_type.cgltf_type_scalar));
        Assert.Equal((nuint)2, cgltf_num_components(cgltf_type.cgltf_type_vec2));
        Assert.Equal((nuint)3, cgltf_num_components(cgltf_type.cgltf_type_vec3));
        Assert.Equal((nuint)4, cgltf_num_components(cgltf_type.cgltf_type_vec4));
        Assert.Equal((nuint)4, cgltf_num_components(cgltf_type.cgltf_type_mat2));
        Assert.Equal((nuint)9, cgltf_num_components(cgltf_type.cgltf_type_mat3));
        Assert.Equal((nuint)16, cgltf_num_components(cgltf_type.cgltf_type_mat4));

        Assert.Equal((nuint)1, cgltf_component_size(cgltf_component_type.cgltf_component_type_r_8));
        Assert.Equal((nuint)1, cgltf_component_size(cgltf_component_type.cgltf_component_type_r_8u));
        Assert.Equal((nuint)2, cgltf_component_size(cgltf_component_type.cgltf_component_type_r_16));
        Assert.Equal((nuint)2, cgltf_component_size(cgltf_component_type.cgltf_component_type_r_16u));
        Assert.Equal((nuint)4, cgltf_component_size(cgltf_component_type.cgltf_component_type_r_32u));
        Assert.Equal((nuint)4, cgltf_component_size(cgltf_component_type.cgltf_component_type_r_32f));

        // A vec3 of floats is twelve bytes, which is the product of the two above.
        Assert.Equal((nuint)12, cgltf_calc_size(cgltf_type.cgltf_type_vec3,
            cgltf_component_type.cgltf_component_type_r_32f));
    }

    /// A document that is not glTF at all is refused, and a truncated one is refused
    /// differently: the result enum is how a caller tells a bad file from a missing one.
    [Fact]
    public void BadInputIsRefusedWithTheRightResult()
    {
        cgltf_options options = default;
        cgltf_data* data = null;

        byte[] nonsense = Encoding.UTF8.GetBytes("this is not a glTF document");
        fixed (byte* bytes = nonsense)
        {
            cgltf_result result = cgltf_parse(&options, bytes, (nuint)nonsense.Length, &data);
            Assert.NotEqual(cgltf_result.cgltf_result_success, result);
        }

        byte[] tiny = [0x01, 0x02];
        fixed (byte* bytes = tiny)
        {
            Assert.Equal(cgltf_result.cgltf_result_data_too_short,
                cgltf_parse(&options, bytes, (nuint)tiny.Length, &data));
        }
    }

    [Fact]
    public void TheAssetAndCountsReadBack()
    {
        using Parsed parsed = new Parsed();
        cgltf_data* data = parsed.Data;

        Assert.Equal(cgltf_file_type.cgltf_file_type_gltf, data->file_type);
        Assert.Equal("2.0", Utf8(data->asset.version));
        Assert.Equal("cgltf.Net binding test", Utf8(data->asset.generator));

        Assert.Equal((nuint)1, data->meshes_count);
        Assert.Equal((nuint)1, data->materials_count);
        Assert.Equal((nuint)2, data->accessors_count);
        Assert.Equal((nuint)2, data->buffer_views_count);
        Assert.Equal((nuint)1, data->buffers_count);
        Assert.Equal((nuint)2, data->nodes_count);
        Assert.Equal((nuint)1, data->scenes_count);
        Assert.Equal((nuint)1, data->cameras_count);

        // The scene pointer points INTO the scenes array, which is the shape of every
        // cross-reference in the document.
        Assert.True(data->scene == data->scenes);
        Assert.Equal("TheScene", Utf8(data->scene->name));
        Assert.Equal((nuint)2, data->scene->nodes_count);
    }

    /// The accessors, including the two `float[16]` inline arrays that hold min and max. Those
    /// are 64 bytes each in the middle of the struct, so getting them wrong moves everything
    /// after them.
    [Fact]
    public void AnAccessorsTypeCountAndBoundsReadBack()
    {
        using Parsed parsed = new Parsed();
        cgltf_data* data = parsed.Data;

        cgltf_accessor* position = &data->accessors[0];
        Assert.Equal(cgltf_component_type.cgltf_component_type_r_32f, position->component_type);
        Assert.Equal(cgltf_type.cgltf_type_vec3, position->type);
        Assert.Equal((nuint)3, position->count);
        Assert.Equal(0, position->normalized);
        Assert.Equal(0, position->is_sparse);

        // A tightly packed vec3 of floats.
        Assert.Equal((nuint)12, position->stride);

        Assert.NotEqual(0, position->has_min);
        Assert.NotEqual(0, position->has_max);
        Assert.Equal(0f, position->min[0]);
        Assert.Equal(0f, position->min[1]);
        Assert.Equal(0f, position->min[2]);
        Assert.Equal(1f, position->max[0]);
        Assert.Equal(1f, position->max[1]);
        Assert.Equal(0f, position->max[2]);

        cgltf_accessor* indices = &data->accessors[1];
        Assert.Equal(cgltf_component_type.cgltf_component_type_r_16u, indices->component_type);
        Assert.Equal(cgltf_type.cgltf_type_scalar, indices->type);
        Assert.Equal((nuint)3, indices->count);
        Assert.Equal(0, indices->has_min);

        // The buffer views the accessors name, and the stride the view leaves to the accessor.
        Assert.True(position->buffer_view == &data->buffer_views[0]);
        Assert.Equal((nuint)0, position->buffer_view->offset);
        Assert.Equal((nuint)(Positions.Length * 4), position->buffer_view->size);
        Assert.True(indices->buffer_view == &data->buffer_views[1]);
        Assert.Equal((nuint)(Positions.Length * 4), indices->buffer_view->offset);
    }

    /// The vertex data read back through the accessors, which is the only assertion that proves
    /// the buffer was loaded and the offsets inside it are right.
    [Fact]
    public void TheVertexDataReadsBackThroughTheAccessors()
    {
        using Parsed parsed = new Parsed();
        cgltf_data* data = parsed.Data;

        cgltf_accessor* position = &data->accessors[0];

        // One element at a time. The scratch is hoisted out of the loop, which CA2014 asks
        // for and which costs nothing here since every element is the same width.
        float* read = stackalloc float[3];
        for (nuint i = 0; i < position->count; i++)
        {
            Assert.NotEqual(0, cgltf_accessor_read_float(position, i, read, 3));
            Assert.Equal(Positions[(int)(i * 3) + 0], read[0]);
            Assert.Equal(Positions[(int)(i * 3) + 1], read[1]);
            Assert.Equal(Positions[(int)(i * 3) + 2], read[2]);
        }

        // NO BOUNDS CHECK: cgltf_accessor_read_float computes
        // `offset + stride * index` and reads, so an index past `count` is an out of bounds
        // read of the buffer that still returns 1. The CALLER has to bound the index, and
        // nothing here will tell it otherwise. This case deliberately does not demonstrate
        // that, because demonstrating it means performing the out of bounds read.
        //
        // What cgltf does guarantee is the probe below: unpack_floats with a null output
        // answers how many floats are available, and with a real one it CLAMPS to that.
        Assert.Equal((nuint)Positions.Length,
            cgltf_accessor_unpack_floats(position, null, 0));

        // And all of them at once.
        float[] unpacked = new float[Positions.Length];
        fixed (float* into = unpacked)
        {
            Assert.Equal((nuint)Positions.Length,
                cgltf_accessor_unpack_floats(position, into, (nuint)unpacked.Length));
        }

        // Asking for more than there is clamps rather than overruns, which is the one place
        // cgltf does the bound for a caller.
        float[] roomy = new float[Positions.Length * 4];
        fixed (float* into = roomy)
        {
            Assert.Equal((nuint)Positions.Length,
                cgltf_accessor_unpack_floats(position, into, (nuint)roomy.Length));
        }

        Assert.Equal(Positions, unpacked);

        // The indices, through the helper that does not care what component type they are.
        cgltf_accessor* indices = &data->accessors[1];
        for (nuint i = 0; i < indices->count; i++)
        {
            Assert.Equal((nuint)Indices[(int)i], cgltf_accessor_read_index(indices, i));
        }

        uint[] unpackedIndices = new uint[Indices.Length];
        fixed (uint* into = unpackedIndices)
        {
            Assert.Equal((nuint)Indices.Length,
                cgltf_accessor_unpack_indices(indices, into, sizeof(uint),
                    (nuint)unpackedIndices.Length));
        }

        Assert.Equal<uint>([0, 1, 2], unpackedIndices);

        // The raw bytes behind a view, which is what a loader uploading straight to a GPU takes.
        byte* raw = cgltf_buffer_view_data(position->buffer_view);
        Assert.True(raw != null);
        Assert.Equal(Positions[0], BitConverter.ToSingle(new ReadOnlySpan<byte>(raw, 4)));
        Assert.Equal(Positions[3], BitConverter.ToSingle(new ReadOnlySpan<byte>(raw + 12, 4)));
    }

    [Fact]
    public void TheMeshAndItsPrimitiveReadBack()
    {
        using Parsed parsed = new Parsed();
        cgltf_data* data = parsed.Data;

        cgltf_mesh* mesh = &data->meshes[0];
        Assert.Equal("TheMesh", Utf8(mesh->name));
        Assert.Equal((nuint)1, mesh->primitives_count);

        cgltf_primitive* primitive = &mesh->primitives[0];
        Assert.Equal(cgltf_primitive_type.cgltf_primitive_type_triangles, primitive->type);
        Assert.Equal((nuint)1, primitive->attributes_count);
        Assert.Equal((nuint)0, primitive->targets_count);
        Assert.Equal(0, primitive->has_draco_mesh_compression);

        cgltf_attribute* attribute = &primitive->attributes[0];
        Assert.Equal("POSITION", Utf8(attribute->name));
        Assert.Equal(cgltf_attribute_type.cgltf_attribute_type_position, attribute->type);
        Assert.Equal(0, attribute->index);
        Assert.True(attribute->data == &data->accessors[0]);

        Assert.True(primitive->indices == &data->accessors[1]);
        Assert.True(primitive->material == &data->materials[0]);

        // The lookup helper finds the same accessor the walk did.
        Assert.True(attribute->data == cgltf_find_accessor(primitive,
            cgltf_attribute_type.cgltf_attribute_type_position, 0));

        // And answers null for an attribute the primitive does not have.
        Assert.True(cgltf_find_accessor(primitive,
            cgltf_attribute_type.cgltf_attribute_type_tangent, 0) == null);
    }

    /// The material, which is the deepest nesting in the document: a texture view inside a PBR
    /// block inside the material, with inline arrays in both. Every value here is distinctive,
    /// so a misread field shows up as the wrong number rather than a plausible default.
    [Fact]
    public void TheMaterialsNestedBlocksReadBack()
    {
        using Parsed parsed = new Parsed();
        cgltf_data* data = parsed.Data;

        cgltf_material* material = &data->materials[0];
        Assert.Equal("TheMaterial", Utf8(material->name));

        Assert.NotEqual(0, material->has_pbr_metallic_roughness);
        Assert.Equal(0, material->has_pbr_specular_glossiness);
        Assert.Equal(0, material->has_clearcoat);
        Assert.Equal(0, material->has_dispersion);

        cgltf_pbr_metallic_roughness pbr = material->pbr_metallic_roughness;
        Assert.Equal(0.125f, pbr.base_color_factor[0]);
        Assert.Equal(0.25f, pbr.base_color_factor[1]);
        Assert.Equal(0.5f, pbr.base_color_factor[2]);
        Assert.Equal(0.75f, pbr.base_color_factor[3]);
        Assert.Equal(0.375f, pbr.metallic_factor);
        Assert.Equal(0.625f, pbr.roughness_factor);

        // No textures in this document, so every view's texture is null and its transform is
        // absent: that is the other half of the layout being right.
        Assert.True(pbr.base_color_texture.texture == null);
        Assert.Equal(0, pbr.base_color_texture.has_transform);

        Assert.Equal(0.0625f, material->emissive_factor[0]);
        Assert.Equal(0.1875f, material->emissive_factor[1]);
        Assert.Equal(0.3125f, material->emissive_factor[2]);

        Assert.Equal(cgltf_alpha_mode.cgltf_alpha_mode_mask, material->alpha_mode);
        Assert.Equal(0.875f, material->alpha_cutoff);
        Assert.NotEqual(0, material->double_sided);
        Assert.Equal(0, material->unlit);
    }

    /// The node's transform: the has_ flags, the inline arrays, and the matrix cgltf composes
    /// from them. The composed matrix is the strongest check in the suite, because it is the
    /// library reading the same fields this binding wrote the layout for.
    [Fact]
    public void ANodesTransformReadsBackAndComposes()
    {
        using Parsed parsed = new Parsed();
        cgltf_data* data = parsed.Data;

        cgltf_node* node = &data->nodes[0];
        Assert.Equal("Triangle", Utf8(node->name));
        Assert.True(node->mesh == &data->meshes[0]);
        Assert.True(node->parent == null);
        Assert.Equal((nuint)0, node->children_count);

        Assert.NotEqual(0, node->has_translation);
        Assert.NotEqual(0, node->has_scale);
        Assert.Equal(0, node->has_rotation);
        Assert.Equal(0, node->has_matrix);

        Assert.Equal(1f, node->translation[0]);
        Assert.Equal(2f, node->translation[1]);
        Assert.Equal(3f, node->translation[2]);
        Assert.Equal(2f, node->scale[0]);
        Assert.Equal(2f, node->scale[1]);
        Assert.Equal(2f, node->scale[2]);

        // Unset, so cgltf leaves the identity quaternion rather than zeroes.
        Assert.Equal(0f, node->rotation[0]);
        Assert.Equal(0f, node->rotation[1]);
        Assert.Equal(0f, node->rotation[2]);
        Assert.Equal(1f, node->rotation[3]);

        // Column major, so the translation sits in the last column: elements 12, 13 and 14.
        float* local = stackalloc float[16];
        cgltf_node_transform_local(node, local);
        Assert.Equal(2f, local[0]);
        Assert.Equal(2f, local[5]);
        Assert.Equal(2f, local[10]);
        Assert.Equal(1f, local[12]);
        Assert.Equal(2f, local[13]);
        Assert.Equal(3f, local[14]);
        Assert.Equal(1f, local[15]);

        // No parent, so the world transform is the local one.
        float* world = stackalloc float[16];
        cgltf_node_transform_world(node, world);
        for (int i = 0; i < 16; i++)
        {
            Assert.Equal(local[i], world[i]);
        }
    }

    /// The camera's two projections share their storage, and `type` says which arm is live.
    /// Reading the wrong one is not an error, so this checks the live arm holds the document's
    /// numbers and that the type says so.
    [Fact]
    public void TheCamerasLiveUnionArmReadsBack()
    {
        using Parsed parsed = new Parsed();
        cgltf_data* data = parsed.Data;

        cgltf_camera* camera = &data->cameras[0];
        Assert.Equal("ThePerspective", Utf8(camera->name));
        Assert.Equal(cgltf_camera_type.cgltf_camera_type_perspective, camera->type);

        cgltf_camera_perspective perspective = camera->data.perspective;
        Assert.Equal(0.75f, perspective.yfov);
        Assert.Equal(0.125f, perspective.znear);
        Assert.NotEqual(0, perspective.has_zfar);
        Assert.Equal(256f, perspective.zfar);
        Assert.NotEqual(0, perspective.has_aspect_ratio);
        Assert.Equal(1.5f, perspective.aspect_ratio);

        // The node that uses it points at this camera and has no mesh.
        cgltf_node* eye = &data->nodes[1];
        Assert.Equal("Eye", Utf8(eye->name));
        Assert.True(eye->camera == camera);
        Assert.True(eye->mesh == null);
    }

    /// The index helpers, which turn a pointer back into the array position a glTF reference
    /// used. A loader building its own tables walks on these.
    [Fact]
    public void TheIndexHelpersInvertEveryReference()
    {
        using Parsed parsed = new Parsed();
        cgltf_data* data = parsed.Data;

        Assert.Equal((nuint)0, cgltf_mesh_index(data, &data->meshes[0]));
        Assert.Equal((nuint)0, cgltf_material_index(data, &data->materials[0]));
        Assert.Equal((nuint)0, cgltf_accessor_index(data, &data->accessors[0]));
        Assert.Equal((nuint)1, cgltf_accessor_index(data, &data->accessors[1]));
        Assert.Equal((nuint)0, cgltf_buffer_view_index(data, &data->buffer_views[0]));
        Assert.Equal((nuint)1, cgltf_buffer_view_index(data, &data->buffer_views[1]));
        Assert.Equal((nuint)0, cgltf_buffer_index(data, &data->buffers[0]));
        Assert.Equal((nuint)0, cgltf_camera_index(data, &data->cameras[0]));
        Assert.Equal((nuint)0, cgltf_node_index(data, &data->nodes[0]));
        Assert.Equal((nuint)1, cgltf_node_index(data, &data->nodes[1]));
        Assert.Equal((nuint)0, cgltf_scene_index(data, &data->scenes[0]));

        // The scene's node list holds POINTERS into the nodes array, so the index helper is how
        // a loader learns which node a scene named.
        Assert.Equal((nuint)0, cgltf_node_index(data, data->scene->nodes[0]));
        Assert.Equal((nuint)1, cgltf_node_index(data, data->scene->nodes[1]));
    }

    /// The buffer, and the base64 the document carried it in.
    [Fact]
    public void TheBufferWasLoadedFromItsDataUri()
    {
        using Parsed parsed = new Parsed();
        cgltf_data* data = parsed.Data;

        cgltf_buffer* buffer = &data->buffers[0];
        Assert.Equal((nuint)((Positions.Length * 4) + (Indices.Length * 2)), buffer->size);
        Assert.True(buffer->data != null);

        // Loaded from a data URI, so cgltf allocated it and will free it.
        Assert.Equal(cgltf_data_free_method.cgltf_data_free_method_memory_free,
            buffer->data_free_method);

        // And it decoded to the bytes that went in.
        float first = BitConverter.ToSingle(new ReadOnlySpan<byte>(buffer->data, 4));
        Assert.Equal(Positions[0], first);
    }

    /// base64 decoded on its own, which is the path a loader takes for an embedded buffer it
    /// found itself.
    [Fact]
    public void ABase64BufferDecodesOnItsOwn()
    {
        byte[] payload = [1, 2, 3, 4, 250, 251, 252, 253];
        byte[] base64 = Encoding.ASCII.GetBytes(Convert.ToBase64String(payload));

        cgltf_options options = default;
        void* decoded = null;

        fixed (byte* text = base64)
        {
            Assert.Equal(cgltf_result.cgltf_result_success,
                cgltf_load_buffer_base64(&options, (nuint)payload.Length, text, &decoded));
        }

        Assert.True(decoded != null);
        try
        {
            ReadOnlySpan<byte> back = new ReadOnlySpan<byte>(decoded, payload.Length);
            Assert.Equal(payload, back.ToArray());
        }
        finally
        {
            NativeMemory.Free(decoded);
        }
    }

    private static string Utf8(byte* pointer)
        => Marshal.PtrToStringUTF8((nint)pointer) ?? string.Empty;
}
